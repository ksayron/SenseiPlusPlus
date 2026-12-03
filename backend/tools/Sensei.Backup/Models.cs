using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.AccessControl;

namespace Sensei.Backup;

public sealed class BackupException(string code, string? database = null) : Exception(code)
{
    public string Code { get; } = code;
    public string? Database { get; } = database;
}

public static class BackupJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public static async Task<T> Read<T>(string path, CancellationToken ct = default) =>
        JsonSerializer.Deserialize<T>(await File.ReadAllTextAsync(path, ct), Options) ?? throw new BackupException("metadata_invalid");
    public static Task Write<T>(string path, T value, CancellationToken ct = default) =>
        File.WriteAllTextAsync(path, JsonSerializer.Serialize(value, Options), ct);
    public static async Task Atomic<T>(string path, T value, CancellationToken ct = default)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { await Write(temporary, value, ct); File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public sealed record TableFingerprint(string Schema, string Name, long Rows, string Sha256);
public sealed record BackupManifest(int Format, string Id, DateTimeOffset CreatedAt, int PostgreSqlMajor,
    string PostgreSqlVersion, string Build, string[] Migrations, TableFingerprint[] Tables, string DumpSha256);
public sealed record BackupFile(string Name, long Bytes, string Sha256);
public sealed record BackupReceipt(string Kind, int Format, string Id, DateTimeOffset CreatedAt, BackupFile[] Files)
{
    public bool Valid => Kind == "sensei-backup" && Format == 1 && Regex.IsMatch(Id ?? "", "^[a-f0-9]{32}$")
        && Files is { Length: 2 } && Files.All(f => f is not null && f.Bytes > 0 && Regex.IsMatch(f.Sha256 ?? "", "^[A-Fa-f0-9]{64}$"))
        && Files.Select(f => f.Name).Order().SequenceEqual(new[] { "database.dump.age", "manifest.json.age" });
}
public sealed record OperationReport(bool Ok, string Code, string OperationId, DateTimeOffset At, long DurationMs,
    string? BackupId = null, string? Database = null, object? Details = null);
public sealed record BackupStatus(DateTimeOffset? LastBackupAt = null, DateTimeOffset? LastVerifiedAt = null, string? LastVerifiedBackupId = null);

public sealed record BackupSettings
{
    public string RepositoryRoot { get; init; } = "";
    public string Directory { get; init; } = OperatingSystem.IsWindows() ? @"D:\SenseiBackups" : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "SenseiBackups");
    public string AgePath { get; init; } = Path.Combine(StateDirectory, "age", OperatingSystem.IsWindows() ? "age.exe" : "age");
    public string RecipientFile { get; init; } = Path.Combine(StateDirectory, "recipient.txt");
    public string EnvFile { get; init; } = "";
    public string? Container { get; init; }
    public string ConnectionEnvironment { get; init; } = "ConnectionStrings__Sensei";
    public int Keep { get; init; } = 7;
    public int TimeoutSeconds { get; init; } = 7200;
    public static string StateDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sensei", "Backup");
    public static string DefaultConfig => Path.Combine(StateDirectory, "backup.json");
    public static string DefaultIdentity => Path.Combine(StateDirectory, "keys", "recovery.agekey");

    public BackupSettings Normalize()
    {
        if (string.IsNullOrWhiteSpace(RepositoryRoot) || !Path.IsPathFullyQualified(RepositoryRoot)
            || !Path.IsPathFullyQualified(Directory) || Keep is < 1 or > 365 || TimeoutSeconds is < 10 or > 86400)
            throw new BackupException("configuration_invalid");
        var root = Path.GetFullPath(RepositoryRoot);
        var output = Path.GetFullPath(Directory);
        if (Paths.Within(output, root) || Paths.Within(root, output) || Path.GetPathRoot(output) == output)
            throw new BackupException("backup_directory_unsafe");
        Paths.NoLinks(output);
        return this with { RepositoryRoot = root, Directory = output,
            AgePath = Path.GetFullPath(AgePath), RecipientFile = Path.GetFullPath(RecipientFile),
            EnvFile = Path.GetFullPath(string.IsNullOrWhiteSpace(EnvFile) ? Path.Combine(root, ".env") : EnvFile) };
    }
}

public static class Paths
{
    public static bool Within(string candidate, string parent) => string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(parent), Comparison)
        || Path.GetFullPath(candidate).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar, Comparison);
    private static StringComparison Comparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    public static void NoLinks(string path)
    {
        for (var entry = new DirectoryInfo(Path.GetFullPath(path)); entry is not null; entry = entry.Parent)
            if (entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new BackupException("path_link_rejected");
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new BackupException("path_link_rejected");
    }
    public static void PrivateFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            var security = new System.Security.AccessControl.FileSecurity();
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User!, System.Security.AccessControl.FileSystemRights.FullControl,
                System.Security.AccessControl.AccessControlType.Allow));
            new FileInfo(path).SetAccessControl(security);
        }
        else File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}
