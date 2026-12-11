using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.Persistence;
using Sensei.Host.Reports;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class WorkReportIntegrationTests
{
    private static async Task<(Guid Owner, WorkReportSubmission Payload)> SeedReportScope(SenseiDbContext db, DateTimeOffset now, bool historicalSchema=false)
    {
        var company = Organization.Create("Retention fixture", now); db.Add(company);
        var owner = UserAccount.CreateWork(company.Id, $"retention-{Guid.NewGuid():N}@example.test", "Retained author", "en", "en", "UTC", now);
        if (!historicalSchema) db.Add(owner);
        else
        {
            // This migration fixture predates WorkAvatar; use the user columns present at the starting revision.
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO identity.users (id, email, display_name, ui_locale, answer_language, time_zone, created_at, version, account_type, organization_id)
                VALUES ({owner.Id}, {owner.Email}, {owner.DisplayName}, 'en', 'en', 'UTC', {now}, 1, 'Work', {company.Id})
                """);
        }
        var project = ProductProject.Create(company.Id, "Retention project", "", now); db.Add(project);
        var repository = RegisteredRepository.Register(company.Id, "Fixture", "https://gitlab.com/example/retention.git", now); db.Add(repository);
        db.Add(ProjectRepository.Link(company.Id, project.Id, repository.Id));
        db.Add(ProjectMembership.Assign(company.Id, project.Id, owner.Id, ProjectRole.Developer));
        db.Add(RepositoryAssignment.Assign(company.Id, project.Id, repository.Id, owner.Id));
        await db.SaveChangesAsync();
        var payload = Payload(company.Id, project.Id, repository.Id) with { CompletedAt = now.AddMinutes(-1), SchemaVersion = 2, Mode = "Reviewed" };
        return (owner.Id, payload with { Review = new(Guid.NewGuid(), 3, now.AddMinutes(-2), 2, ["Selected staged content only"],
            [new("left", "src/worker.cs", 8, "Low", "Naming convention", "The local name needs context.", "Clarify the convention.", "Medium", [], "Left", "Retained under the current convention."),
             new("disputed", "src/worker.cs", 10, "Info", "Retry concern", "The boundary is not visible.", "Check the transaction boundary.", "Low", ["No runtime tests"], "Disputed", "The transaction belongs to the caller.")]) });
    }

    [Theory]
    [InlineData(2027, 1, 31, 2027, 2, 28)]
    [InlineData(2028, 1, 31, 2028, 2, 29)]
    [InlineData(2028, 2, 29, 2028, 3, 29)]
    public async Task Calendar_expiry_keeps_review_and_original_receipt_without_resurrecting_answers(int y, int m, int d, int ey, int em, int ed)
    {
        var clock = new Clock { Now = new(y, m, d, 12, 34, 56, TimeSpan.Zero) };
        await using var factory = new Factory(fixture.ConnectionString, clock);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<WorkReportService>();
        var a = await SeedReportScope(db, clock.Now); var b = await SeedReportScope(db, clock.Now);
        var receipt = await service.Submit(a.Owner, a.Payload, default);
        Assert.Equal(new DateTimeOffset(ey, em, ed, 12, 34, 56, TimeSpan.Zero), receipt.DetailsExpireAt);
        clock.Now = receipt.DetailsExpireAt.AddTicks(-1);
        JsonElement Read(object value) => JsonSerializer.SerializeToElement(value, ReportCardContract.Json);
        Assert.Equal(JsonValueKind.Array, Read(await service.Detail(a.Owner, a.Payload.OrganizationId, a.Payload.ProjectId, a.Payload.Id, default)).GetProperty("questions").ValueKind);
        var unexpired = await service.Submit(b.Owner, b.Payload, default);
        clock.Now = receipt.DetailsExpireAt;
        var hidden = Read(await service.Detail(a.Owner, a.Payload.OrganizationId, a.Payload.ProjectId, a.Payload.Id, default));
        Assert.True(hidden.GetProperty("detailsExpired").GetBoolean()); Assert.Equal(JsonValueKind.Null, hidden.GetProperty("questions").ValueKind);
        Assert.Equal(2, hidden.GetProperty("review").GetProperty("findings").GetArrayLength());
        Assert.Equal(receipt, await service.Submit(a.Owner, a.Payload, default));
        Assert.True(await db.Set<WorkReportDetails>().AnyAsync(x => x.ReportId == a.Payload.Id)); // Hidden before physical cleanup.
        await service.Cleanup(default); Assert.Equal(0, await service.Cleanup(default));
        Assert.False(await db.Set<WorkReportDetails>().AnyAsync(x => x.ReportId == a.Payload.Id));
        Assert.True(await db.Set<WorkReportDetails>().AnyAsync(x => x.ReportId == b.Payload.Id));
        Assert.Equal(receipt, await service.Submit(a.Owner, a.Payload, default));
        Assert.False(await db.Set<WorkReportDetails>().AnyAsync(x => x.ReportId == a.Payload.Id));
        await Assert.ThrowsAsync<Sensei.BuildingBlocks.Api.ApiContractException>(() => service.Submit(a.Owner, a.Payload with { Model = "different" }, default));
        var rows = await db.Set<WorkReport>().AsNoTracking().Where(x => x.Id == a.Payload.Id || x.Id == b.Payload.Id).ToArrayAsync();
        Assert.Equal(2, rows.Length);
        Assert.All(rows, r => { Assert.NotNull(r.Review); Assert.DoesNotContain("stable operation identity", r.Review); Assert.DoesNotContain("criterion", r.Review); });
        Assert.Equal(unexpired.DetailsExpireAt, (await db.Set<WorkReportDetails>().AsNoTracking().SingleAsync(x => x.ReportId == b.Payload.Id)).ExpiresAt);
        await db.Set<WorkReport>().Where(x => x.Id == a.Payload.Id || x.Id == b.Payload.Id).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Migration_extracts_existing_review_atomically_before_cleanup_and_preserves_submission_identity()
    {
        var name = "sensei_restore_" + Guid.NewGuid().ToString("N");
        var connection = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = name, Pooling = false };
        await using var admin = new NpgsqlConnection(fixture.ConnectionString); await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin)) await create.ExecuteNonQueryAsync();
        try
        {
            await using var db = BackupRecovery.Context(connection.ConnectionString);
            await db.GetService<IMigrator>().MigrateAsync("20261207112120_WorkTechnicalReviews");
            var clock = new Clock { Now = new(2025, 1, 31, 10, 0, 0, TimeSpan.Zero) };
            var seed = await SeedReportScope(db, clock.Now, historicalSchema:true);
            var variants = new[] {
                seed.Payload,
                seed.Payload with { Id = Guid.NewGuid(), SchemaVersion = 1, Mode = null, Review = null },
                seed.Payload with { Id = Guid.NewGuid(), Mode = "HOTFIX", Questions = [], Review = null, Model = "", Assisted = false, AnswerAware = false, CompletedAt = default },
                seed.Payload with { Id = Guid.NewGuid() },
                seed.Payload with { Id = Guid.NewGuid() }
            }.Select(p => p with { CheckId = p.Id }).ToArray();
            var expected = new Dictionary<Guid, WorkReportReceipt>();
            for (var i = 0; i < variants.Length; i++)
            {
                var p = variants[i]; var submitted = i == 3 ? clock.Now.AddMonths(-2) : clock.Now;
                var expiry = submitted.AddMonths(1); var digest = ReportCardContract.Digest(p);
                expected[p.Id] = new(p.Id, digest, $"/work?project={p.ProjectId}&report={p.Id}", submitted, expiry);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO organizations.work_reports ("Id", "OrganizationId", "ProjectId", "RepositoryId", "AuthorId", "AuthorName", "Title", "Summary", "Model", "Mode", "Assisted", "AnswerAware", "CheckRevision", "Fingerprint", "Digest", "CompletedAt", "SubmittedAt", "DetailsExpireAt")
                    VALUES ({p.Id}, {p.OrganizationId}, {p.ProjectId}, {p.RepositoryId}, {seed.Owner}, 'Retained author', {p.Presentation.Title}, {p.Presentation.Summary}, {p.Model}, {p.Mode ?? "Quiz"}, {p.Assisted}, {p.AnswerAware}, {p.CheckRevision}, {p.Fingerprint}, {digest}, {p.CompletedAt}, {submitted}, {expiry})
                    """);
                if (i == 4) continue; // Already-cleaned review cannot be reconstructed.
                var payload = p.SchemaVersion == 1 ? JsonSerializer.Serialize(p.Questions, ReportCardContract.Json)
                    : JsonSerializer.Serialize(new { p.Questions, p.Review }, ReportCardContract.Json);
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO organizations.work_report_details (\"ReportId\", \"ExpiresAt\", \"Payload\") VALUES ({p.Id}, {expiry}, {payload}::jsonb)");
            }
            await db.Database.MigrateAsync();
            var migrated = await db.Set<WorkReport>().AsNoTracking().ToArrayAsync();
            Assert.Equal(5, migrated.Length);
            foreach (var row in migrated)
            {
                var receipt = expected[row.Id]; Assert.Equal(receipt.Digest, row.Digest); Assert.Equal(receipt.SubmittedAt, row.SubmittedAt); Assert.Equal(receipt.DetailsExpireAt, row.DetailsExpireAt);
                Assert.Equal(row.Id == variants[0].Id || row.Id == variants[3].Id, row.Review is not null);
            }
            foreach (var detail in await db.Set<WorkReportDetails>().AsNoTracking().ToArrayAsync())
            {
                using var json = JsonDocument.Parse(detail.Payload);
                Assert.True(json.RootElement.ValueKind == JsonValueKind.Array || !json.RootElement.TryGetProperty("review", out _));
            }
            Assert.Equal(JsonSerializer.SerializeToElement(seed.Payload.Review, ReportCardContract.Json).GetProperty("id").GetGuid(),
                JsonDocument.Parse(migrated.Single(x => x.Id == variants[3].Id).Review!).RootElement.GetProperty("id").GetGuid());
            await using var factory = new Factory(connection.ConnectionString, clock);
            await using var scope = factory.Services.CreateAsyncScope(); var service = scope.ServiceProvider.GetRequiredService<WorkReportService>();
            foreach (var p in variants) Assert.Equal(expected[p.Id], await service.Submit(seed.Owner, p, default));
            Assert.Equal(1, await service.Cleanup(default)); Assert.Equal(0, await service.Cleanup(default));
            var expired = variants[3]; Assert.Equal(expected[expired.Id], await service.Submit(seed.Owner, expired, default));
            Assert.False(await db.Set<WorkReportDetails>().AnyAsync(x => x.ReportId == expired.Id));
            Assert.NotNull((await db.Set<WorkReport>().AsNoTracking().SingleAsync(x => x.Id == expired.Id)).Review);
            Assert.Null((await db.Set<WorkReport>().AsNoTracking().SingleAsync(x => x.Id == variants[4].Id)).Review);
            // Recovery finalization runs offline against real server time before reopening access.
            await BackupRecovery.FinalizeAsync(connection.ConnectionString, name);
            Assert.Empty(await db.Set<WorkReportDetails>().AsNoTracking().ToArrayAsync());
            Assert.Equal(5, await db.Set<WorkReport>().CountAsync());
            Assert.NotNull((await db.Set<WorkReport>().AsNoTracking().SingleAsync(x => x.Id == expired.Id)).Review);
            var refused = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261207112120_WorkTechnicalReviews"));
            Assert.Contains("downgrade_would_erase_retained_reviews", refused.MessageText);
            Assert.Equal("20261207155911_RetainedWorkReportReviews", (await db.Database.GetAppliedMigrationsAsync()).Last());
            Assert.NotNull(await db.Set<WorkReport>().AsNoTracking().Where(x => x.Id == expired.Id).Select(x => x.Review).SingleAsync());
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync();
        }
    }
}
