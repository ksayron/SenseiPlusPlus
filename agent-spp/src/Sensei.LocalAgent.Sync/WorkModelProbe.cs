using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record WorkProbeState(Guid Id, string Issuer, Guid OwnerId, Guid OrganizationId, Guid ProjectId, Guid RepositoryId,
    string Endpoint, string Model, int RecipientRevision, string State, string Error, Guid RequestId, DateTimeOffset? RetryAfter = null);

public sealed class WorkModelProbe(FileAgentStore store, SubmissionService session, WorkModelTransport transport)
{
    private static string File(Guid id) => $"work-model-probe-{id:N}.protected";
    private void Save(WorkProbeState state) => store.WithLock(() => { store.WriteDocument(File(state.Id), state); return 0; });
    public WorkProbeState Read(Guid id) => store.WithLock(() => store.ReadDocument<WorkProbeState>(File(id))) ?? throw new AgentException("work_probe_not_found");
    public async Task<WorkProbeState> Status(Guid id, CancellationToken ct)
    {
        var state = Read(id); Bound(await session.ActiveWork(ct), state); return state;
    }
    private static void Bound(Connection connection, WorkProbeState state)
    {
        if (!connection.Work || connection.Issuer != state.Issuer || connection.OwnerId != state.OwnerId || connection.OrganizationId != state.OrganizationId)
            throw new AgentException("original_work_account_sign_in_required");
    }
    public async Task<WorkProbeState> Preview(Guid project, Guid repository, Guid? pass, CancellationToken ct)
    {
        using var held = pass is { } lockedPass ? store.WorkModelLock(lockedPass) : null;
        var connection = await session.ActiveWork(ct);
        WorkProbeState? current = pass is { } id ? Read(id) : null;
        if (current is not null) { Bound(connection, current); project = current.ProjectId; repository = current.RepositoryId; }
        if (current?.State == "Completed") return current;
        var metadata = await transport.Metadata(connection, project, repository, ct);
        if (!metadata.Enabled) throw new WorkModelException("work_model_connection_disabled_or_key_unavailable");
        if (metadata.OrganizationId != connection.OrganizationId || metadata.ProjectId != project || metadata.RepositoryId != repository) throw new WorkModelException("work_model_binding_mismatch");
        var state = new WorkProbeState(current?.Id ?? Guid.NewGuid(), connection.Issuer, connection.OwnerId, metadata.OrganizationId,
            project, repository, metadata.Endpoint, metadata.Model, metadata.RecipientRevision,
            current?.State is "OutcomeUnknown" or "Running" ? "OutcomeUnknown" : "AwaitingConfirmation", current?.State is "OutcomeUnknown" or "Running" ? "work_model_outcome_unknown_explicit_retry_required" : "", Guid.Empty, current?.RetryAfter);
        Save(state); return state;
    }
    public async Task<WorkProbeState> Run(Guid id, int confirmedRevision, bool retryUnknown, CancellationToken ct)
    {
        using var held = store.WorkModelLock(id);
        using var execution = store.WorkModelLock(Guid.Empty);
        var state = Read(id); var connection = await session.ActiveWork(ct); Bound(connection, state);
        if (state.State == "Completed") return state;
        if (state.State is "OutcomeUnknown" or "Running" && !retryUnknown) throw new WorkModelException("work_model_outcome_unknown_explicit_retry_required");
        if (state.RetryAfter > DateTimeOffset.UtcNow) throw new WorkModelException("work_model_retry_after_not_reached");
        if (state.RecipientRevision != confirmedRevision) throw new WorkModelException("work_model_recipient_confirmation_required");
        state = state with { State = "Running", Error = "", RequestId = Guid.NewGuid(), RetryAfter = null }; Save(state);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var monitor = Monitor(connection, lifetime);
        try
        {
            using var credential = await transport.Issue(connection, state.ProjectId, state.RepositoryId, new WorkModelRequest(confirmedRevision, state.RequestId), lifetime.Token);
            if (credential.OrganizationId != state.OrganizationId || credential.ProjectId != state.ProjectId || credential.RepositoryId != state.RepositoryId ||
                credential.RecipientRevision != state.RecipientRevision || credential.Endpoint != state.Endpoint || credential.Model != state.Model)
                throw new WorkModelException("work_model_binding_mismatch");
            Bound(session.Profile() ?? throw new AgentException("work_sign_in_required"), state);
            var output = await transport.Complete(credential, "Reply with exactly SENSEI_WORK_MODEL_OK. This is a synthetic connectivity probe; no repository content is provided.", "SENSEI_WORK_MODEL_PROBE", lifetime.Token);
            Bound(session.Profile() ?? throw new AgentException("work_sign_in_required"), state);
            if (output.Trim() != "SENSEI_WORK_MODEL_OK") throw new WorkModelException("work_model_probe_unexpected_output");
            state = state with { State = "Completed" }; Save(state); return state;
        }
        catch (Exception error) when (error is WorkModelException or TransportException or AgentException or HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            var work = error as WorkModelException;
            var code = work?.Code ?? (error is AgentException agent ? agent.Code : "work_model_access_unavailable");
            state = state with { State = work?.Unknown == true ? "OutcomeUnknown" : "Paused", Error = code, RetryAfter = work?.RetryAfterSeconds is { } seconds ? DateTimeOffset.UtcNow.AddSeconds(seconds) : null };
            Save(state); throw new WorkModelException(code, work?.Unknown ?? false, work?.RetryAfterSeconds);
        }
        finally { lifetime.Cancel(); try { await monitor; } catch (OperationCanceledException) { } }
    }
    private async Task Monitor(Connection connection, CancellationTokenSource lifetime)
    {
        while (!lifetime.IsCancellationRequested)
        {
            await Task.Delay(250, lifetime.Token);
            Connection? current;
            try { current = session.Profile(); }
            catch (AgentException) { lifetime.Cancel(); return; }
            if (current is null || current.Issuer != connection.Issuer || current.OwnerId != connection.OwnerId || current.OrganizationId != connection.OrganizationId)
            { lifetime.Cancel(); return; }
        }
    }
}
