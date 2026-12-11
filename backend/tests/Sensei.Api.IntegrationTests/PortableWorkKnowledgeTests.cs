using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Sensei.Host.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.AccountLinks;
using Sensei.Host.Administration;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class AccountLinkIntegrationTests
{
    private static async Task<JsonElement> Pending(Harness h, Guid id) => (await Get(h.PersonalClient, "/api/v1/work-knowledge/reports"))
        .GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id).Clone();
    private static Task<HttpResponseMessage> Confirm(Harness h, WorkKnowledgeReport report, JsonElement preview) =>
        h.PersonalClient.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{report.Id}/apply", new
        {
            digest = WorkKnowledgeContract.Digest(report), applicationDigest = preview.GetProperty("application").GetProperty("digest").GetString()
        });
    private static WorkKnowledgeReport Portable(WorkKnowledgeSnapshot s, double? value, bool assessed = true) =>
        new(Guid.NewGuid(), 2, s.ReviewId, s.Id, Guid.NewGuid(), 1, "Fixture model", "work-knowledge-agent-v2", DateTimeOffset.UtcNow,
            s.Concepts.Select(x => new WorkConceptUpdate(x.ConceptId, x.Version, x.Value, value, assessed ? "Changed" : "Unassessed",
                "Only cancellation behavior in the supplied case was considered.", "None", false,
                assessed ? [new("TechnologyObserved", "Observed", "Unspecified", false), new("UnderstandingAssessed", "Correct", "None", false)]
                    : [new("TechnologyObserved", "Observed", "Unspecified", false)])).ToArray());

    [Theory]
    [InlineData("expiry")]
    [InlineData("policy")]
    [InlineData("unlink")]
    [InlineData("offboard")]
    [InlineData("delete")]
    [InlineData("restriction")]
    [InlineData("stamp")]
    public async Task Exact_server_prepared_report_can_be_confirmed_with_Personal_after_Work_permission_ends(string ending)
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); var link = await h.Link(); await h.Enable();
        var auth = await h.Authorize(); var report = Portable(auth.Snapshot, .6); await Ok(await h.Stage(auth.Token, report));
        // Refreshing the short-lived capability's snapshot must not mutate the preparation receipt.
        await h.Snapshot(auth.Token, refresh: true);
        if (ending == "policy")
        {
            var path = $"/api/v1/organizations/{h.Company}/knowledge-transfer-policy"; var policy = await Get(h.ManagerClient, path);
            using var change = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(new { enabled = false }) };
            change.Headers.TryAddWithoutValidation("If-Match", '"' + policy.GetProperty("versionToken").GetString() + '"');
            await Ok(await h.ManagerClient.SendAsync(change));
        }
        else if (ending == "unlink")
        {
            using var remove = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/auth/account-link/{link.GetProperty("id").GetGuid()}");
            remove.Headers.TryAddWithoutValidation("If-Match", '"' + link.GetProperty("versionToken").GetString() + '"');
            await Ok(await h.PersonalClient.SendAsync(remove));
        }
        else if (ending == "offboard") await Ok(await h.ManagerClient.PostAsync($"/api/v1/organizations/{h.Company}/employees/{h.Work}/offboard", null));
        else
        {
            await using var scope = h.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            if (ending == "expiry") (await db.Set<KnowledgeReviewAuthorization>().SingleAsync(x => x.Id == auth.Authorization)).ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            if (ending == "restriction") db.Add(new AccountAccess { OwnerId = h.Work, Suspended = true });
            if (ending == "stamp") await scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>().UpdateSecurityStampAsync((await db.Set<LoginAccount>().SingleAsync(x => x.Id == h.Work)));
            if (ending == "delete")
            {
                db.Remove(await db.Set<LoginAccount>().SingleAsync(x => x.Id == h.Work)); await db.SaveChangesAsync();
                db.Remove(await db.Set<UserAccount>().SingleAsync(x => x.Id == h.Work));
            }
            await db.SaveChangesAsync();
        }
        var preview = await Pending(h, report.Id);
        Assert.DoesNotContain("policyVersion", preview.GetRawText());
        await Ok(await Confirm(h, report, preview)); await Ok(await Confirm(h, report, preview)); Assert.Equal(.6, await h.Value());
        var another = report with { Id = Guid.NewGuid(), FamilyId = Guid.NewGuid() };
        Assert.False((await h.Stage(auth.Token, another)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await h.OtherClient.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{report.Id}/apply", new { digest = WorkKnowledgeContract.Digest(report) })).StatusCode);
    }

    [Fact]
    public async Task Delayed_report_requires_new_effect_preview_and_can_save_history_without_overwriting_or_rollback()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var first = await h.Authorize(); var second = await h.Authorize();
        var older = Portable(first.Snapshot, .6); var newer = Portable(second.Snapshot, .8);
        await Ok(await h.Stage(first.Token, older)); await Ok(await h.Stage(second.Token, newer));
        var oldPreview = await Pending(h, older.Id);
        await Ok(await Confirm(h, newer, await Pending(h, newer.Id)));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Confirm(h, older, oldPreview)).StatusCode);
        var refreshed = await Pending(h, older.Id); Assert.False(refreshed.GetProperty("application").GetProperty("estimatesWillApply").GetBoolean());
        var receipt = await Json(await Confirm(h, older, refreshed)); Assert.Equal("HistoryOnly", receipt.GetProperty("state").GetString());
        await Ok(await Confirm(h, older, refreshed)); Assert.Equal(.8, await h.Value());
        var deletion = await Get(h.PersonalClient, $"/api/v1/work-knowledge/reports/{older.Id}/deletion"); Assert.Equal(1, deletion.GetProperty("count").GetInt32());
        await Ok(await h.PersonalClient.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{older.Id}/withdraw", new { digest = deletion.GetProperty("digest").GetString() }));
        Assert.Equal(.8, await h.Value());
    }

    [Fact]
    public async Task Migration_recovers_only_recorded_legacy_preparation_and_refuses_to_erase_it()
    {
        var name = "sensei_portable_" + Guid.NewGuid().ToString("N");
        var connection = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = name, Pooling = false };
        await using var admin = new NpgsqlConnection(fixture.ConnectionString); await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin)) await create.ExecuteNonQueryAsync();
        try
        {
            await using (var initial = BackupRecovery.Context(connection.ConnectionString)) await initial.Database.MigrateAsync();
            await using var h = new Harness(connection.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
            var auth = await h.Authorize(); var report = Report(auth.Snapshot, .6); await Ok(await h.Stage(auth.Token, report));
            await using (var db = BackupRecovery.Context(connection.ConnectionString))
            {
                await db.Database.ExecuteSqlRawAsync("UPDATE evidence.private_knowledge_reports SET \"PreparationJson\" = ''");
                await db.GetService<IMigrator>().MigrateAsync("20261207155911_RetainedWorkReportReviews");
                await db.Database.MigrateAsync();
                var row = await db.Set<PrivateKnowledgeReport>().AsNoTracking().SingleAsync(x => x.Id == report.Id);
                var receipt = JsonSerializer.Deserialize<KnowledgePreparation>(row.PreparationJson, WorkKnowledgeContract.Json)!;
                Assert.True(receipt.Legacy); Assert.Null(receipt.PolicyVersion); Assert.Equal(row.CreatedAt, receipt.PreparedAt);
                Assert.Equal(auth.Authorization, receipt.AuthorizationId); Assert.Equal(auth.Snapshot.Id, receipt.Snapshot.Id);
                Assert.Equal(WorkKnowledgeContract.Digest(report), row.Digest);
                var refused = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261207155911_RetainedWorkReportReviews"));
                Assert.Contains("downgrade_would_erase_portable_preparation_or_confirmation", refused.MessageText);
                // Each completed Down migration commits independently. Restore later schema
                // additions before exercising current API handlers against this disposable database.
                await db.Database.MigrateAsync();
            }
            await Ok(await h.PersonalClient.DeleteAsync($"/api/v1/work-knowledge/authorizations/{auth.Authorization}"));
            await Ok(await Confirm(h, report, await Pending(h, report.Id))); Assert.Equal(.6, await h.Value());
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Observation_only_report_projects_public_technology_without_a_numeric_estimate()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init();
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var concept = Concept.Create("csharp.issue71." + Guid.NewGuid().ToString("N"), "Cancellation", "Public concept.", "en", ConceptDifficulty.Beginner, DateTimeOffset.UtcNow);
            db.Add(concept); await db.SaveChangesAsync(); h.Concept = concept.Id;
        }
        await h.Link(); await h.Enable(); var auth = await h.Authorize(); var report = Portable(auth.Snapshot, null, assessed: false);
        await Ok(await h.Stage(auth.Token, report)); await Ok(await Confirm(h, report, await Pending(h, report.Id)));
        var values = await Get(h.PersonalClient, "/api/v1/work-knowledge/values"); var value = Assert.Single(values.GetProperty("items").EnumerateArray());
        Assert.True(value.GetProperty("observed").GetBoolean()); Assert.Equal(JsonValueKind.Null, value.GetProperty("value").ValueKind);
        Assert.Equal("C#", Assert.Single(values.GetProperty("technologies").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(report.Id, Assert.Single(value.GetProperty("observationReportIds").EnumerateArray()).GetGuid());
    }
}
