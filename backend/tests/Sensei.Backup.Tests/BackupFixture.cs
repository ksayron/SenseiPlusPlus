using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Sensei.Host.Persistence;
using Sensei.Backup;
using Testcontainers.PostgreSql;

namespace Sensei.Backup.Tests;

public sealed class BackupIntegrationFactAttribute : FactAttribute
{
    public BackupIntegrationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SENSEI_BACKUP_INTEGRATION") != "1") Skip = "Set SENSEI_BACKUP_INTEGRATION=1 and install age 1.3.2 to run real Docker recovery tests.";
    }
}

[CollectionDefinition("backup-postgres", DisableParallelization = true)]
public sealed class BackupCollection : ICollectionFixture<BackupFixture>;

public sealed class BackupFactory(string connection) : WebApplicationFactory<global::Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sensei"] = connection,
            ["Authentication:EnableTestOwnerHeader"] = "false", ["Database:SeedDevelopmentOwner"] = "false"
        }));
    }
}

public sealed class BackupFixture : IAsyncLifetime
{
    public PostgreSqlContainer Container { get; } = new PostgreSqlBuilder("postgres:18-alpine").WithDatabase("sensei_backup_tests")
        .WithUsername("sensei").WithPassword("Disposable-Backup-Password1!").Build();
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "sensei-backup-tests-" + Guid.NewGuid().ToString("N"));
    public string Identity => Path.Combine(Root, "keys", "recovery.agekey");
    private readonly string connectionVariable = "SENSEI_BACKUP_TEST_" + Guid.NewGuid().ToString("N");
    public BackupEngine Engine { get; private set; } = null!;
    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("SENSEI_BACKUP_INTEGRATION") != "1") return;
        Directory.CreateDirectory(Root);
        await Container.StartAsync();
        Environment.SetEnvironmentVariable(connectionVariable, Container.GetConnectionString());
        Engine = new(new BackupSettings { RepositoryRoot = FindRoot(), Directory = Path.Combine(Root, "archives"),
            AgePath = Environment.GetEnvironmentVariable("SENSEI_BACKUP_AGE") ?? Path.Combine(BackupSettings.StateDirectory, "age", OperatingSystem.IsWindows() ? "age.exe" : "age"),
            RecipientFile = Path.Combine(Root, "recipient.txt"), Container = Container.Id, ConnectionEnvironment = connectionVariable, Keep = 2 });
        await using var db = BackupRecovery.Context(Container.GetConnectionString());
        await db.Database.MigrateAsync();
        using var gate = Engine.Lock();
        await Engine.InitKey(Identity, CancellationToken.None);
    }
    public async Task DisposeAsync()
    {
        Environment.SetEnvironmentVariable(connectionVariable, null);
        await Container.DisposeAsync();
        var full = Path.GetFullPath(Root);
        if (Directory.Exists(full) && Paths.Within(full, Path.GetTempPath()) && Path.GetFileName(full).StartsWith("sensei-backup-tests-", StringComparison.Ordinal)) Directory.Delete(full, true);
    }
    private static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "compose.yaml"))) return d.FullName;
        throw new InvalidOperationException("Repository not found.");
    }
}
