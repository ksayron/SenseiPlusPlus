using System.Text;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

// Obtained by the host from CURRENT authenticated access, never from model output, rules or answers.
public sealed record ReviewRuntimeAccess(Guid OrganizationId, Guid ProjectId, bool RepositoryAccess,
    bool AdditionalContextAllowed, DateTimeOffset ExpiresAt);
public sealed record AppliedReviewSource(string Kind, string Origin, string Revision, string Hash, string Text, int Priority);
public sealed record ReviewContextRequest(Guid Id, string Path, string Reason, string State, string? UnavailableReason);
public sealed record ReviewRulesPass(Guid Id, string Root, ProjectReviewRules Rules, string? Head, string StageFingerprint,
    AppliedReviewSource[] Sources, ReviewContextRequest[] Requests, AppliedReviewSource[] Context,
    string[] Limitations, DateTimeOffset CreatedAt)
{
    public bool LimitedContext => Limitations.Length > 0 || Requests.Any(x => x.State == "Pending");
}

public sealed class ProjectReviewRulesService(FileAgentStore store, TimeProvider? clock = null, bool demonstration = false)
{
    // Offline demo credentials must never operate on passes created by an authenticated Work host.
    private string Document => demonstration ? "review-rules-demo-passes.protected" : "review-rules-passes.protected";
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly GitContext git = new();
    private readonly CommittedFileReader files = new();

    public ReviewRulesPass Get(Guid id) => store.WithLock(() =>
        (store.ReadDocument<ReviewRulesPass[]>(Document) ?? []).SingleOrDefault(x => x.Id == id) ?? throw new AgentException("review_pass_not_found"));

    private async Task<ReviewRuntimeAccess> Access(ProjectReviewRules rules, Func<CancellationToken, Task<ReviewRuntimeAccess>> current, CancellationToken ct)
    {
        var access = await current(ct);
        if (!access.RepositoryAccess || access.OrganizationId != rules.OrganizationId || access.ProjectId != rules.ProjectId || access.ExpiresAt <= time.GetUtcNow())
            throw new AgentException("review_access_unavailable");
        return access;
    }

    public async Task<ReviewRulesPass> Start(string root, ProjectReviewRules rules,
        Func<CancellationToken, Task<ReviewRuntimeAccess>> current, CancellationToken ct)
    {
        rules.Validate();
        // Deep copy array-bearing contracts so later callers cannot mutate the pinned revision.
        rules = rules with { Settings = rules.Settings with { WikiLinks = rules.Settings.WikiLinks.ToArray() } };
        await Access(rules, current, ct);
        root = await git.ResolveRoot(root, ct);
        var head = await git.Head(root, ct);
        var stage = await files.StageFingerprint(root, ct);
        var sources = new List<AppliedReviewSource>(); var limitations = new List<string>();
        Add("ProjectInstruction", "web", rules.Revision.ToString(), rules.Settings.Instruction, 2);
        Add("ProjectGuidelines", "web", rules.Revision.ToString(), rules.Settings.Guidelines, 2);
        if (rules.Settings.UseCodeStyleFile)
        {
            await Access(rules, current, ct);
            var file = await files.Read(root, head, "CODESTYLE.md", ct);
            if (file.Text is not null) sources.Add(new("RepositoryStyle", "CODESTYLE.md", head!, file.Hash!, file.Text, 1));
            else limitations.Add("CODESTYLE.md:" + file.UnavailableReason);
        }
        // URLs remain references, never applied article text or automatic network requests.
        if (rules.Settings.WikiLinks.Length != 0) limitations.Add("wiki_references_not_loaded");
        await Access(rules, current, ct);
        if (await git.Head(root, ct) != head || await files.StageFingerprint(root, ct) != stage)
            throw new AgentException("source_changed_during_capture");
        var pass = new ReviewRulesPass(Guid.NewGuid(), root, rules, head, stage, sources.ToArray(), [], [], limitations.ToArray(), time.GetUtcNow());
        Save(pass, create: true);
        return pass;

        void Add(string kind, string origin, string revision, string text, int priority)
        {
            if (text.Length == 0) return;
            if (SecretGuard.Contains(text)) throw new AgentException("recognized_credential_in_rules");
            sources.Add(new(kind, origin, revision, SourcePolicy.Hash(Encoding.UTF8.GetBytes(text)), text, priority));
        }
    }

    public async Task<ReviewRulesPass> RequestContext(Guid id, string path, string reason,
        Func<CancellationToken, Task<ReviewRuntimeAccess>> current, CancellationToken ct)
    {
        var pass = Get(id);
        path = SourcePolicy.Selection([path]).Single();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000 || SecretGuard.Contains(reason)) throw new AgentException("invalid_context_reason");
        if (pass.Requests.Length >= 20) throw new AgentException("context_request_limit");
        var access = await Access(pass.Rules, current, ct);
        CommittedText file;
        if (!pass.Rules.Settings.AllowRepositoryContext || !access.AdditionalContextAllowed)
            file = new(null, null, "repository_reading_denied");
        else file = await files.Read(pass.Root, pass.Head, path, ct);
        await Access(pass.Rules, current, ct);
        var request = new ReviewContextRequest(Guid.NewGuid(), path, reason, file.Text is null ? "Pending" : "Read", file.UnavailableReason);
        var updated = pass with { Requests = [.. pass.Requests, request] };
        if (file.Text is not null)
        {
            var latest = await Access(pass.Rules, current, ct);
            if (!latest.AdditionalContextAllowed) throw new AgentException("review_access_changed");
            updated = updated with { Context = [.. pass.Context, new("RepositoryContext", path, pass.Head!, file.Hash!, file.Text, 0)] };
        }
        else updated = updated with { Limitations = [.. pass.Limitations, path + ":" + file.UnavailableReason] };
        CheckBudget(updated); Save(updated, expected: pass);
        return updated;
    }

    public async Task<ReviewRulesPass> ProvideContext(Guid id, Guid requestId, string text,
        Func<CancellationToken, Task<ReviewRuntimeAccess>> current, CancellationToken ct)
    {
        var pass = Get(id); await Access(pass.Rules, current, ct);
        var request = pass.Requests.SingleOrDefault(x => x.Id == requestId && x.State == "Pending") ?? throw new AgentException("pending_context_request_required");
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > CommittedFileReader.MaximumBytes || text.Contains('\0') || SecretGuard.Contains(text)
            || await files.Exclusion(pass.Root, request.Path, ct) is not null)
            throw new AgentException("provided_context_excluded");
        // Text is untrusted context only. It cannot replace Rules, Sources, access or system limitations.
        var updated = pass with
        {
            Requests = pass.Requests.Select(x => x.Id == requestId ? x with { State = "Provided" } : x).ToArray(),
            Context = [.. pass.Context, new("DeveloperProvided", request.Path, "manual", SourcePolicy.Hash(Encoding.UTF8.GetBytes(text)), text, 0)]
        };
        CheckBudget(updated); await Access(pass.Rules, current, ct); Save(updated, expected: pass); return updated;
    }
    private static void CheckBudget(ReviewRulesPass pass)
    {
        if (pass.Context.Sum(x => Encoding.UTF8.GetByteCount(x.Text)) > 256 * 1024) throw new AgentException("context_size_limit");
    }
    private void Save(ReviewRulesPass pass, bool create = false, ReviewRulesPass? expected = null) => store.WithLock(() =>
    {
        var all = store.ReadDocument<ReviewRulesPass[]>(Document) ?? [];
        var old = all.SingleOrDefault(x => x.Id == pass.Id);
        if (create ? old is not null : old is null || AgentJson.Digest(old) != AgentJson.Digest(expected)) throw new AgentException("review_pass_changed");
        store.WriteDocument(Document, all.Where(x => x.Id != pass.Id).Append(pass).ToArray()); return true;
    });
}
