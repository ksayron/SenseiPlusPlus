using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Sensei.Backup;

public static class BackupProgram
{
    private static readonly string[] ValueOptions = ["config", "root", "directory", "age", "recipient-file", "identity", "env-file", "container", "connection-env", "keep", "timeout", "id", "task-name"];
    public static async Task<int> Main(string[] args)
    {
        var json = args.Contains("--json", StringComparer.Ordinal);
        var operation = Guid.NewGuid().ToString("N");
        var timer = Stopwatch.StartNew();
        BackupEngine? engine = null;
        FileStream? gate = null;
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            if (args.Length == 0 || args[0] is "help" or "--help")
            {
                Console.WriteLine("Sensei.Backup: doctor | init-key | create [--scheduled] | list | verify --id ID | restore --id ID | schedule install/status/remove\nOptions: --config PATH --root PATH --directory PATH --age PATH --recipient-file PATH --identity PATH --env-file PATH --json\nRecovery always creates a new database. See docs/25-backup-and-recovery.md.");
                return 0;
            }
            var command = args[0];
            var subcommand = command == "schedule" && args.Length > 1 ? args[1] : null;
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = subcommand is null ? 1 : 2; i < args.Length; i++)
            {
                if (args[i] is "--json" or "--scheduled") continue;
                if (!args[i].StartsWith("--", StringComparison.Ordinal) || !ValueOptions.Contains(args[i][2..]) || i + 1 == args.Length)
                    throw new BackupException("arguments_invalid");
                if (!options.TryAdd(args[i][2..], args[++i])) throw new BackupException("arguments_invalid");
            }
            var configPath = Path.GetFullPath(options.GetValueOrDefault("config", BackupSettings.DefaultConfig));
            var settings = File.Exists(configPath) ? await BackupJson.Read<BackupSettings>(configPath, cancellation.Token) : new BackupSettings();
            settings = settings with
            {
                RepositoryRoot = options.GetValueOrDefault("root") ?? (settings.RepositoryRoot.Length > 0 ? settings.RepositoryRoot : FindRoot()),
                Directory = options.GetValueOrDefault("directory", settings.Directory), AgePath = options.GetValueOrDefault("age", settings.AgePath),
                RecipientFile = options.GetValueOrDefault("recipient-file", settings.RecipientFile), EnvFile = options.GetValueOrDefault("env-file", settings.EnvFile),
                Container = options.GetValueOrDefault("container") ?? settings.Container, ConnectionEnvironment = options.GetValueOrDefault("connection-env", settings.ConnectionEnvironment),
                Keep = options.TryGetValue("keep", out var keep) ? int.Parse(keep, System.Globalization.CultureInfo.InvariantCulture) : settings.Keep,
                TimeoutSeconds = options.TryGetValue("timeout", out var timeout) ? int.Parse(timeout, System.Globalization.CultureInfo.InvariantCulture) : settings.TimeoutSeconds
            };
            engine = new(settings); settings = engine.Settings;
            cancellation.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
            gate = engine.Lock();
            object? details;
            string? id = null, database = null;
            var code = command;
            switch (command)
            {
                case "doctor": details = await engine.Doctor(cancellation.Token); code = "healthy"; break;
                case "init-key":
                    await engine.CheckAge(cancellation.Token);
                    details = await engine.InitKey(options.GetValueOrDefault("identity", BackupSettings.DefaultIdentity), cancellation.Token);
                    if (!File.Exists(configPath))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
                        await using var file = new FileStream(configPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        await JsonSerializer.SerializeAsync(file, settings, BackupJson.Options, cancellation.Token);
                    }
                    code = "key_created"; break;
                case "create":
                    var receipt = await engine.Create(args.Contains("--scheduled", StringComparer.Ordinal), cancellation.Token);
                    details = receipt; id = receipt?.Id; code = receipt is null ? "already_backed_up_today" : "created"; break;
                case "list": details = await engine.List(cancellation.Token); code = "listed"; break;
                case "verify":
                case "restore":
                    id = options.GetValueOrDefault("id") ?? throw new BackupException("backup_id_required");
                    var recovered = await engine.Recover(id, options.GetValueOrDefault("identity", BackupSettings.DefaultIdentity), command == "verify", cancellation.Token);
                    database = recovered.Database;
                    details = new { preparation = recovered.Preparation, temporaryDatabaseRemoved = command == "verify",
                        instruction = command == "restore" ? "Stop the backend, set the Database component of ConnectionStrings__Sensei to the reported database, restore deployment secrets separately, then restart and sign in. The working database was not changed." : "The full encrypted backup was restored and all table fingerprints matched." };
                    code = command == "verify" ? "verified" : "restored"; break;
                case "schedule":
                    if (subcommand is not ("install" or "status" or "remove")) throw new BackupException("arguments_invalid");
                    if (!OperatingSystem.IsWindows()) throw new BackupException("schedule_windows_only");
                    if (subcommand == "install" && !File.Exists(Path.Combine(AppContext.BaseDirectory, "backup-published.marker")))
                        throw new BackupException("publish_required");
                    if (subcommand == "install" && !File.Exists(configPath)) throw new BackupException("configuration_missing");
                    var output = await Processes.Run(new("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File",
                        Path.Combine(AppContext.BaseDirectory, "Backup-Schedule.ps1"), "-Action", subcommand, "-ConfigPath", configPath,
                        "-TaskName", options.GetValueOrDefault("task-name", "SenseiBackup"), "-ToolPath", Path.Combine(AppContext.BaseDirectory, "Sensei.Backup.exe")], "schedule_failed"), null, cancellation.Token);
                    details = JsonSerializer.Deserialize<JsonElement>(output); code = "schedule_" + subcommand; break;
                default: throw new BackupException("arguments_invalid");
            }
            var report = new OperationReport(true, code, operation, DateTimeOffset.UtcNow, timer.ElapsedMilliseconds, id, database, details);
            await engine.Record(report);
            Print(report, json);
            return 0;
        }
        catch (Exception error)
        {
            var code = error switch
            {
                BackupException known => known.Code,
                OperationCanceledException => cancellation.IsCancellationRequested ? "operation_cancelled_or_timed_out" : "operation_cancelled",
                UnauthorizedAccessException => "access_denied",
                Npgsql.PostgresException => "database_operation_failed",
                Npgsql.NpgsqlException => "postgres_unavailable",
                JsonException => "metadata_invalid",
                FormatException or ArgumentException => "arguments_invalid",
                FileNotFoundException or DirectoryNotFoundException => "file_missing",
                IOException => "io_failed",
                _ => "operation_failed"
            };
            var report = new OperationReport(false, code, operation, DateTimeOffset.UtcNow, timer.ElapsedMilliseconds,
                Database: (error as BackupException)?.Database);
            // A lock loser must not write into the active operation's directory.
            if (engine is not null && gate is not null) try { await engine.Record(report); } catch { }
            Print(report, json);
            return code == "arguments_invalid" ? 2 : 1;
        }
        finally { gate?.Dispose(); Console.CancelKeyPress -= cancel; }
    }

    private static void Print(OperationReport report, bool json)
    {
        if (json) { Console.WriteLine(JsonSerializer.Serialize(report, BackupJson.Options)); return; }
        Console.WriteLine($"{(report.Ok ? "OK" : "FAILED")}: {report.Code} ({report.DurationMs} ms); operation {report.OperationId}");
        if (report.BackupId is not null) Console.WriteLine("Backup: " + report.BackupId);
        if (report.Database is not null) Console.WriteLine("Database: " + report.Database);
        if (report.Details is not null) Console.WriteLine(JsonSerializer.Serialize(report.Details, BackupJson.Options));
    }
    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(Environment.CurrentDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "compose.yaml")) && Directory.Exists(Path.Combine(directory.FullName, "backend"))) return directory.FullName;
        throw new BackupException("repository_root_required");
    }
}
