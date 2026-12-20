using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record QueuedWorkReport(string Root, string Issuer, Guid OwnerId, WorkReportSubmission Payload,
    string Digest, DateTimeOffset? ConfirmedAt, string State = "Waiting", string? Error = null,
    int Attempts = 0, DateTimeOffset? NextAttemptAt = null, WorkReportReceipt? Receipt = null);

/// <summary>Only explicitly confirmed Work-to-lead deliveries. Never queues Personal exports.</summary>
public sealed class WorkReportOutbox(FileAgentStore store, SubmissionService submissions, HttpMessageHandler? handler = null, TimeProvider? clock = null)
{
    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();
    private const string Document = "work-report-deliveries.protected";
    private QueuedWorkReport[] Read() => store.ReadDocument<QueuedWorkReport[]>(Document) ?? [];
    private bool Own(QueuedWorkReport row)
    {
        var profile = submissions.Profile();
        return profile is { Work: true } && profile.OwnerId == row.OwnerId && profile.Issuer == row.Issuer &&
            profile.OrganizationId == row.Payload.OrganizationId;
    }
    public QueuedWorkReport? Get(Guid id)
    {
        var row = store.WithLock(() => Read().SingleOrDefault(x => x.Payload.Id == id));
        return row is not null && Own(row) ? row : null;
    }
    public QueuedWorkReport[] List(string root)
    {
        var profile = submissions.Profile();
        if (profile is not { Work: true }) return [];
        return store.WithLock(() => Read().Where(x => x.OwnerId == profile.OwnerId && x.Issuer == profile.Issuer &&
            x.Payload.OrganizationId == profile.OrganizationId && string.Equals(x.Root, root, StringComparison.OrdinalIgnoreCase)).ToArray());
    }
    public QueuedWorkReport Enqueue(string root, WorkReportSubmission payload, Guid? expectedOwner = null, string? expectedIssuer = null, bool legacyAttempt = false)
    {
        ReportCardContract.Validate(payload);
        var profile = submissions.Profile() ?? throw new AgentException("work_sign_in_required");
        if (!profile.Work || profile.OrganizationId != payload.OrganizationId || expectedOwner is not null && profile.OwnerId != expectedOwner || expectedIssuer is not null && profile.Issuer != expectedIssuer) throw new AgentException("code_check_account_mismatch");
        var candidate = new QueuedWorkReport(root, profile.Issuer, profile.OwnerId, payload, ReportCardContract.Digest(payload), legacyAttempt ? null : Now);
        return store.WithLock(() =>
        {
            var rows = Read(); var old = rows.SingleOrDefault(x => x.Payload.Id == payload.Id);
            if (old is not null)
            {
                if (old.OwnerId != candidate.OwnerId || old.Issuer != candidate.Issuer || old.Digest != candidate.Digest ||
                    !string.Equals(old.Root, root, StringComparison.OrdinalIgnoreCase)) throw new AgentException("report_preview_changed");
                return old;
            }
            store.WriteDocument(Document, rows.Append(candidate).ToArray()); return candidate;
        });
    }
    private QueuedWorkReport Save(QueuedWorkReport row) => store.WithLock(() =>
    {
        var rows = Read(); var old = rows.Single(x => x.Payload.Id == row.Payload.Id);
        if (old.OwnerId != row.OwnerId || old.Issuer != row.Issuer || old.Digest != row.Digest || old.ConfirmedAt != row.ConfirmedAt)
            throw new AgentException("report_preview_changed");
        store.WriteDocument(Document, rows.Select(x => x.Payload.Id == row.Payload.Id ? row : x).ToArray()); return row;
    });
    public async Task<QueuedWorkReport> Dispatch(Guid id, CancellationToken ct)
    {
        using var held = store.ReportDeliveryLock(id);
        var row = Get(id) ?? throw new AgentException("original_work_account_sign_in_required");
        if (row.State is "Sent" or "Blocked") return row;
        row = Save(row with { Attempts = row.Attempts + 1, NextAttemptAt = Now.AddSeconds(Math.Min(300, 15 * Math.Pow(2, Math.Min(row.Attempts, 5)))) });
        try
        {
            var connection = await submissions.ActiveWork(ct);
            if (!Own(row) || connection.OwnerId != row.OwnerId || connection.Issuer != row.Issuer || connection.OrganizationId != row.Payload.OrganizationId)
                throw new AgentException("original_work_account_sign_in_required");
            using var client = handler is null ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) : new HttpClient(handler, false);
            client.BaseAddress = AgentConnection.Server(connection.Issuer, connection.AllowInsecureLoopback);
            client.Timeout = TimeSpan.FromSeconds(30);
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/agent/work/reports")
                { Content = JsonContent.Create(row.Payload, options: ReportCardContract.Json) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.AccessToken);
            // Dispatch metadata is separate from the exact approved report, preserving legacy report digests.
            if (row.ConfirmedAt is { } confirmedAt) request.Headers.Add("X-Sensei-Sending-Confirmed-At", confirmedAt.ToString("O", CultureInfo.InvariantCulture));
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var code = "work_report_send_failed";
                try
                {
                    var problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
                    if (problem.TryGetProperty("code", out var value)) code = value.GetString() ?? code;
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException) { }
                var permanent = code is "work_account_offboarded" or "work_report_permission_permanently_revoked" || (response.StatusCode == System.Net.HttpStatusCode.Conflict && code == "work_report_conflict");
                return Save(row with { State = permanent ? "Blocked" : "Waiting", Error = permanent ? code :
                    response.StatusCode switch
                    {
                        System.Net.HttpStatusCode.Unauthorized => "work_sign_in_required",
                        System.Net.HttpStatusCode.Forbidden when code == "insufficient_scope" ||
                            response.Headers.WwwAuthenticate.Any(x => x.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) &&
                                // OpenIddict returns insufficient_access for a model-only token.
                                (x.Parameter?.Contains("error=\"insufficient_access\"", StringComparison.Ordinal) == true ||
                                 x.Parameter?.Contains("error=\"insufficient_scope\"", StringComparison.Ordinal) == true)) => "work_report_reauthorization_required",
                        System.Net.HttpStatusCode.Forbidden => "work_report_access_denied",
                        _ => "work_report_send_failed"
                    } });
            }
            var receipt = await response.Content.ReadFromJsonAsync<WorkReportReceipt>(ReportCardContract.Json, ct)
                ?? throw new AgentException("invalid_report_receipt");
            if (receipt.Id != id || receipt.Digest != row.Digest || receipt.Path != $"/work?project={row.Payload.ProjectId}&report={id}")
                throw new AgentException("invalid_report_receipt");
            return Save(row with { State = "Sent", Error = null, Receipt = receipt });
        }
        catch (Exception ex) when (ex is AgentException or TransportException or HttpRequestException or OperationCanceledException or JsonException)
        {
            return Save(row with { State = "Waiting", Error = ex is AgentException a ? a.Code : "work_report_send_failed" });
        }
    }
    public async Task RetryPending(string root, CancellationToken ct)
    {
        foreach (var row in List(root).Where(x => x.State == "Waiting" && (x.NextAttemptAt is null || x.NextAttemptAt <= Now)))
        {
            ct.ThrowIfCancellationRequested();
            try { await Dispatch(row.Payload.Id, ct); }
            catch (AgentException e) when (e.Code is "report_delivery_busy" or "original_work_account_sign_in_required" or "state_busy") { }
        }
    }
}
