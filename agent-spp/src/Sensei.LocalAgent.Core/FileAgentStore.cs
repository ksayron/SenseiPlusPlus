using System.Security.Cryptography;
using System.Text.Json;

namespace Sensei.LocalAgent.Core;

public sealed class FileAgentStore
{
    private readonly string root;
    private readonly IContentProtector protector;
    public FileAgentStore(string root, IContentProtector protector)
    {
        this.root = Path.GetFullPath(root);
        this.protector = protector;
        Directory.CreateDirectory(this.root);
        DeleteRetiredJournalState();
    }

    // Retired journal data is never read or migrated into code-check results.
    private void DeleteRetiredJournalState()
    {
        using var held = Acquire("state.lock", "state_busy");
        foreach (var name in new[] { "repositories.protected", "deleted.protected", "outbox.protected", "ide-monitoring.protected" })
            File.Delete(Full(name));
        var directory = Full("candidates");
        if (!Directory.Exists(directory)) return;
        foreach (var path in Directory.EnumerateFiles(directory, "*.protected"))
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _))
                File.Delete(Full("candidates/" + Path.GetFileName(path)));
        if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
    }

    public T WithLock<T>(Func<T> action)
    {
        using var held = Acquire("state.lock", "state_busy");
        return action();
    }
    private IDisposable Acquire(string relative, string code)
    {
        // State transactions are short, but an HTTP status read can overlap the
        // atomic DPAPI write. Retry acquiring the lock, never the domain operation.
        for (var attempt = 0; ; attempt++)
        {
            try { return new FileStream(Full(relative), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (code == "state_busy" && attempt < 12) { Thread.Sleep(Math.Min(100, 25 * (attempt + 1))); }
            catch (IOException) { throw new AgentException(code); }
        }
    }

    private string Full(string relative)
    {
        if (!SourcePolicy.SafeFile(root, relative.Replace('\\', '/'))) throw new AgentException("storage_reparse_point");
        return Path.Combine(root, relative);
    }
    public T? ReadDocument<T>(string relative) => Read<T>(relative);
    public IDisposable ActiveAccountLock() => Acquire("active-account.lock", "operation_in_progress");
    public IDisposable WorkModelLock(Guid id) => Acquire($"work-model-{id:N}.lock", "work_model_already_running");
    public IDisposable VerificationLock(Guid id) => Acquire($"review-observation-{id:N}.lock", "operation_in_progress");
    public IDisposable ReportDeliveryLock(Guid id) => Acquire($"report-delivery-{id:N}.lock", "report_delivery_busy");
    public void WriteDocument<T>(string relative, T value) => Write(relative, value);
    private T? Read<T>(string relative)
    {
        var path = Full(relative);
        if (!File.Exists(path)) return default;
        byte[]? plain = null;
        try
        {
            plain = protector.Unprotect(File.ReadAllBytes(path));
            return JsonSerializer.Deserialize<T>(plain, AgentJson.Options) ?? throw new AgentException("state_unreadable");
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or JsonException or NotSupportedException)
        { throw new AgentException("state_unreadable"); }
        finally { if (plain is not null) CryptographicOperations.ZeroMemory(plain); }
    }
    private void Write<T>(string relative, T value)
    {
        var target = Full(relative);
        // Never silently replace unreadable existing records.
        if (File.Exists(target)) _ = Read<T>(relative);
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var plain = AgentJson.Bytes(value);
        try
        {
            var encrypted = protector.Protect(plain);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(encrypted);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
