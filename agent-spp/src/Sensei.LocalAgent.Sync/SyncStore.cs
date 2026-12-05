using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record Connection(string Issuer, Guid OwnerId, string DisplayName, string AccessToken,
    string RefreshToken, DateTimeOffset AccessExpiresAt, bool AllowInsecureLoopback, bool Work = false, Guid? OrganizationId = null);
public sealed class SyncStore(FileAgentStore store, string root, bool work = false)
{
    private string ConnectionFile => work ? "work-connection.protected" : "connection.protected";
    public T Locked<T>(Func<T> action) => store.WithLock(action);
    public void Connection(Connection? connection) => store.WriteDocument(ConnectionFile, new ConnectionEnvelope(connection));
    public Connection? ReadConnection() => store.ReadDocument<ConnectionEnvelope>(ConnectionFile)?.Connection;
    public IDisposable SyncLock()
    {
        var name = work ? "work-sync.lock" : "sync.lock";
        if (!SourcePolicy.SafeFile(root, name)) throw new AgentException("storage_reparse_point");
        try { return new FileStream(Path.Combine(root, name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new AgentException("sync_already_running"); }
    }
    private sealed record ConnectionEnvelope(Connection? Connection);
}
