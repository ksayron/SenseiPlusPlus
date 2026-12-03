using System.Text;
using Sensei.Backup;
using Sensei.Host.Persistence;

namespace Sensei.Backup.Tests;

public sealed class BackupUnitTests
{
    private static BackupSettings Settings(string folder) => new() { RepositoryRoot = Path.Combine(folder, "workspace"), Directory = Path.Combine(folder, "archives") };

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public void Invalid_retention_is_rejected(int keep)
    {
        var settings = Settings(Path.GetTempPath()) with { Keep = keep };
        Assert.Equal("configuration_invalid", Assert.Throws<BackupException>(() => settings.Normalize()).Code);
    }

    [Fact]
    public void Backup_directory_cannot_be_repository_or_its_ancestor()
    {
        var folder = Path.Combine(Path.GetTempPath(), "sensei-backup-tests-" + Guid.NewGuid().ToString("N"));
        var settings = Settings(folder);
        Assert.Equal("backup_directory_unsafe", Assert.Throws<BackupException>(() => (settings with { Directory = settings.RepositoryRoot }).Normalize()).Code);
        Assert.Throws<BackupException>(() => (settings with { Directory = Path.Combine(settings.RepositoryRoot, "nested") }).Normalize());
        Assert.Throws<BackupException>(() => (settings with { Directory = folder }).Normalize());
    }

    [Fact]
    public void Lock_loser_cannot_enter_until_owner_releases()
    {
        var folder = Path.Combine(Path.GetTempPath(), "sensei-backup-tests-" + Guid.NewGuid().ToString("N"));
        var engine = new BackupEngine(Settings(folder));
        using (engine.Lock()) Assert.Equal("backup_busy", Assert.Throws<BackupException>(() => engine.Lock()).Code);
        using (engine.Lock()) { }
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Foreign_and_incomplete_directories_are_not_listed_as_backups()
    {
        var folder = Path.Combine(Path.GetTempPath(), "sensei-backup-tests-" + Guid.NewGuid().ToString("N"));
        var engine = new BackupEngine(Settings(folder));
        using (engine.Lock())
        {
            Directory.CreateDirectory(Path.Combine(engine.Settings.Directory, ".partial-" + new string('a', 32)));
            var foreign = Path.Combine(engine.Settings.Directory, new string('b', 32)); Directory.CreateDirectory(foreign);
            await File.WriteAllTextAsync(Path.Combine(foreign, "receipt.json"), "{}");
            var json = System.Text.Json.JsonSerializer.SerializeToElement(await engine.List(CancellationToken.None), BackupJson.Options);
            Assert.Equal(0, json.GetProperty("backups").GetArrayLength());
            Assert.Equal(1, json.GetProperty("incomplete").GetArrayLength());
        }
        Directory.Delete(folder, true);
    }

    [Fact]
    public void Receipt_requires_exact_known_file_names_and_digest_shapes()
    {
        var receipt = new BackupReceipt("sensei-backup", 1, new string('a', 32), DateTimeOffset.UtcNow,
            [new("database.dump.age", 1, new string('0', 64)), new("manifest.json.age", 1, new string('0', 64))]);
        Assert.True(receipt.Valid);
        Assert.False((receipt with { Id = "../escape" }).Valid);
        Assert.False((receipt with { Files = [receipt.Files[0], receipt.Files[0]] }).Valid);
        Assert.False((receipt with { Files = [new("../database.dump.age", 1, new string('0', 64)), receipt.Files[1]] }).Valid);
        Assert.False((receipt with { Format = 2 }).Valid);
    }

    [Fact]
    public async Task Missing_process_is_reported_without_exposing_path()
    {
        var error = await Assert.ThrowsAsync<BackupException>(() => Processes.Run(new("sensei-nonexistent-secret-path", [], "dependency_missing"), null, CancellationToken.None));
        Assert.Equal("dependency_missing", error.Code);
    }

    [Fact]
    public async Task Recovery_cannot_finalize_working_database()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => BackupRecovery.FinalizeAsync("Host=localhost;Database=sensei", "sensei"));
        Assert.Equal("recovery_target_invalid", error.Message);
    }

    [Fact]
    public void Migration_contract_is_nonempty_unique_and_sorted()
    {
        var migrations = BackupRecovery.Migrations;
        Assert.NotEmpty(migrations);
        Assert.Equal(migrations.Distinct().Order(StringComparer.Ordinal), migrations);
    }

    [Fact]
    public async Task Cancellation_terminates_a_running_child_process()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var timer = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Processes.Run(new("pwsh",
            ["-NoProfile", "-NonInteractive", "-Command", "Start-Sleep -Seconds 60"], "child_failed"), null, cancellation.Token));
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task A_failed_consumer_does_not_leave_the_producer_running()
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var error = await Assert.ThrowsAsync<BackupException>(() => Processes.Pipe(new("pwsh",
            ["-NoProfile", "-NonInteractive", "-Command", "Start-Sleep -Seconds 60"], "child_failed"),
            new("sensei-consumer-does-not-exist", [], "consumer_missing"), Stream.Null, CancellationToken.None));
        Assert.Equal("consumer_missing", error.Code); Assert.True(timer.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_non_directory_destination_fails_without_touching_the_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), "sensei-backup-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var settings = Settings(folder);
        File.WriteAllText(settings.Directory, "Keep this file");
        Assert.Throws<IOException>(() => new BackupEngine(settings).Lock());
        Assert.Equal("Keep this file", File.ReadAllText(settings.Directory));
        Directory.Delete(folder, true);
    }
}
