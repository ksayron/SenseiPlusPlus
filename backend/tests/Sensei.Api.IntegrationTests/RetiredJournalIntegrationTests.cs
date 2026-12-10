using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class RetiredJournalIntegrationTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task Retired_routes_are_unavailable_and_fresh_databases_have_no_journal_schemas()
    {
        using var factory = fixture.CreateFactory();
        using var client = factory.CreateClient();
        foreach (var path in new[] { "/api/v1/work/episodes", "/api/v1/experience/entries", "/api/v1/experience/imports" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(path, null)).StatusCode);
        }
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.Equal(0, await JournalSchemaCount(db));
    }

    [Fact]
    public async Task Upgrade_deletes_journal_records_and_legacy_signals_but_preserves_learning_and_identity()
    {
        var database = "retired_journals_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(fixture.ConnectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {database}", admin)) await create.ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = database }.ConnectionString;
            using var factory = new SenseiWebApplicationFactory(connection);
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            await db.GetService<IMigrator>().MigrateAsync("20261203121430_MaterialLocalizations");
            var now = DateTimeOffset.UtcNow;
            var owner = UserAccount.Create("retirement@example.test", "Retirement fixture", "en", "en", "UTC", now);
            var concept = Concept.Create("retirement", "Retirement fixture", "Preserved concept", "en", ConceptDifficulty.Beginner, now);
            // Seed against the historical schema, before account-type columns exist.
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO identity.users (id,email,display_name,ui_locale,answer_language,time_zone,created_at,version) VALUES ({owner.Id},{owner.Email},{owner.DisplayName},{owner.UiLocale},{owner.AnswerLanguage},{owner.TimeZone},{now},{owner.Version})");
            db.Add(concept);
            await db.SaveChangesAsync();
            var goal = new LearningGoal { OwnerId = owner.Id, Intention = "Preserved learning goal" };
            var active = EvidenceObservation.Create(owner.Id, concept.Id, "Preserved signal", EvidenceSignalKind.SelfDeclaration,
                EvidenceSourceKind.Declaration, Guid.NewGuid(), AssistanceLevel.None, "Fixture", now);
            var retired = EvidenceObservation.Create(owner.Id, concept.Id, "Retired signal", EvidenceSignalKind.ProfessionalExposure,
                EvidenceSourceKind.Declaration, Guid.NewGuid(), AssistanceLevel.None, "Fixture", now);
            db.AddRange(goal, active, retired);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE evidence.observations SET source_kind = 'WorkEpisode' WHERE id = {retired.Id}");
            var entry = Guid.NewGuid(); var episode = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO experience.entries (id, owner_id, is_archived, created_at, version) VALUES ({entry}, {owner.Id}, false, {now}, 1)");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO work_reflection.work_episodes (id, owner_id, title, setting, event_date, role, summary, is_archived, created_at, updated_at, version) VALUES ({episode}, {owner.Id}, 'Retired episode', 'PersonalProject', CURRENT_DATE, 'Developer', 'Fixture', false, {now}, {now}, 1)");
            // Some older installations also had additional context tables.
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE work_reflection.context_snapshots (id uuid PRIMARY KEY)");
            await db.GetService<IMigrator>().MigrateAsync("20261203184259_RetireWorkJournals");
            db.ChangeTracker.Clear();
            Assert.Equal(0, await JournalSchemaCount(db));
            Assert.True(await db.Set<UserAccount>().AnyAsync(x => x.Id == owner.Id));
            Assert.True(await db.Set<Concept>().AnyAsync(x => x.Id == concept.Id));
            Assert.True(await db.Set<LearningGoal>().AnyAsync(x => x.Id == goal.Id));
            Assert.True(await db.Set<EvidenceObservation>().AnyAsync(x => x.Id == active.Id));
            Assert.False(await db.Set<EvidenceObservation>().AnyAsync(x => x.Id == retired.Id));
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE {database} WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static Task<int> JournalSchemaCount(SenseiDbContext db) => db.Database.SqlQueryRaw<int>(
        "SELECT count(*)::int AS \"Value\" FROM pg_namespace WHERE nspname IN ('experience', 'work_reflection')").SingleAsync();
}
