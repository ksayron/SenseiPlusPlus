using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record MinorReviewEdit(string Path, int SourceLine, string Before, string After);
public sealed record MinorReviewPatch(string Title, MinorReviewEdit[] Edits);
public sealed record CodeReviewFinding(string Id, string Path, int SourceLine, string Severity, string Kind,
    string Message, string Reason, string SuggestedAction, string Confidence, string[] Limitations, MinorReviewPatch? Patch = null);
public sealed record FindingResolution(string FindingId, string State, string Explanation);
public sealed record CodeReviewRun(Guid Id, string Root, string Issuer, Guid OwnerId, StagePreview Source,
    WorkQuizBinding Binding, string State, DateTimeOffset CreatedAt, int Revision = 1,
    CodeReviewFinding[]? Findings = null, FindingResolution[]? Resolutions = null, string[]? Limitations = null,
    DateTimeOffset? CompletedAt = null, string? Error = null, Guid? QuizId = null, bool Frozen = false, string? Stage = null, int Progress = 0);

/// <summary>Protected, snapshot-bound Work review. This service has no Git/file write or patch-apply operation.</summary>
public sealed class CodeReviewService(FileAgentStore store, SubmissionService submissions, CodeQuizService quiz)
{
    private const string Document = "work-code-reviews.protected";
    private readonly ProjectReviewRulesService rules = new(store);
    private WorkQuizAdapter Adapter => quiz.WorkAdapter;
    private CodeReviewRun[] Read() => store.ReadDocument<CodeReviewRun[]>(Document) ?? [];
    private void Own(CodeReviewRun run)
    {
        var p = submissions.Profile();
        if (p is null || !p.Work || p.OwnerId != run.OwnerId || p.Issuer != run.Issuer)
            throw new AgentException("code_check_account_mismatch");
    }
    public CodeReviewRun Get(Guid id)
    {
        var run = store.WithLock(() => Read().SingleOrDefault(x => x.Id == id)) ?? throw new AgentException("review_not_found");
        Own(run); return run;
    }
    public CodeReviewRun[] List(string root)
    {
        var profile = submissions.Profile();
        return store.WithLock(() => Read().Where(x => string.Equals(x.Root, root, StringComparison.OrdinalIgnoreCase) &&
            x.OwnerId == profile?.OwnerId && x.Issuer == profile?.Issuer).OrderByDescending(x => x.CreatedAt).ToArray());
    }
    private CodeReviewRun Save(CodeReviewRun run, int? expected = null)
    {
        Own(run);
        return store.WithLock(() =>
        {
        var all = Read(); var old = all.SingleOrDefault(x => x.Id == run.Id);
        if (expected is null ? old is not null : old?.Revision != expected) throw new AgentException("review_revision_changed");
        store.WriteDocument(Document, all.Where(x => x.Id != run.Id).Append(run).ToArray()); return run;
        });
    }
    public async Task Current(CodeReviewRun run, CancellationToken ct)
    {
        Own(run); await Adapter.Access(run.Binding, ct);
        if ((await quiz.Preview(run.Root, ct, run.Source.Review)).Fingerprint != run.Source.Fingerprint ||
            await new GitContext().Head(run.Root, ct) != run.Binding.Rules.Head ||
            await new CommittedFileReader().StageFingerprint(run.Root, ct) != run.Binding.Rules.StageFingerprint)
            throw new AgentException("stage_changed_preview_again");
    }
    public async Task<CodeReviewRun> Start(string root, string fingerprint, WorkQuizSelection? selection, ReviewOptions? options, CancellationToken ct, Guid? contextId = null, string? contextNote = null)
    {
        var source = await quiz.Preview(root, ct, options);
        if (source.Fingerprint != fingerprint) throw new AgentException("stage_changed_preview_again");
        if (string.IsNullOrWhiteSpace(source.SourceText)) throw new AgentException("preview_has_no_content");
        var prepared = await Adapter.Prepare(root, selection, ct);
        if (contextId is { } selected)
        {
            var snapshot = Adapter.ExternalContext.Get(selected, root, prepared.Binding);
            prepared.Binding = prepared.Binding with { ExternalContext = snapshot };
            await Adapter.ExternalContext.RequireAccess(prepared.Binding, ct);
        }
        prepared.Binding = prepared.Binding with { ContextNote = ExternalContextAgent.ValidateNote(contextNote, prepared.Binding.ExternalContext) };
        var run = new CodeReviewRun(Guid.NewGuid(), source.Root, prepared.Binding.Issuer, prepared.Binding.OwnerId,
            source, prepared.Binding, "Prepared", DateTimeOffset.UtcNow);
        await Current(run, ct); return Save(run);
    }
    private static CodeReviewRun Next(CodeReviewRun run) => run with { Revision = run.Revision + 1 };
    private static string Text(JsonElement value, string field, int maximum)
    {
        var text = value.GetProperty(field).GetString();
        return ReportCardContract.Text(text, maximum) && !SecretGuard.Contains(text!) ? text! : throw new AgentException("invalid_review_response");
    }
    private static string[] Limits(JsonElement value)
    {
        var result = value.GetProperty("limitations").EnumerateArray().Select(x => x.GetString()).ToArray();
        if (result.Length > 30 || result.Any(x => !ReportCardContract.Text(x, 1000) || SecretGuard.Contains(x!))) throw new AgentException("invalid_review_response");
        return result.Select(x => x!).ToArray();
    }
    // SourceLine is a stable 1-based line in the EXACT approved diff, not a model-invented filesystem line.
    private static string GitPath(string value)
    {
        if (!value.StartsWith('"') || !value.EndsWith('"')) return value;
        var bytes = new List<byte>();
        for (var i = 1; i < value.Length - 1; i++)
        {
            if (value[i] != '\\') { bytes.AddRange(System.Text.Encoding.UTF8.GetBytes(value[i].ToString())); continue; }
            if (++i >= value.Length - 1) return "";
            if (value[i] is >= '0' and <= '7')
            {
                var number = value[i] - '0'; var count = 1;
                while (count < 3 && i + 1 < value.Length - 1 && value[i + 1] is >= '0' and <= '7') { number = number * 8 + value[++i] - '0'; count++; }
                if (number > 255) return ""; bytes.Add((byte)number);
            }
            else bytes.Add(value[i] switch { 't' => (byte)'\t', 'n' => (byte)'\n', 'r' => (byte)'\r', '\\' => (byte)'\\', '"' => (byte)'"', _ => (byte)0 });
        }
        try { return SourcePolicy.StrictUtf8.GetString(bytes.ToArray()); } catch (System.Text.DecoderFallbackException) { return ""; }
    }
    internal static Dictionary<int, (string Path, string Text)> Anchors(StagePreview source)
    {
        var anchors = new Dictionary<int, (string, string)>();
        var lines = source.SourceText.Split('\n'); string? path = null; var hunk = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.StartsWith("diff --git ", StringComparison.Ordinal)) { path = null; hunk = false; }
            // Match approved paths against Git's headers. Quoted/non-ASCII paths use Git's JSON-compatible C quoting.
            if (line.StartsWith("+++ ", StringComparison.Ordinal) || line.StartsWith("--- ", StringComparison.Ordinal))
            {
                var header = GitPath(line[4..]);
                var candidate = header.StartsWith("b/", StringComparison.Ordinal) || header.StartsWith("a/", StringComparison.Ordinal) ? header[2..] : "";
                if (source.Files.Contains(candidate, StringComparer.Ordinal)) path = candidate;
            }
            else if (line.StartsWith("@@ ", StringComparison.Ordinal)) hunk = true;
            else if (path is not null && hunk && line.Length > 1 && line[0] is '+' or '-' or ' ' && !line.Contains("[REDACTED", StringComparison.OrdinalIgnoreCase))
                anchors[i + 1] = (path, line[1..]);
        }
        return anchors;
    }
    // Suggestions are optional previews. Invalid patch data must not discard a grounded finding.
    private static MinorReviewPatch? OptionalPatch(JsonElement patch, Dictionary<int, (string Path, string Text)> anchors, StagePreview source)
    {
        if (patch.ValueKind != JsonValueKind.Object || !patch.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String ||
            !ReportCardContract.Text(title.GetString(), 240) || SecretGuard.Contains(title.GetString()!) ||
            !patch.TryGetProperty("edits", out var raw) || raw.ValueKind != JsonValueKind.Array || raw.GetArrayLength() is < 1 or > 12)
            return null;
        MinorReviewEdit[] edits;
        try { edits = raw.Deserialize<MinorReviewEdit[]>(ReportCardContract.Json)!; }
        catch (JsonException) { return null; }
        var lines = source.SourceText.Split('\n');
        if (edits.Any(e => e is not { Path: not null, Before: not null, After: not null } ||
            !anchors.TryGetValue(e.SourceLine, out var a) || a.Path != e.Path || a.Text != e.Before || lines[e.SourceLine - 1][0] == '-' ||
            e.Before.Contains("***", StringComparison.Ordinal) || e.Before == e.After || e.Before.Length > 500 || e.After.Length > 500 ||
            e.After.Contains('\n') || e.After.Contains('\r') || e.After.Contains('\0') || SecretGuard.Contains(e.After)) ||
            edits.Select(e => e.Path).Distinct().Count() > 5 || edits.Select(e => e.SourceLine).Distinct().Count() != edits.Length ||
            edits.Sum(e => e.Before.Length + e.After.Length) > 4000)
            return null;
        return new(title.GetString()!, edits);
    }
    private static CodeReviewFinding[] Findings(CodeReviewRun run, JsonElement output)
    {
        var entries = output.GetProperty("findings").EnumerateArray().ToArray();
        if (entries.Length > 60) throw new AgentException("invalid_review_response");
        var anchors = Anchors(run.Source); var result = new List<CodeReviewFinding>();
        foreach (var f in entries)
        {
            var id = Text(f, "id", 40); var path = Text(f, "path", 500); var line = f.GetProperty("sourceLine").GetInt32();
            if (!anchors.TryGetValue(line, out var anchor) || anchor.Path != path || SourcePolicy.CredentialPath(path)) throw new AgentException("review_not_grounded_in_stage");
            var severity = Text(f, "severity", 20); var kind = Text(f, "kind", 30); var confidence = Text(f, "confidence", 20);
            if (severity is not ("Info" or "Low" or "Medium" or "High") || kind is not ("Style" or "Clarity" or "Correctness" or "Security" or "Maintainability") || confidence is not ("High" or "Medium" or "Low"))
                throw new AgentException("invalid_review_response");
            var patch = severity is "Info" or "Low" && kind is "Style" or "Clarity" && f.TryGetProperty("patch", out var suggestion)
                ? OptionalPatch(suggestion, anchors, run.Source) : null;
            result.Add(new(id, path, line, severity, kind, Text(f, "message", 1000), Text(f, "reason", 2000),
                Text(f, "suggestedAction", 2000), confidence, Limits(f), patch));
        }
        if (result.Select(f => f.Id).Distinct(StringComparer.Ordinal).Count() != result.Count) throw new AgentException("invalid_review_response");
        return result.ToArray();
    }
    public async Task<CodeReviewRun> Run(Guid id, int revision, bool limited, CancellationToken ct, bool prepareQuestions = false)
    {
        var run = Get(id);
        if (run.Revision != revision) throw new AgentException("review_revision_changed");
        if (!prepareQuestions) return await Analyze(id, revision, limited, ct, false);
        var compactQuestions = run.Error is "work_model_response_too_large" or "work_model_output_incomplete" or "openrouter_invalid_quiz" or "work_model_invalid_output" or "question_generation_failed";
        if (run.CompletedAt is null)
        {
            run = await Analyze(id, revision, limited, ct, true);
            if (run.Stage != "Questions" || run.State != "Completed") return run;
        }
        else
        {
            // Explicit retry after a failed or interrupted second stage, never a second review.
            if (run.State != "Completed" || run.Frozen) throw new AgentException("review_not_editable");
            if (run.QuizId is not null) return run;
            run = Save(Next(run) with { Stage = "Questions", Progress = 80, Error = null }, revision);
        }

        CodeQuizSession session;
        try
        {
            ct.ThrowIfCancellationRequested();
            session = await quiz.Generate(run.Root, run.Source.Fingerprint, ct, review: run.Source.Review, reviewed: run, compactQuestions: compactQuestions);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // Findings are already durable. Do not retry a provider automatically, even on cancellation.
            var error = ex switch
            {
                WorkModelException model => model.Code,
                _ when ct.IsCancellationRequested => "cancelled",
                AgentException e when e.Code is "state_busy" or "state_unreadable" or "review_access_changed" or "original_work_account_sign_in_required" or "sign_in_required" or "work_repository_remote_mismatch" or "review_revision_changed" or "code_check_account_mismatch" => e.Code,
                AgentException { Code: "stage_changed_preview_again" or "no_published_learning_concepts" or "quiz_not_grounded_in_stage" or "openrouter_invalid_quiz" } known => known.Code,
                _ => "question_generation_failed"
            };
            return Save(Next(run) with { Stage = ct.IsCancellationRequested ? "QuestionsCancelled" : "QuestionsFailed", Error = error }, run.Revision);
        }
        return Save(Next(run) with { Stage = "Done", Progress = 100, QuizId = session.Id }, run.Revision);
    }

    private async Task<CodeReviewRun> Analyze(Guid id, int revision, bool limited, CancellationToken ct, bool prepareQuestions)
    {
        var run = Get(id);
        if (run.Revision != revision) throw new AgentException("review_revision_changed");
        if (run.CompletedAt is not null || run.Frozen) throw new AgentException("review_not_editable");
        // An interrupted call remains durable and can only be retried via this explicit operation.
        run = Save(Next(run) with { State = "Reviewing", Stage = "Validate", Error = null }, run.Revision);
        try
        {
            await Current(run, ct);
            run = Save(Next(run) with { Stage = "Analyze", Progress = Math.Max(run.Progress, 25) }, run.Revision);
            for (var round = 0; round < 5; round++)
            {
                if (run.Stage != "Analyze") run = Save(Next(run) with { Stage = "Analyze" }, run.Revision);
                // Pending is historical coverage evidence, not a request for the developer to paste source.
                // This also resumes older NeedsContext runs with the same pinned inputs.
                limited |= run.Binding.Rules.Requests.Any(r => r.State == "Pending") || round == 4;
                var anchors = Anchors(run.Source);
                JsonElement output;
                try
                {
                    var response = await Adapter.Complete(run.Binding, """
                    Review the supplied approved STAGED diff in Russian. Return JSON only:
                    {findings:[{id,path,sourceLine,severity,kind,message,reason,suggestedAction,confidence,limitations:[],patch:null|{title,edits:[{path,sourceLine,before,after}]}}],limitations:[],contextRequests:[{path,reason}]}.
                    severity: Info|Low|Medium|High. kind: Style|Clarity|Correctness|Security|Maintainability. confidence: High|Medium|Low.
                    Every finding must anchor to an actual supplied sourceLine/path; explain the concrete mechanism, uncertainty and suggested action. A finding is a model claim, not proof of a defect. Do not invent executed tests.
                    Review pinned project criteria, correctness and material risks only within visible coverage. Keep host exclusions and missing context visible.
                    If necessary, request specific committed repository paths with reasons through contextRequests; these are requests, not tool access. Never request secrets, excluded source, entire repositories or URLs.
                    When proceedWithAvailableContext is true, finalize the review from supplied evidence only. Return contextRequests: [], treat pending paths as unavailable, and state remaining uncertainty explicitly.
                    Optional patch suggestions are ONLY a few minor Style/Clarity edits, including across several files. Each edit replaces one anchored line; before must match exactly. No public API, dependency, architecture, security or important behavior changes. At most 12 line edits across 5 files. Otherwise explain the fix without a patch. No patch application, code execution or other tools.
                    """, new { stagedLines = anchors.Select(a => new { sourceLine = a.Key, path = a.Value.Path, text = a.Value.Text }),
                        approvedDiff = run.Source.SourceText, excluded = run.Source.Entries?.Where(e => !e.Included),
                        requests = run.Binding.Rules.Requests, proceedWithAvailableContext = limited }, ct, 7000);
                    output = response.Output;
                }
                catch (WorkModelException ex) when (ex.Code is "work_model_rate_limited" or "work_model_unavailable" or "work_model_quota_unavailable_contact_manager" || ex.Code == "work_model_outcome_unknown_explicit_retry_required" && !ct.IsCancellationRequested)
                {
                    // Never re-dispatch a provider request. Coverage is still known even if there are no findings.
                    await Current(run, ct);
                    ct.ThrowIfCancellationRequested();
                    var coverage = (run.Limitations ?? []).Concat(run.Binding.Rules.Limitations)
                        .Concat(run.Source.Entries?.Where(e => !e.Included).Select(e => e.Path + ":" + e.Reason) ?? [])
                        .Distinct().ToArray();
                    return Save(Next(run) with { State = run.Findings is null ? "Failed" : "Partial", Error = ex.Code, Limitations = coverage }, run.Revision);
                }
                if (output.TryGetProperty("refusal", out var refusal) && refusal.ValueKind != JsonValueKind.Null) throw new AgentException("review_model_refused");
                var requests = output.GetProperty("contextRequests").EnumerateArray().ToArray();
                if (requests.Length > 20 || limited && requests.Length != 0) throw new AgentException("invalid_review_response");
                if (requests.Length > 0)
                {
                    var intermediate = Findings(run, output);
                    var intermediateLimits = Limits(output);
                    foreach (var request in requests)
                    {
                        var path = Text(request, "path", 500); var reason = Text(request, "reason", 1000);
                        if (run.Source.Entries?.Any(e => e.Path == path && !e.Included) == true) throw new AgentException("review_context_excluded");
                        if (run.Binding.Rules.Requests.Any(r => r.Path == path)) continue;
                        var next = await rules.RequestContext(run.Binding.Rules.Id, path, reason, token => Adapter.Access(run.Binding, token), ct);
                        run = Save(Next(run) with { Binding = run.Binding with { Rules = next } }, run.Revision);
                    }
                    await Current(run, ct);
                    run = Save(Next(run) with { Findings = MergeFindings(run.Findings, intermediate), Limitations = (run.Limitations ?? []).Concat(intermediateLimits).Distinct().ToArray(), Stage = "Context", Progress = Math.Max(run.Progress, 50) }, run.Revision);
                    continue;
                }
                // Only the final response has seen all of the approved context.
                var findings = Findings(run, output);
                var limitations = run.Binding.Rules.Limitations.Concat(Limits(output))
                    .Concat(run.Binding.ExternalContext is null ? ["external_requirements_not_provided"] : run.Binding.ExternalContext.Sources.SelectMany(x => x.Limitations))
                    .Concat(run.Source.Entries?.Where(e => !e.Included).Select(e => e.Path + ":" + e.Reason) ?? [])
                    .Concat(run.Source.Entries?.SelectMany(e => e.Occurrences.Where(o => !o.Approved).Select(o => e.Path + ":masked_content")) ?? [])
                    .Concat(run.Binding.Rules.Requests.Where(r => r.State == "Pending").Select(r => r.Path + ":" + (r.UnavailableReason ?? "context_unavailable"))).Distinct().ToArray();
                run = Save(Next(run) with { Stage = "Verify", Progress = 75 }, run.Revision);
                await Current(run, ct);
                ct.ThrowIfCancellationRequested();
                return Save(Next(run) with { State = "Completed", Stage = prepareQuestions ? "Questions" : "Done", Progress = prepareQuestions ? 80 : 100, Findings = findings, Resolutions = [], Limitations = limitations, CompletedAt = DateTimeOffset.UtcNow }, run.Revision);
            }
            await Current(run, ct);
            return Save(Next(run) with { State = "Partial", Error = "review_context_round_limit" }, run.Revision);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // Only bounded, application-owned categories are persisted. Never serialize provider messages.
            var unknown = ex is WorkModelException { Code: "work_model_outcome_unknown_explicit_retry_required" };
            var cancelled = ct.IsCancellationRequested && (ex is OperationCanceledException || unknown);
            Save(Next(run) with { State = cancelled ? "Cancelled" : "Failed",
                Error = unknown ? "work_model_outcome_unknown_explicit_retry_required" : cancelled ? "cancelled" : ex is WorkModelException { Code: "codex_cli_restrictions_unavailable" or "codex_cli_not_found" or "codex_cli_failed" or "codex_cli_timeout" or "codex_cli_sign_in_required" or "codex_cli_quota_exceeded" or "work_cli_not_allowed" or "work_model_recipient_changed" or "work_model_empty_output" or "work_model_invalid_output" or "work_model_output_incomplete" or "work_model_response_timeout" or "work_model_connection_refused" or "work_model_key_rejected_contact_manager" or "work_model_connection_disabled_or_key_unavailable" } model ? model.Code : ex is JsonException or InvalidOperationException or KeyNotFoundException ? "invalid_review_response" : ex is AgentException { Code: "review_not_grounded_in_stage" or "invalid_review_response" or "stage_changed_preview_again" or "review_context_excluded" or "review_model_refused" } known ? known.Code : "review_not_completed" }, run.Revision);
            throw;
        }
    }
    private static CodeReviewFinding[] MergeFindings(CodeReviewFinding[]? earlier, CodeReviewFinding[] current)
    {
        var merged = (earlier ?? []).ToDictionary(f => f.Id, StringComparer.Ordinal);
        foreach (var finding in current)
        {
            if (merged.TryGetValue(finding.Id, out var previous) && (previous.Path != finding.Path || previous.SourceLine != finding.SourceLine))
                throw new AgentException("invalid_review_response");
            merged[finding.Id] = finding;
        }
        if (merged.Count > 60) throw new AgentException("invalid_review_response");
        return merged.Values.ToArray();
    }
    public async Task<CodeReviewRun> Provide(Guid id, int revision, Guid request, string text, CancellationToken ct)
    {
        var run = Get(id);
        if (run.Revision != revision || run.CompletedAt is not null || run.Frozen) throw new AgentException("review_revision_changed");
        await Current(run, ct);
        var pass = await rules.ProvideContext(run.Binding.Rules.Id, request, text, token => Adapter.Access(run.Binding, token), ct);
        return Save(Next(run) with { Binding = run.Binding with { Rules = pass }, State = "Prepared" }, run.Revision);
    }
    public CodeReviewRun Resolve(Guid id, int revision, FindingResolution[] resolutions)
    {
        var run = Get(id);
        if (run.Revision != revision) throw new AgentException("review_revision_changed");
        if (run.CompletedAt is null || run.Frozen) throw new AgentException("review_not_editable");
        if (resolutions is null || resolutions.Length > (run.Findings?.Length ?? 0) || resolutions.Select(r => r.FindingId).Distinct().Count() != resolutions.Length ||
            resolutions.Any(r => run.Findings?.Any(f => f.Id == r.FindingId) != true || r.State is not ("Fixed" or "Disputed" or "Left") ||
                r.Explanation is null || r.Explanation.Length > 2000 || r.State != "Fixed" && string.IsNullOrWhiteSpace(r.Explanation) || SecretGuard.Contains(r.Explanation)))
            throw new AgentException("invalid_finding_resolution");
        return Save(Next(run) with { Resolutions = resolutions }, run.Revision);
    }
    public static bool Resolved(CodeReviewRun run) => run.State == "Completed" && run.CompletedAt is not null &&
        (run.Findings ?? []).All(f => run.Resolutions?.Any(r => r.FindingId == f.Id) == true);

    // A provisional quiz depends only on the pinned code and model, not human dispositions.
    internal async Task<CodeReviewRun> RequireGenerationSnapshot(CodeReviewRun review, CancellationToken ct)
    {
        var run = Get(review.Id);
        if (run.Revision != review.Revision) throw new AgentException("review_revision_changed");
        if (run.Stage != "Questions") return await RequireReady(run.Id, ct);
        if (run.State != "Completed" || run.CompletedAt is null || run.Frozen) throw new AgentException("complete_review_first");
        await Current(run, ct);
        return run;
    }

    public async Task<CodeReviewRun> RequireReady(Guid id, CancellationToken ct)
    {
        var run = Get(id); await Current(run, ct);
        if (run.CompletedAt is null || run.State != "Completed") throw new AgentException("complete_review_first");
        if (!Resolved(run)) throw new AgentException("resolve_findings_first");
        return run;
    }
    public async Task<CodeQuizSession> Questions(Guid id, CancellationToken ct, int? expectedRevision = null)
    {
        var run = await RequireReady(id, ct);
        if (run.QuizId is { } quizId)
        {
            // A completed questionnaire is not a generation request. Keep the access and staged
            // snapshot checks above, then reopen only the exact session, including saved answers.
            var saved = quiz.Get(quizId, [run.Root]);
            if (saved.ReviewRunId != run.Id || saved.Fingerprint != run.Source.Fingerprint ||
                saved.OwnerId != run.OwnerId || saved.Issuer != run.Issuer || saved.Work is not { } binding ||
                binding.Repository.OrganizationId != run.Binding.Repository.OrganizationId ||
                binding.Repository.ProjectId != run.Binding.Repository.ProjectId ||
                binding.Repository.RepositoryId != run.Binding.Repository.RepositoryId ||
                binding.Model != run.Binding.Model || binding.Provider != run.Binding.Provider ||
                binding.Rules.Id != run.Binding.Rules.Id)
                throw new AgentException("code_check_not_found");
            if (Get(id).Revision != run.Revision) throw new AgentException("review_revision_changed");
            return saved.Verification is null ? saved : quiz.Sessions(run.Root).Where(s => s.ReviewRunId == run.Id &&
                s.OwnerId == saved.OwnerId && s.Issuer == saved.Issuer).MaxBy(s => s.Verification?.Attempt ?? 0) ?? saved;
        }
        // Only generation mutates the review. A read of its pinned quiz can follow a newer disposition.
        if (expectedRevision is { } expected && expected != run.Revision) throw new AgentException("review_revision_changed");
        var session = await quiz.Generate(run.Root, run.Source.Fingerprint, ct, review: run.Source.Review, reviewed: run);
        if (run.QuizId != session.Id) Save(Next(run) with { QuizId = session.Id, Stage = "Done", Progress = 100, Error = null }, run.Revision);
        return session;
    }
    public void Freeze(Guid id, int expectedRevision)
    {
        var run = Get(id);
        if (run.Revision != expectedRevision) throw new AgentException("report_preview_changed");
        if (!run.Frozen) Save(Next(run) with { Frozen = true }, run.Revision);
    }
    public FinalReportReview Projection(Guid id)
    {
        var run = Get(id);
        if (run.CompletedAt is null || (run.Findings ?? []).Any(f => run.Resolutions?.Any(r => r.FindingId == f.Id) != true)) throw new AgentException("resolve_findings_first");
        return new(run.Id, run.Revision, run.CompletedAt.Value, run.Binding.Rules.Rules.Revision, run.Limitations ?? [],
            (run.Findings ?? []).Where(f => run.Resolutions!.Single(r => r.FindingId == f.Id).State != "Fixed").Select(f =>
            {
                var resolution = run.Resolutions!.Single(r => r.FindingId == f.Id);
                return new FinalReportFinding(f.Id, f.Path, f.SourceLine, f.Severity, f.Message, f.Reason, f.SuggestedAction,
                    f.Confidence, f.Limitations, resolution.State, resolution.Explanation);
            }).ToArray());
    }
}
