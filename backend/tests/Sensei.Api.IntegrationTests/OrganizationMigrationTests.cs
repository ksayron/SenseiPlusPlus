using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Evidence.Domain;
using Testcontainers.PostgreSql;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class OrganizationMigrationTests
{
    [Fact]
    public async Task Upgrade_keeps_personal_account_learning_code_history_and_offline_grant_unchanged()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").WithDatabase("organization_migration").WithUsername("sensei").WithPassword("migration_fixture").Build();
        await postgres.StartAsync();
        await using var factory = new SenseiWebApplicationFactory(postgres.GetConnectionString(), testOwners: false);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261203184259_RetireWorkJournals");
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO identity.users (id,email,display_name,ui_locale,answer_language,time_zone,created_at,version) VALUES ({owner},'retained@example.test','Retained learner','ru','en','UTC',{now},3)");
        var session = new LearningSession { OwnerId = owner, RequestedCount = 1, ActualCount = 1, CreatedAt = now, UpdatedAt = now };
        var check = new CodeQuizAssessment { Id = Guid.NewGuid(), OwnerId = owner, Title = "Private existing code check", PayloadJson = "{}", Model = "fixture", StageFingerprint = new string('a', 64), Digest = new string('b', 64), ReceivedAt = now };
        var offline = new OfflinePackGrant { OwnerId = owner, Digest = new string('c', 64), ContentJson = "{\"retained\":true}", IssuedAt = now };
        db.AddRange(session, check, offline);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        async Task<string[]> Snapshot() => [JsonSerializer.Serialize(await db.Set<LearningSession>().SingleAsync(x => x.Id == session.Id)), JsonSerializer.Serialize(await db.Set<CodeQuizAssessment>().SingleAsync(x => x.Id == check.Id)), JsonSerializer.Serialize(await db.Set<OfflinePackGrant>().SingleAsync(x => x.Id == offline.Id))];
        var before = await Snapshot();
        db.ChangeTracker.Clear();
        await migrator.MigrateAsync("20261205164035_CompanyModelConnection");
        db.ChangeTracker.Clear();
        var account = await db.Set<UserAccount>().SingleAsync(x => x.Id == owner);
        Assert.Equal(AccountType.Personal, account.AccountType);
        Assert.Null(account.OrganizationId);
        Assert.Equal(3, account.Version);
        Assert.Equal("Retained learner", account.DisplayName);
        Assert.Equal("retained@example.test", account.Email);
        Assert.Equal(before, await Snapshot());
        Assert.Equal(new[]{"20261205222001_PracticeScenariosAndAssessmentReset"}, await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
