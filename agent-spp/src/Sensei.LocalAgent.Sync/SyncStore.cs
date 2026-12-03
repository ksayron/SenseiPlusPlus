using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record Connection(string Issuer, Guid OwnerId, string DisplayName, string AccessToken,
    string RefreshToken, DateTimeOffset AccessExpiresAt, bool AllowInsecureLoopback);
public sealed class SyncStore(FileAgentStore store, string root)
{
    public T Locked<T>(Func<T> action) => store.WithLock(action);
    public void Connection(Connection? connection) => store.WriteDocument("connection.protected", new ConnectionEnvelope(connection));
    public Connection? ReadConnection() => store.ReadDocument<ConnectionEnvelope>("connection.protected")?.Connection;
    public IDisposable SyncLock()
    {
        if (!SourcePolicy.SafeFile(root, "sync.lock")) throw new AgentException("storage_reparse_point");
        try { return new FileStream(Path.Combine(root, "sync.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new AgentException("sync_already_running"); }
    }
    private sealed record ConnectionEnvelope(Connection? Connection);
}
