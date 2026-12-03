using System.Data;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using Sensei.Host.Persistence;

namespace Sensei.Backup;

public sealed class BackupEngine
{
    public BackupSettings Settings { get; }
    public Postgres Database { get; }
    public BackupEngine(BackupSettings settings) { Settings = settings.Normalize(); Database = new(Settings); }

    public FileStream Lock()
    {
        Paths.NoLinks(Settings.Directory);
        Directory.CreateDirectory(Settings.Directory);
        var path = Path.Combine(Settings.Directory, ".sensei-backup.lock");
        Paths.NoLinks(path);
        try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new BackupException("backup_busy"); }
    }

    public async Task CheckAge(CancellationToken ct)
    {
        var version = Encoding.UTF8.GetString(await Processes.Run(new(Settings.AgePath, ["--version"], "age_unavailable"), null, ct)).Trim();
        if (version is not ("v1.3.2" or "1.3.2")) throw new BackupException("age_version_unsupported");
    }
    public async Task<object> Doctor(CancellationToken ct)
    {
        await CheckAge(ct);
        await Recipient(ct);
        await Database.Check(ct);
        var status = await List(ct);
        await using var connection = await Database.Open(null, ct);
        var migrations = await Postgres.Migrations(connection, null, ct);
        return new { age = "1.3.2", postgres = 18, status, privateKeyRequiredForCreation = false,
            sourceMigrations = migrations, buildMigrations = BackupRecovery.Migrations,
            canPrepareRecoveryWithThisBuild = migrations.SequenceEqual(BackupRecovery.Migrations) };
    }

    private async Task<string> Recipient(CancellationToken ct)
    {
        if (!File.Exists(Settings.RecipientFile)) throw new BackupException("recipient_missing");
        var text = (await File.ReadAllTextAsync(Settings.RecipientFile, ct)).Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(text, "^age1[0-9a-z]{58}$")) throw new BackupException("recipient_invalid");
        return text;
    }
    private ProcessSpec Encrypt(string recipient) => new(Settings.AgePath, ["--encrypt", "--recipient", recipient], "encryption_failed");
    private ProcessSpec Decrypt(string file, string identity)
    {
        Paths.NoLinks(identity);
        if (!File.Exists(identity)) throw new BackupException("identity_missing");
        if (Paths.Within(identity, Settings.Directory)) throw new BackupException("identity_location_unsafe");
        return new(Settings.AgePath, ["--decrypt", "--identity", Path.GetFullPath(identity), file], "decryption_failed");
    }
    public async Task<object> InitKey(string identity, CancellationToken ct)
    {
        await CheckAge(ct);
        identity = Path.GetFullPath(identity);
        if (Paths.Within(identity, Settings.Directory) || Paths.Within(identity, Settings.RepositoryRoot)) throw new BackupException("identity_location_unsafe");
        Paths.NoLinks(identity); Paths.NoLinks(Settings.RecipientFile);
        Directory.CreateDirectory(Path.GetDirectoryName(identity)!);
        Directory.CreateDirectory(Path.GetDirectoryName(Settings.RecipientFile)!);
        if (File.Exists(identity) || File.Exists(Settings.RecipientFile)) throw new BackupException("key_exists");
        var temporaryIdentity = identity + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var temporaryRecipient = Settings.RecipientFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var keygen = Path.Combine(Path.GetDirectoryName(Settings.AgePath)!, OperatingSystem.IsWindows() ? "age-keygen.exe" : "age-keygen");
        var key = await Processes.Run(new(keygen, [], "key_generation_failed"), null, ct, 4096);
        try
        {
            var recipient = Encoding.UTF8.GetString(await Processes.Run(new(keygen, ["-y"], "key_generation_failed"), key, ct, 4096)).Trim();
            await using (var privateFile = new FileStream(temporaryIdentity, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                Paths.PrivateFile(temporaryIdentity);
                await privateFile.WriteAsync(key, ct); await privateFile.FlushAsync(ct); privateFile.Flush(true);
            }
            await File.WriteAllTextAsync(temporaryRecipient, recipient + "\n", ct);
            File.Move(temporaryIdentity, identity, false);
            File.Move(temporaryRecipient, Settings.RecipientFile, false);
            return new { identity, recipientFile = Settings.RecipientFile, recipient, instruction = "Store the recovery identity separately from backups, including an independent offline copy." };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            if (File.Exists(temporaryIdentity)) File.Delete(temporaryIdentity);
            if (File.Exists(temporaryRecipient)) File.Delete(temporaryRecipient);
        }
    }

    public async Task<BackupReceipt?> Create(bool scheduled, CancellationToken ct)
    {
        if (scheduled)
        {
            var day = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3)).Date;
            if ((await Receipts(ct)).Any(x => x.Receipt.CreatedAt.ToOffset(TimeSpan.FromHours(3)).Date == day)) return null;
        }
        await CheckAge(ct); await Database.Check(ct);
        var recipient = await Recipient(ct);
        var id = Guid.NewGuid().ToString("N");
        var at = DateTimeOffset.UtcNow;
        var pending = Path.Combine(Settings.Directory, ".partial-" + id);
        Directory.CreateDirectory(pending);
        var stage = "snapshot";
        try
        {
            await using var source = await Database.Open(null, ct);
            await using var tx = await source.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            await new NpgsqlCommand("SET TRANSACTION READ ONLY", source, tx).ExecuteNonQueryAsync(ct);
            var snapshot = (string)(await new NpgsqlCommand("SELECT pg_export_snapshot()", source, tx).ExecuteScalarAsync(ct))!;
            var migrations = await Postgres.Migrations(source, tx, ct);
            var fingerprints = await Postgres.Fingerprints(source, tx, ct);
            stage = "dump";
            var dumpPath = Path.Combine(pending, "database.dump.age");
            string dumpHash;
            await using (var output = new FileStream(dumpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                dumpHash = await Processes.Pipe(Database.Dump(snapshot), Encrypt(recipient), output, ct);
                await output.FlushAsync(ct); output.Flush(true);
            }
            var manifest = new BackupManifest(1, id, at, 18, source.PostgreSqlVersion.ToString(),
                typeof(BackupEngine).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
                migrations, fingerprints, dumpHash);
            await tx.CommitAsync(ct);
            stage = "manifest";
            var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, BackupJson.Options);
            try
            {
                var encrypted = await Processes.Run(Encrypt(recipient), manifestBytes, ct, 16 * 1024 * 1024);
                await File.WriteAllBytesAsync(Path.Combine(pending, "manifest.json.age"), encrypted, ct);
            }
            finally { CryptographicOperations.ZeroMemory(manifestBytes); }
            var receipt = new BackupReceipt("sensei-backup", 1, id, at,
                [await Describe(dumpPath, ct), await Describe(Path.Combine(pending, "manifest.json.age"), ct)]);
            await BackupJson.Write(Path.Combine(pending, "receipt.json"), receipt, ct);
            Directory.Move(pending, Path.Combine(Settings.Directory, id));
            await Rotate(ct);
            return receipt;
        }
        catch
        {
            if (Directory.Exists(pending))
                await BackupJson.Atomic(Path.Combine(pending, "failure.json"), new { kind = "sensei-backup-incomplete", id, at, stage }, CancellationToken.None);
            throw;
        }
    }

    private static async Task<BackupFile> Describe(string path, CancellationToken ct)
    {
        await using var input = File.OpenRead(path);
        return new(Path.GetFileName(path), input.Length, Convert.ToHexString(await SHA256.HashDataAsync(input, ct)));
    }

    private async Task<List<(string Path, BackupReceipt Receipt)>> Receipts(CancellationToken ct)
    {
        var result = new List<(string, BackupReceipt)>();
        if (!Directory.Exists(Settings.Directory)) return result;
        foreach (var path in Directory.EnumerateDirectories(Settings.Directory).Where(p => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(p), "^[a-f0-9]{32}$")))
        {
            try
            {
                Paths.NoLinks(path); Paths.NoLinks(Path.Combine(path, "receipt.json"));
                var receipt = await BackupJson.Read<BackupReceipt>(Path.Combine(path, "receipt.json"), ct);
                if (receipt.Valid && Path.GetFileName(path) == receipt.Id) result.Add((path, receipt));
            }
            catch (Exception e) when (e is IOException or JsonException or BackupException) { /* Foreign/incomplete entries are never rotated. */ }
        }
        return result.OrderByDescending(x => x.Item2.CreatedAt).ToList();
    }

    private async Task Rotate(CancellationToken ct)
    {
        foreach (var (path, receipt) in (await Receipts(ct)).Skip(Settings.Keep))
        {
            var allowed = new[] { "receipt.json", "database.dump.age", "manifest.json.age", "verification.json", "restore.json" };
            // Do not recurse: an unexpected file/subdirectory makes an entry ineligible for automatic deletion.
            var files = Directory.GetFiles(path);
            if (Directory.GetDirectories(path).Length != 0 || files.Any(f => !allowed.Contains(Path.GetFileName(f)))) continue;
            foreach (var file in files) Paths.NoLinks(file);
            foreach (var file in files) File.Delete(file);
            Directory.Delete(path);
        }
    }

    public async Task<object> List(CancellationToken ct)
    {
        var entries = await Receipts(ct);
        var items = new List<object>();
        var status = await Status(ct);
        DateTimeOffset? lastVerified = status.LastVerifiedAt;
        foreach (var (path, receipt) in entries)
        {
            DateTimeOffset? verified = null;
            try
            {
                var report = await BackupJson.Read<OperationReport>(Path.Combine(path, "verification.json"), ct);
                if (report.Ok && report.BackupId == receipt.Id && report.Code == "verified") verified = report.At;
            }
            catch (Exception e) when (e is IOException or JsonException) { }
            if (verified > lastVerified || lastVerified is null) lastVerified = verified;
            items.Add(new { receipt.Id, receipt.CreatedAt, lastVerifiedAt = verified, bytes = receipt.Files.Sum(f => f.Bytes) });
        }
        return new { directory = Settings.Directory, lastBackupAt = entries.FirstOrDefault().Receipt?.CreatedAt,
            lastVerifiedAt = lastVerified, lastVerifiedBackupId = status.LastVerifiedBackupId,
            lastVerifiedBackupRetained = entries.Any(e => e.Receipt.Id == status.LastVerifiedBackupId), backups = items,
            incomplete = Directory.Exists(Settings.Directory) ? Directory.EnumerateDirectories(Settings.Directory, ".partial-*").Select(Path.GetFileName).ToArray() : [] };
    }

    public async Task<(string Database, object? Preparation)> Recover(string id, string identity, bool verify, CancellationToken ct)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-f0-9]{32}$")) throw new BackupException("backup_id_invalid");
        var path = Path.Combine(Settings.Directory, id); Paths.NoLinks(path);
        var receipt = await BackupJson.Read<BackupReceipt>(Path.Combine(path, "receipt.json"), ct);
        if (!receipt.Valid || receipt.Id != id) throw new BackupException("metadata_invalid");
        await CheckAge(ct);
        foreach (var file in receipt.Files)
        {
            var filePath = Path.Combine(path, file.Name); Paths.NoLinks(filePath);
            var actual = await Describe(filePath, ct);
            if (actual != file) throw new BackupException("backup_integrity_failed");
        }
        var manifestBytes = await Processes.Run(Decrypt(Path.Combine(path, "manifest.json.age"), identity), null, ct, 16 * 1024 * 1024);
        BackupManifest manifest;
        try { manifest = JsonSerializer.Deserialize<BackupManifest>(manifestBytes, BackupJson.Options) ?? throw new BackupException("metadata_invalid"); }
        finally { CryptographicOperations.ZeroMemory(manifestBytes); }
        if (manifest.Format != 1 || manifest.Id != id || manifest.CreatedAt != receipt.CreatedAt || manifest.PostgreSqlMajor != 18
            || manifest.Migrations is null || manifest.Tables is null || manifest.Tables.Any(t => t is null)
            || manifest.DumpSha256 is null || !System.Text.RegularExpressions.Regex.IsMatch(manifest.DumpSha256, "^[A-F0-9]{64}$"))
            throw new BackupException("metadata_invalid");
        // Generic backup verification needs no application model. Only preparing an operational restore does.
        if (!verify && !manifest.Migrations.SequenceEqual(BackupRecovery.Migrations)) throw new BackupException("schema_incompatible");
        await Database.Check(ct);
        var database = verify ? "sensei_verify_" + Guid.NewGuid().ToString("N") : "sensei_restore_" + id;
        await Database.CreateDatabase(database, ct);
        var success = false;
        object? preparation = null;
        try
        {
            var actualHash = await Processes.Pipe(Decrypt(Path.Combine(path, "database.dump.age"), identity), Database.Restore(database), Stream.Null, ct);
            if (!string.Equals(actualHash, manifest.DumpSha256, StringComparison.Ordinal)) throw new BackupException("backup_integrity_failed");
            await using (var target = await Database.Open(database, ct))
            await using (var tx = await target.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
            {
                if (!(await Postgres.Migrations(target, tx, ct)).SequenceEqual(manifest.Migrations)
                    || !(await Postgres.Fingerprints(target, tx, ct)).SequenceEqual(manifest.Tables))
                    throw new BackupException("restored_data_mismatch");
                await tx.CommitAsync(ct);
            }
            if (!verify) preparation = await BackupRecovery.FinalizeAsync(Database.ForDatabase(database), database, ct);
            success = true;
        }
        finally
        {
            if (verify || !success)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                try { await Database.DropDatabase(database, cleanup.Token); }
                catch { throw new BackupException("temporary_database_cleanup_failed", database); }
            }
        }
        return (database, preparation);
    }

    public async Task Record(OperationReport report)
    {
        var logs = Path.Combine(Settings.Directory, "operations"); Paths.NoLinks(logs); Directory.CreateDirectory(logs);
        await BackupJson.Atomic(Path.Combine(logs, report.OperationId + ".json"), report);
        if (report.Ok && report.Code is "created" or "verified")
        {
            var status = await Status(CancellationToken.None);
            status = report.Code == "created" ? status with { LastBackupAt = report.At }
                : status with { LastVerifiedAt = report.At, LastVerifiedBackupId = report.BackupId };
            await BackupJson.Atomic(Path.Combine(Settings.Directory, "status.json"), status);
        }
        if (report.Ok && report.BackupId is not null && report.Code is "verified" or "restored")
            await BackupJson.Atomic(Path.Combine(Settings.Directory, report.BackupId, report.Code == "verified" ? "verification.json" : "restore.json"), report);
        foreach (var file in Directory.EnumerateFiles(logs, "*.json"))
            if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(file), "^[a-f0-9]{32}\\.json$") && File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-7))
            { Paths.NoLinks(file); File.Delete(file); }
    }

    private async Task<BackupStatus> Status(CancellationToken ct)
    {
        var path = Path.Combine(Settings.Directory, "status.json"); Paths.NoLinks(path);
        if (!File.Exists(path)) return new();
        return await BackupJson.Read<BackupStatus>(path, ct);
    }
}
