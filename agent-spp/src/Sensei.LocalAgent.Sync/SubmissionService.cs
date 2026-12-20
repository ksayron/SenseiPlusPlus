using System.Net;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed class SubmissionService(SyncStore store, IAgentTransport transport)
{
    public Connection? Profile() => store.Locked(store.ReadConnection);
    public async Task Login(string server, bool insecure, CancellationToken ct)
    {
        using var held = store.SyncLock();
        var connection = await transport.Login(server, insecure, ct);
        store.Locked(() => { store.Connection(connection); return 0; });
    }
    public void SaveVerifiedConnection(Connection connection)
    {
        using var held = store.SyncLock();
        store.Locked(() => { store.Connection(connection); return 0; });
    }
    public async Task<bool> Logout(CancellationToken ct, Action? beforeClear = null)
    {
        using var held = store.SyncLock(); var connection = Profile();
        store.Locked(() => { beforeClear?.Invoke(); store.Connection(null); return 0; });
        if (connection is null) return true;
        try { await transport.Logout(connection, ct); return true; }
        catch (Exception ex) when (ex is HttpRequestException or TransportException or OperationCanceledException) { return false; }
    }
    private async Task<Connection> Active(CancellationToken ct)
    {
        var current = Profile() ?? throw new AgentException("sign_in_required");
        if (current.AccessExpiresAt > DateTimeOffset.UtcNow) return current;
        var updated = await transport.Refresh(current, ct);
        if (updated.Issuer != current.Issuer || updated.OwnerId != current.OwnerId) throw new AgentException("account_changed");
        store.Locked(() => { if (store.ReadConnection() != current) throw new AgentException("account_changed"); store.Connection(updated); return 0; });
        return updated;
    }
    public async Task<Connection> ActiveWork(CancellationToken ct)
    {
        using var held = store.SyncLock();
        var connection = await Active(ct);
        if (!connection.Work || connection.OrganizationId is null) throw new AgentException("work_sign_in_required");
        return connection;
    }
    public async Task<AgentConcept[]> Concepts(CancellationToken ct)
    { using var held = store.SyncLock(); return await transport.Concepts(await Active(ct), ct); }
    public async Task<AgentConcept[]> CodeQuizConcepts(CancellationToken ct)
    { using var held = store.SyncLock(); return await transport.CodeQuizConcepts(await Active(ct), ct); }
    public async Task<ExperienceBaseline> ExperienceBaseline(string issuer, Guid ownerId, CancellationToken ct)
    {
        using var held = store.SyncLock(); var connection = await Active(ct);
        if (connection.Work || connection.Issuer != issuer || connection.OwnerId != ownerId) throw new AgentException("original_destination_sign_in_required");
        return await transport.ExperienceBaseline(connection, ct);
    }
    public async Task<CodeQuizReceipt> ImportCodeQuiz(CodeQuizImport payload, string issuer, Guid ownerId, CancellationToken ct)
    {
        using var held = store.SyncLock(); var connection = await Active(ct);
        if (connection.Issuer != issuer || connection.OwnerId != ownerId) throw new AgentException("original_destination_sign_in_required");
        return await transport.ImportCodeQuiz(connection, payload, ct);
    }
}
