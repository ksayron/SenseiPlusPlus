using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Authentication;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Learning.Infrastructure;
using Sensei.Modules.Evidence.Infrastructure;
using Sensei.Modules.Interviews.Infrastructure;
using Sensei.Modules.Organizations.Infrastructure;

namespace Sensei.Host.Persistence;

/// <summary>Offline maintenance: constructing this context never starts a web host or worker.</summary>
public static class BackupRecovery
{
    public static string[] Migrations => typeof(BackupRecovery).Assembly.GetTypes()
        .Select(t => t.GetCustomAttribute<MigrationAttribute>()?.Id).OfType<string>()
        .Order(StringComparer.Ordinal).ToArray();

    public static SenseiDbContext Context(string connectionString) => new(
        new DbContextOptionsBuilder<SenseiDbContext>().UseNpgsql(connectionString,
            o => o.MigrationsAssembly(typeof(BackupRecovery).Assembly.FullName)).UseOpenIddict().Options,
        new SenseiModelAssemblies([
            typeof(OrganizationInfrastructure).Assembly,
            typeof(IdentityInfrastructure).Assembly, typeof(LearningInfrastructure).Assembly,
            typeof(EvidenceInfrastructure).Assembly,
            typeof(InterviewInfrastructure).Assembly, typeof(BackupRecovery).Assembly]));

    public static async Task<object> FinalizeAsync(string connectionString, string expectedDatabase, CancellationToken ct = default)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(expectedDatabase, "^sensei_restore_[a-f0-9]{32}$"))
            throw new InvalidOperationException("recovery_target_invalid");
        await using var db = Context(connectionString);
        if (db.Database.GetDbConnection().Database != expectedDatabase)
            throw new InvalidOperationException("recovery_target_invalid");
        if (!(await db.Database.GetAppliedMigrationsAsync(ct)).SequenceEqual(Migrations))
            throw new InvalidOperationException("schema_incompatible");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var accounts = await db.Set<LoginAccount>().ToListAsync(ct);
        foreach (var account in accounts)
        {
            account.SecurityStamp = Guid.NewGuid().ToString("N");
            account.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        }
        var grants = await db.Set<CliGrant>().ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true), ct);
        var mobileGrants = await db.Set<MobileGrant>().ExecuteUpdateAsync(s => s.SetProperty(x => x.Revoked, true), ct);
        // OpenIddict's mapped tables/columns are discovered from EF rather than hard-coded naming conventions.
        foreach (var type in db.Model.GetEntityTypes().Where(t => t.ClrType.Name.StartsWith("OpenIddictEntityFrameworkCore", StringComparison.Ordinal)
                     && (t.ClrType.Name.Contains("Token", StringComparison.Ordinal) || t.ClrType.Name.Contains("Authorization", StringComparison.Ordinal))))
        {
            var table = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(type.GetTableName()!, type.GetSchema());
            var status = type.FindProperty("Status")!.GetColumnName(table)!;
            static string Q(string x) => "\"" + x.Replace("\"", "\"\"") + "\"";
            var name = (type.GetSchema() is { } schema ? Q(schema) + "." : "") + Q(table.Name);
            // Identifiers come exclusively from EF's compiled model and are SQL-quoted above.
            var sql = $"UPDATE {name} SET {Q(status)} = 'revoked'";
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }
        await db.Set<ExternalAuthFlow>().ExecuteDeleteAsync(ct);
        await db.Set<IdentityUserToken<Guid>>().Where(x => x.LoginProvider != Sensei.Host.Authentication.WorkAuthenticator.Provider || x.Name != "active").ExecuteDeleteAsync(ct);
        // A restored snapshot may contain answers whose original server deadline has passed.
        // Remove them while the database is still isolated, before a host can serve it.
        var expiredQuestionnaires = await db.Set<Sensei.Host.Reports.WorkReportDetails>()
            .Where(x => x.ExpiresAt <= DateTimeOffset.UtcNow).ExecuteDeleteAsync(ct);
        var jobs = await db.Set<AssessmentJob>().Where(j => j.State == AssessmentState.Queued || j.State == AssessmentState.Running || j.State == AssessmentState.Retry).ToListAsync(ct);
        foreach (var job in jobs)
        {
            job.Cancel(DateTimeOffset.UtcNow);
            job.FailureCode = "RestoredBackupRequiresResubmission";
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new { accounts = accounts.Count, revokedGrants = grants, revokedMobileGrants = mobileGrants, cancelledJobs = jobs.Count, expiredQuestionnaires };
    }

    public static async Task<int> CommandAsync(string[] args)
    {
        try
        {
            var database = args.SingleOrDefault(a => a.StartsWith("--target-database=", StringComparison.Ordinal))?["--target-database=".Length..]
                ?? throw new InvalidOperationException("recovery_target_invalid");
            var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Sensei")
                ?? throw new InvalidOperationException("connection_missing");
            Console.WriteLine(JsonSerializer.Serialize(await FinalizeAsync(connection, database)));
            return 0;
        }
        catch { Console.WriteLine("{\"ok\":false,\"code\":\"recovery_finalize_failed\"}"); return 1; }
    }
}
