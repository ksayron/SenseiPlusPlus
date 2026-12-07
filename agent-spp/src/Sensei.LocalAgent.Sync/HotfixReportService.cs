using System.Net.Http.Headers;
using System.Net.Http.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record HotfixReportDraft(Guid Id, string Root, string Issuer, Guid OwnerId, StagePreview Source,
    WorkQuizBinding Binding, ReportPresentation Presentation, DateTimeOffset CreatedAt, int Revision = 1,
    WorkReportSubmission? Preview = null, bool Attempted = false, WorkReportReceipt? Receipt = null);

/// <summary>Explicit unchecked delivery. Does not invoke a model or create questionnaire results.</summary>
public sealed class HotfixReportService(FileAgentStore store, SubmissionService submissions, CodeQuizService quiz, HttpMessageHandler? handler = null)
{
    private const string Document = "work-hotfix-reports.protected";
    private HotfixReportDraft[] Read() => store.ReadDocument<HotfixReportDraft[]>(Document) ?? [];
    private void Own(HotfixReportDraft draft)
    {
        var p = submissions.Profile();
        if (p is null || !p.Work || p.OwnerId != draft.OwnerId || p.Issuer != draft.Issuer) throw new AgentException("code_check_account_mismatch");
    }
    public HotfixReportDraft Get(Guid id)
    {
        var draft = store.WithLock(() => Read().SingleOrDefault(x => x.Id == id)) ?? throw new AgentException("hotfix_not_found");
        Own(draft); return draft;
    }
    public HotfixReportDraft[] List(string root)
    {
        var profile = submissions.Profile();
        return store.WithLock(() => Read().Where(x => string.Equals(x.Root, root, StringComparison.OrdinalIgnoreCase) &&
            x.Issuer == profile?.Issuer && x.OwnerId == profile?.OwnerId).OrderByDescending(x => x.CreatedAt).ToArray());
    }
    private HotfixReportDraft Save(HotfixReportDraft draft, int? expected = null)
    {
        Own(draft);
        return store.WithLock(() =>
        {
        var all = Read(); var old = all.SingleOrDefault(x => x.Id == draft.Id);
        if (expected is null ? old is not null : old?.Revision != expected) throw new AgentException("report_preview_changed");
        store.WriteDocument(Document, all.Where(x => x.Id != draft.Id).Append(draft).ToArray()); return draft;
        });
    }
    private async Task Current(HotfixReportDraft draft, CancellationToken ct)
    {
        Own(draft); await quiz.WorkAdapter.Access(draft.Binding, ct);
        if ((await quiz.Preview(draft.Root, ct, draft.Source.Review)).Fingerprint != draft.Source.Fingerprint)
            throw new AgentException("stage_changed_preview_again");
    }
    public async Task<HotfixReportDraft> Start(string root, string fingerprint, WorkQuizSelection? selection, ReviewOptions? options, CancellationToken ct)
    {
        var source = await quiz.Preview(root, ct, options);
        if (source.Fingerprint != fingerprint) throw new AgentException("stage_changed_preview_again");
        var binding = (await quiz.WorkAdapter.Prepare(root, selection, ct, requireModel: false)).Binding;
        var draft = new HotfixReportDraft(Guid.NewGuid(), source.Root, binding.Issuer, binding.OwnerId, source, binding,
            new("", ""), DateTimeOffset.UtcNow);
        await Current(draft, ct); return Save(draft);
    }
    public HotfixReportDraft Update(Guid id, int revision, ReportPresentation presentation)
    {
        var draft = Get(id);
        if (revision != draft.Revision) throw new AgentException("report_preview_changed");
        if (draft.Attempted) throw new AgentException("report_not_editable");
        ReportCardContract.ValidatePresentation(presentation);
        if (SecretGuard.Contains(presentation.Title + "\n" + presentation.Summary)) throw new AgentException("work_report_contains_prohibited_content");
        return Save(draft with { Presentation = presentation, Preview = null, Revision = draft.Revision + 1 }, revision);
    }
    public async Task<object> Preview(Guid id, CancellationToken ct)
    {
        var draft = Get(id);
        if (draft.Attempted && draft.Preview is not null) return new { payload = draft.Preview, digest = ReportCardContract.Digest(draft.Preview) };
        await Current(draft, ct);
        var repo = draft.Binding.Repository;
        var payload = new WorkReportSubmission(draft.Id, 2, repo.OrganizationId, repo.ProjectId, repo.RepositoryId,
            draft.Id, draft.Revision, draft.Source.Fingerprint, draft.Presentation, "", false, false, default, [], "HOTFIX");
        ReportCardContract.Validate(payload);
        // A manual summary cannot copy the staged source into the report.
        var narrative = draft.Presentation.Title + "\n" + draft.Presentation.Summary;
        if (draft.Source.SourceText.Split('\n').Select(x => x.Trim().TrimStart('+', '-').Trim()).Any(x => x.Length >= 32 && narrative.Contains(x, StringComparison.Ordinal)))
            throw new AgentException("work_report_contains_prohibited_content");
        Save(draft with { Preview = payload }, draft.Revision);
        return new { payload, digest = ReportCardContract.Digest(payload) };
    }
    public async Task<HotfixReportDraft> Send(Guid id, string digest, bool confirmedUnchecked, CancellationToken ct)
    {
        var draft = Get(id);
        if (!confirmedUnchecked) throw new AgentException("confirm_unchecked_hotfix");
        if (draft.Preview is null || ReportCardContract.Digest(draft.Preview) != digest) throw new AgentException("report_preview_changed");
        if (draft.Receipt is not null) return draft;
        if (!draft.Attempted) await Current(draft, ct);
        // Freeze before dispatch. Unknown outcomes retry the identical ID and digest even if Git later changes.
        draft = Save(draft with { Attempted = true }, draft.Revision);
        var connection = await submissions.ActiveWork(ct);
        Own(draft);
        using var client = handler is null ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) : new HttpClient(handler, false);
        client.BaseAddress = AgentConnection.Server(connection.Issuer, connection.AllowInsecureLoopback);
        client.Timeout = TimeSpan.FromSeconds(30); client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", connection.AccessToken);
        using var response = await client.PostAsJsonAsync("api/v1/agent/work/reports", draft.Preview, ReportCardContract.Json, ct);
        if (!response.IsSuccessStatusCode) throw new AgentException("work_report_send_failed");
        var receipt = await response.Content.ReadFromJsonAsync<WorkReportReceipt>(ReportCardContract.Json, ct) ?? throw new AgentException("invalid_report_receipt");
        if (receipt.Id != id || receipt.Digest != digest || receipt.Path != $"/work?project={draft.Binding.Repository.ProjectId}&report={id}") throw new AgentException("invalid_report_receipt");
        Own(draft); return Save(draft with { Receipt = receipt }, draft.Revision);
    }
}
