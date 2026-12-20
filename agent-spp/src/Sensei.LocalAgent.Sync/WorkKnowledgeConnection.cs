using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record SavedKnowledgeConnection(string Server, bool AllowInsecure, WorkKnowledgeConnection Request,
    string? Capability = null, WorkKnowledgeSnapshot? Snapshot = null, WorkReviewOutputs? Outputs = null, WorkKnowledgeReceipt? Receipt = null,
    WorkKnowledgeRequest? Scope = null, bool Linked = false);

public sealed class WorkKnowledgeConnectionService(FileAgentStore store, HttpMessageHandler? handler = null)
{
    private static string File(Guid review) => $"work-knowledge-{review:N}.protected";
    public SavedKnowledgeConnection Get(Guid review) => store.WithLock(() => store.ReadDocument<SavedKnowledgeConnection>(File(review)))
        ?? throw new AgentException("work_knowledge_connection_required");
    private void Save(Guid review, SavedKnowledgeConnection value) => store.WithLock(() => { store.WriteDocument(File(review), value); return true; });
    private HttpClient Client(string server, bool insecure, string? token = null)
    {
        var client = handler is null ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) : new HttpClient(handler, false);
        client.BaseAddress = AgentConnection.Server(server, insecure); client.Timeout = TimeSpan.FromSeconds(30);
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
    private static async Task<T> Read<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            var code = "work_knowledge_request_failed";
            try { var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct); if (problem.TryGetProperty("code", out var c)) code = c.GetString() ?? code; } catch (JsonException) { }
            throw new TransportException(code, response.StatusCode);
        }
        if (response.Content.Headers.ContentLength > 256 * 1024) throw new TransportException("response_too_large");
        await using var stream = await response.Content.ReadAsStreamAsync(ct); using var buffer = new MemoryStream();
        var bytes = new byte[8192];
        while (true) { var n = await stream.ReadAsync(bytes, ct); if (n == 0) break; if (buffer.Length + n > 256 * 1024) throw new TransportException("response_too_large"); buffer.Write(bytes, 0, n); }
        return JsonSerializer.Deserialize<T>(buffer.ToArray(), WorkKnowledgeContract.Json) ?? throw new TransportException("invalid_server_response");
    }
    private sealed record LinkedGrant(Guid Id, string Capability, DateTimeOffset ExpiresAt);

    public async Task Link(Connection account, CodeQuizSession session, SavedKnowledgeConnection? prior, CancellationToken ct)
    {
        var work = session.Work ?? throw new AgentException("work_account_required");
        var repo = work.Repository;
        if (!account.Work || account.Issuer != session.Issuer || account.OwnerId != session.OwnerId ||
            account.OrganizationId != repo.OrganizationId || work.OwnerId != session.OwnerId || work.Issuer != session.Issuer)
            throw new AgentException("code_check_account_mismatch");
        var scope = new WorkKnowledgeRequest(session.Id, session.Questions.SelectMany(CodeQuizContract.Concepts).Distinct().Order().ToArray(),
            work.Model.Endpoint, session.OwnerId);
        WorkKnowledgeContract.ValidateRequest(scope);
        var origin = AgentConnection.Server(account.Issuer, account.AllowInsecureLoopback);
        if (prior is not null && (prior.Server != origin.AbsoluteUri || prior.Scope?.WorkOwnerId != scope.WorkOwnerId ||
            prior.Scope?.ModelRecipient != scope.ModelRecipient || !prior.Scope!.ConceptIds.Order().SequenceEqual(scope.ConceptIds)))
            throw new AgentException("knowledge_context_mismatch");
        Guid? priorAuthorizationId = prior is { Linked: true } ? prior.Request.Id : null;
        using var client = Client(account.Issuer, account.AllowInsecureLoopback, account.AccessToken);
        using var response = await client.PostAsJsonAsync("api/v1/agent/work-knowledge/linked", new {
            scope.ReviewId, scope.ConceptIds, scope.ModelRecipient, scope.WorkOwnerId, repo.OrganizationId,
            repo.ProjectId, repo.RepositoryId, priorAuthorizationId, work.Provider, work.Model.RecipientRevision
        }, WorkKnowledgeContract.Json, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound && response.Content.Headers.ContentType?.MediaType is not ("application/json" or "application/problem+json"))
            throw new AgentException("linked_transfer_server_update_required");
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden &&
            response.Headers.WwwAuthenticate.Any(x => x.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) &&
                (x.Parameter?.Contains("insufficient_scope", StringComparison.OrdinalIgnoreCase) == true ||
                 x.Parameter?.Contains("insufficient_access", StringComparison.OrdinalIgnoreCase) == true)))
            throw new AgentException("work_report_sign_in_again_required");
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            throw new AgentException("work_sign_in_required");
        LinkedGrant grant;
        try { grant = await Read<LinkedGrant>(response, ct); }
        catch (TransportException e) when (e.Status == System.Net.HttpStatusCode.NotFound && e.Code is "work_knowledge_request_failed" or "not_found" or "resource_not_found")
        { throw new AgentException("linked_transfer_server_update_required"); }
        catch (TransportException e) when (e.Status == System.Net.HttpStatusCode.Forbidden)
        {
            throw new AgentException(e.Code switch
            {
                "insufficient_scope" or "insufficient_access" => "work_report_sign_in_again_required",
                "work_knowledge_request_failed" => "work_knowledge_access_denied",
                _ => e.Code
            });
        }
        if (grant.Id == Guid.Empty || grant.Capability?.Length != 64 || grant.ExpiresAt <= DateTimeOffset.UtcNow ||
            priorAuthorizationId is not null && priorAuthorizationId != grant.Id)
            throw new TransportException("invalid_authorization_response");
        // No Personal approval URL, Work bearer or browser poll secret is stored for linked transfers.
        var saved = new SavedKnowledgeConnection(origin.AbsoluteUri, account.AllowInsecureLoopback,
            new WorkKnowledgeConnection(grant.Id, "", "", grant.ExpiresAt), grant.Capability,
            Outputs: prior?.Linked == true ? prior.Outputs : null, Scope: scope, Linked: true);
        Save(session.Id, saved);
    }

    public async Task<SavedKnowledgeConnection> Begin(string server, bool insecure, WorkKnowledgeRequest request, CancellationToken ct)
    {
        WorkKnowledgeContract.ValidateRequest(request); request = request with { ModelRecipient = request.ModelRecipient.Trim() };
        var origin = AgentConnection.Server(server, insecure);
        var old = store.WithLock(() => store.ReadDocument<SavedKnowledgeConnection>(File(request.ReviewId)));
        if (old is not null && old.Request.ExpiresAt > DateTimeOffset.UtcNow)
        {
            if (old.Server != origin.AbsoluteUri) throw new AgentException("work_knowledge_server_changed");
            if (old.Scope is null || old.Scope.ModelRecipient != request.ModelRecipient || old.Scope.WorkOwnerId != request.WorkOwnerId ||
                !old.Scope.ConceptIds.Order().SequenceEqual(request.ConceptIds.Order()))
                throw new AgentException("work_knowledge_request_scope_changed");
            return old;
        }
        using var client = Client(server, insecure);
        using var response = await client.PostAsJsonAsync("connect/work-knowledge/request", request, WorkKnowledgeContract.Json, ct);
        var created = await Read<WorkKnowledgeConnection>(response, ct);
        if (created.PollSecret.Length != 64 || created.Id == Guid.Empty || created.AuthorizationPath != $"/settings?knowledgeRequest={created.Id}")
            throw new TransportException("invalid_authorization_response");
        var sameScope = old?.Server == origin.AbsoluteUri && old.Scope?.WorkOwnerId == request.WorkOwnerId && old.Scope?.ModelRecipient == request.ModelRecipient &&
            old.Scope.ConceptIds.Order().SequenceEqual(request.ConceptIds.Order());
        var saved = new SavedKnowledgeConnection(origin.AbsoluteUri, insecure, created, Outputs: sameScope ? old?.Outputs : null,
            Receipt: sameScope ? old?.Receipt : null, Scope: request); Save(request.ReviewId, saved); return saved;
    }
    public async Task<SavedKnowledgeConnection> Poll(Guid review, CancellationToken ct)
    {
        var saved = Get(review); using var client = Client(saved.Server, saved.AllowInsecure);
        using var response = await client.PostAsJsonAsync("connect/work-knowledge/poll", new WorkKnowledgePoll(saved.Request.Id, saved.Request.PollSecret), WorkKnowledgeContract.Json, ct);
        var result = await Read<WorkKnowledgeAccess>(response, ct);
        if (result.State == "Pending") return saved;
        if (result.State is "Expired" or "Declined" && saved.Snapshot is null && saved.Outputs is null && saved.Receipt is null)
        {
            // The server can expire an unapproved request before the local clock.
            // Do not let a delayed poll overwrite a renewed request or a completed approval.
            return store.WithLock(() =>
            {
                var current = store.ReadDocument<SavedKnowledgeConnection>(File(review))
                    ?? throw new AgentException("work_knowledge_connection_required");
                if (current.Request.Id != saved.Request.Id || current.Capability is not null || current.Snapshot is not null ||
                    current.Outputs is not null || current.Receipt is not null) return current;
                var closed = current with { Request = current.Request with { ExpiresAt = DateTimeOffset.MinValue } };
                store.WriteDocument(File(review), closed);
                return closed;
            });
        }
        if (result.State != "Approved" || result.Capability?.Length != 64) throw new AgentException("work_knowledge_authorization_unavailable");
        saved = saved with { Capability = result.Capability, Request = saved.Request with { ExpiresAt = result.ExpiresAt } }; Save(review, saved); return await Snapshot(review, false, ct);
    }
    public async Task<SavedKnowledgeConnection> Snapshot(Guid review, bool refresh, CancellationToken ct)
    {
        var saved = Get(review); if (saved.Capability is null) throw new AgentException("work_knowledge_authorization_pending");
        using var client = Client(saved.Server, saved.AllowInsecure, saved.Capability);
        using var response = refresh ? await client.PostAsync("api/v1/agent/work-knowledge/snapshot/refresh", null, ct) : await client.GetAsync("api/v1/agent/work-knowledge/snapshot", ct);
        var snapshot = await Read<WorkKnowledgeSnapshot>(response, ct);
        if (snapshot.ReviewId != review || snapshot.Concepts.Length is < 1 or > WorkKnowledgeContract.MaximumConcepts) throw new TransportException("invalid_snapshot");
        if (saved.Scope is null || snapshot.ModelRecipient != saved.Scope.ModelRecipient ||
            !snapshot.Concepts.Select(x => x.ConceptId).Order().SequenceEqual(saved.Scope.ConceptIds.Order()))
            throw new TransportException("invalid_snapshot_scope");
        saved = saved with { Snapshot = snapshot, Outputs = refresh ? null : saved.Outputs, Receipt = refresh ? null : saved.Receipt };
        Save(review, saved); return saved;
    }
    public void SaveOutputs(Guid review, WorkReviewOutputs outputs)
    {
        var saved = Get(review); WorkKnowledgeContract.ValidateAgainst(outputs.PrivateReport, saved.Snapshot ?? throw new AgentException("work_knowledge_snapshot_required"));
        Save(review, saved with { Outputs = outputs, Receipt = null });
    }
    public async Task<WorkKnowledgeReceipt> Submit(Guid review, CancellationToken ct)
    {
        var saved = Get(review); if (saved.Capability is null || saved.Outputs is null) throw new AgentException("work_knowledge_report_required");
        var report = saved.Outputs.PrivateReport;
        if (saved.Linked && WorkKnowledgeContract.Digest(WorkKnowledgeContract.CanonicalLinked(report)) != WorkKnowledgeContract.Digest(report))
            throw new AgentException("knowledge_not_portable");
        WorkKnowledgeContract.ValidateAgainst(report, saved.Snapshot!);
        // A repeated click or restarted client must not send an already acknowledged private transfer.
        if (saved.Receipt is { } prior)
        {
            if (prior.Id != report.Id || prior.Digest != WorkKnowledgeContract.Digest(report))
                throw new TransportException("invalid_knowledge_receipt");
            return prior;
        }
        using var client = Client(saved.Server, saved.AllowInsecure, saved.Capability);
        // Never serialize WorkReviewOutputs: the lead projection and Work attempt data stay local.
        using var response = await client.PostAsJsonAsync("api/v1/agent/work-knowledge/reports", report, WorkKnowledgeContract.Json, ct);
        var receipt = await Read<WorkKnowledgeReceipt>(response, ct);
        if (receipt.Id != report.Id || receipt.Digest != WorkKnowledgeContract.Digest(report)) throw new TransportException("invalid_knowledge_receipt");
        Save(review, saved with { Receipt = receipt }); return receipt;
    }
    public async Task<WorkKnowledgeReceipt?> Status(Guid review, CancellationToken ct)
    {
        var saved = Get(review);
        if (saved.Capability is null || saved.Outputs is null) return null;
        using var client = Client(saved.Server, saved.AllowInsecure, saved.Capability);
        using var response = await client.GetAsync($"api/v1/agent/work-knowledge/reports/{saved.Outputs.PrivateReport.Id}/receipt", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        var receipt = await Read<WorkKnowledgeReceipt>(response, ct);
        if (receipt.Id != saved.Outputs.PrivateReport.Id || receipt.Digest != WorkKnowledgeContract.Digest(saved.Outputs.PrivateReport)) throw new TransportException("invalid_knowledge_receipt");
        Save(review, saved with { Receipt = receipt }); return receipt;
    }
}
