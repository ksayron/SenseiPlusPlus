using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record SavedExternalContext(string Root, string Issuer, Guid OwnerId, ExternalContextSnapshot Snapshot);
public sealed record ExternalContextSummary(Guid Id, DateTimeOffset ApprovedAt, string[] Titles);

public sealed class ExternalContextAgent(FileAgentStore store, SubmissionService session, WorkModelTransport transport)
{
    private const string Document = "work-external-context.protected";
    // The developer note belongs to one local review, never to a reusable provider receipt.
    internal static string? ValidateNote(string? note, ExternalContextSnapshot? snapshot)
    {
        if (string.IsNullOrWhiteSpace(note)) return null;
        if (!ReportCardContract.Text(note, 2000)) throw new AgentException("invalid_context_note");
        if (SecretGuard.Contains(note)) throw new AgentException("external_context_contains_credentials");
        if ((snapshot?.Sources.Sum(x => x.Text.Length) ?? 0) + note.Length > ExternalContextContract.MaximumTotalLength)
            throw new AgentException("external_context_too_large");
        return note.Trim();
    }

    public ExternalContextSummary[] Saved(WorkQuizBinding binding)
    {
        var c = session.Profile();
        if (c?.Work != true || c.OwnerId != binding.OwnerId || c.Issuer != binding.Issuer) throw new AgentException("original_work_account_sign_in_required");
        return store.WithLock(() => (store.ReadDocument<SavedExternalContext[]>(Document) ?? [])
            .Where(x => x.Root == binding.Rules.Root && x.OwnerId == c.OwnerId && x.Issuer == c.Issuer &&
                x.Snapshot.OrganizationId == binding.Repository.OrganizationId && x.Snapshot.ProjectId == binding.Repository.ProjectId && x.Snapshot.RepositoryId == binding.Repository.RepositoryId)
            .OrderByDescending(x => x.Snapshot.ApprovedAt).Take(20)
            .Select(x => new ExternalContextSummary(x.Snapshot.Id, x.Snapshot.ApprovedAt, x.Snapshot.Sources.Select(s => s.Title).ToArray())).ToArray());
    }
    private async Task<Connection> Connection(WorkQuizBinding binding, CancellationToken ct)
    {
        var c = await session.ActiveWork(ct);
        if (c.Issuer != binding.Issuer || c.OwnerId != binding.OwnerId || c.OrganizationId != binding.Repository.OrganizationId)
            throw new AgentException("original_work_account_sign_in_required");
        return c;
    }
    public async Task<GitLabIssueChoice[]> Issues(WorkQuizBinding binding, bool mine, int page, CancellationToken ct)
    {
        if (page is < 1 or > 1000) throw new AgentException("invalid_issue_page");
        var result = await transport.IssueChoices(await Connection(binding, ct), binding.Repository.ProjectId, binding.Repository.RepositoryId, mine, page, ct);
        await Connection(binding, ct); return result;
    }
    public async Task<ExternalContextProvider[]> Providers(WorkQuizBinding binding, CancellationToken ct)
    {
        var result = await transport.ContextProviders(await Connection(binding, ct), binding.Repository.ProjectId, binding.Repository.RepositoryId, ct);
        await Connection(binding, ct); return result;
    }
    public async Task<ExternalContextSource[]> Resolve(WorkQuizBinding binding, string provider, ExternalContextResolve input, CancellationToken ct)
    {
        var result = await transport.ResolveContext(await Connection(binding, ct), binding.Repository.ProjectId, binding.Repository.RepositoryId, provider, input, ct);
        await Connection(binding, ct); return result;
    }
    public async Task<ExternalContextSnapshot> Capture(WorkQuizBinding binding, ExternalContextCapture input, CancellationToken ct)
    {
        var c = await Connection(binding, ct);
        var snapshot = await transport.CaptureContext(c, binding.Repository.ProjectId, binding.Repository.RepositoryId, input, ct);
        ExternalContextContract.Validate(snapshot);
        if (snapshot.OwnerId != c.OwnerId || snapshot.OrganizationId != c.OrganizationId || snapshot.ProjectId != binding.Repository.ProjectId || snapshot.RepositoryId != binding.Repository.RepositoryId)
            throw new AgentException("external_context_scope_mismatch");
        if (snapshot.Sources.Any(x => SecretGuard.Contains(x.Text))) throw new AgentException("external_context_contains_credentials");
        await Connection(binding, ct);
        store.WithLock(() =>
        {
            var all = store.ReadDocument<SavedExternalContext[]>(Document) ?? [];
            store.WriteDocument(Document, all.Append(new SavedExternalContext(binding.Rules.Root, c.Issuer, c.OwnerId, snapshot)).ToArray());
            return 0;
        });
        return snapshot;
    }
    public ExternalContextSnapshot Get(Guid id, string root, WorkQuizBinding binding)
    {
        var saved = store.WithLock(() => (store.ReadDocument<SavedExternalContext[]>(Document) ?? []).SingleOrDefault(x => x.Snapshot.Id == id));
        var c = session.Profile();
        if (saved is null || saved.Root != root || saved.Issuer != c?.Issuer || saved.OwnerId != c?.OwnerId || !c.Work ||
            saved.Snapshot.OrganizationId != binding.Repository.OrganizationId || saved.Snapshot.ProjectId != binding.Repository.ProjectId || saved.Snapshot.RepositoryId != binding.Repository.RepositoryId)
            throw new AgentException("external_context_scope_mismatch");
        return saved.Snapshot;
    }
    public async Task<ExternalContextFreshness?> Check(WorkQuizBinding binding, CancellationToken ct)
    {
        if (binding.ExternalContext is null) return null;
        return await transport.CheckContext(await Connection(binding, ct), binding.ExternalContext, ct);
    }
    public async Task RequireAccess(WorkQuizBinding binding, CancellationToken ct)
    {
        if (binding.ExternalContext?.Sources.Any(x => x.RepositoryContent) == true && !binding.Rules.Rules.Settings.AllowRepositoryContext)
            throw new AgentException("review_access_changed");
        if (await Check(binding, ct) is { Accessible: false }) throw new AgentException("external_context_access_unavailable");
    }
}
