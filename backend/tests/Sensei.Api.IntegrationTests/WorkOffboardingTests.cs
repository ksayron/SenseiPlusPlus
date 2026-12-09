using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.AccountLinks;
using Sensei.Host.Authentication;
using Sensei.Host.Reports;
using Sensei.Modules.Identity.Application;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class AccountLinkIntegrationTests
{
    private static async Task<(HttpClient Client, string Refresh)> WorkConnection(Harness h)
    {
        await Csrf(h.WorkClient);
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)); const string redirect = "http://localhost:51111/";
        var path = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?> {
            ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = string.Join(' ', AgentOAuth.WorkScopes),
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["code_challenge_method"] = "S256", ["state"] = "offboard-fixture", ["nonce"] = "offboard-fixture" });
        var start = await h.WorkClient.GetAsync(path); Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var ticket = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["request"].ToString();
        var consent = await Json(await h.WorkClient.PostAsJsonAsync($"/api/v1/auth/work-cli-consent/{ticket}", new { approve = true }));
        var grant = await h.WorkClient.GetAsync(consent.GetProperty("redirect").GetString());
        var code = QueryHelpers.ParseQuery(grant.Headers.Location!.Query)["code"].ToString();
        var client = h.Client();
        var token = await Json(await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> {
            ["grant_type"] = "authorization_code", ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = redirect, ["code"] = code, ["code_verifier"] = verifier })));
        client.DefaultRequestHeaders.Authorization = new("Bearer", token.GetProperty("access_token").GetString());
        return (client, token.GetProperty("refresh_token").GetString()!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Work_lifecycle_revokes_old_credentials_and_delegation_but_retains_cards_and_confirmed_personal_history(bool deleteIdentity)
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var authorization = await h.Authorize(); var personalReport = Report(authorization.Snapshot, .6);
        await Ok(await h.Stage(authorization.Token, personalReport)); await Ok(await h.Apply(personalReport));
        // A separate approved capability is still usable immediately before the lifecycle change.
        var pending = await h.Authorize();
        using var delegated = h.Client(); delegated.DefaultRequestHeaders.Authorization = new("Bearer", pending.Token);
        await Ok(await delegated.GetAsync("/api/v1/agent/work-knowledge/snapshot"));
        Guid project, repository; string email;
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            email = (await db.Set<UserAccount>().SingleAsync(x => x.Id == h.Work)).Email;
            var p = ProductProject.Create(h.Company, "Lifecycle project", "", DateTimeOffset.UtcNow); db.Add(p); project = p.Id;
            var r = RegisteredRepository.Register(h.Company, "Lifecycle fixture", "https://gitlab.com/example/lifecycle.git", DateTimeOffset.UtcNow); db.Add(r); repository = r.Id;
            db.Add(ProjectRepository.Link(h.Company, project, repository));
            db.Add(ProjectMembership.Assign(h.Company, project, h.Work, ProjectRole.Developer));
            db.Add(ProjectMembership.Assign(h.Company, project, h.Manager, ProjectRole.Lead));
            db.Add(RepositoryAssignment.Assign(h.Company, project, repository, h.Work));
            db.Add(RepositoryAssignment.Assign(h.Company, project, repository, h.Manager)); await db.SaveChangesAsync();
        }
        var native = await WorkConnection(h); using var agent = native.Client;
        await Ok(await agent.GetAsync("/api/v1/agent/work/profile"));
        var id = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        var report = new WorkReportSubmission(id, 2, h.Company, project, repository, id, 2, new string('a', 64),
            new("Lifecycle change", "Recorded the processing boundary."), "fixture-model", false, false, now,
            [new("q", [h.Concept], "Where is the boundary?", "The caller owns the transaction.", .5, "Name the caller explicitly.", "Identify the owner.")],
            "Reviewed", new(Guid.NewGuid(), 1, now.AddSeconds(-1), 0, ["No runtime tests"],
                [new("f", "src/worker.cs", 8, "Low", "Caller context", "The caller is outside the preview.", "Confirm caller ownership.", "Low", [], "Left", "The caller retains ownership.")]));
        var receipt = await Read<WorkReportReceipt>(await agent.PostAsJsonAsync("/api/v1/agent/work/reports", report));
        var path = $"/api/v1/organizations/{h.Company}/projects/{project}/reports/{id}";
        Assert.True((await Get(h.ManagerClient, path)).GetProperty("authorActive").GetBoolean());
        if (deleteIdentity)
        {
            // Existing internal identity service; the public self-deletion endpoint remains unavailable.
            await using var scope = h.Factory.Services.CreateAsyncScope();
            Assert.True(await scope.ServiceProvider.GetRequiredService<IUserService>().DeleteAsync(h.Work, 1, default));
        }
        else
        {
            var offboard = $"/api/v1/organizations/{h.Company}/employees/{h.Work}/offboard";
            await Ok(await h.ManagerClient.PostAsync(offboard, null)); await Ok(await h.ManagerClient.PostAsync(offboard, null));
            Assert.Equal(HttpStatusCode.Conflict, (await h.ManagerClient.PostAsync($"/api/v1/organizations/{h.Company}/employees/{h.Manager}/offboard", null)).StatusCode);
        }
        // Browser, native tokens and private delegation all used to work before this change.
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.WorkClient.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.WorkClient.GetAsync($"/api/v1/organizations/{h.Company}/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await agent.GetAsync("/api/v1/agent/work/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await agent.PostAsJsonAsync("/api/v1/agent/work/reports", report)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await agent.PostAsJsonAsync($"/api/v1/agent/work/organizations/{h.Company}/projects/{project}/repositories/{repository}/model-credential", new { })).StatusCode);
        using var fresh = h.Client(); await Csrf(fresh);
        var login = await fresh.PostAsJsonAsync("/api/v1/auth/login", new { email, Password });
        Assert.Equal(deleteIdentity ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, login.StatusCode);
        using var tokenClient = h.Client();
        var refresh = await tokenClient.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> {
            ["grant_type"] = "refresh_token", ["client_id"] = AgentOAuth.ClientId, ["refresh_token"] = native.Refresh }));
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
        Assert.Equal("invalid_grant", (await refresh.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await delegated.GetAsync("/api/v1/agent/work-knowledge/snapshot")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Stage(pending.Token, Report(pending.Snapshot, .8))).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Get(h.PersonalClient, "/api/v1/auth/account-link")).GetProperty("id").ValueKind);
        Assert.Equal(.6, await h.Value()); await Ok(await h.PersonalClient.GetAsync("/api/v1/profile"));
        Assert.Contains((await Get(h.PersonalClient, "/api/v1/work-knowledge/reports")).GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == personalReport.Id && x.GetProperty("state").GetString() == "Applied");
        var retained = await Get(h.ManagerClient, path);
        Assert.False(retained.GetProperty("authorActive").GetBoolean()); Assert.Equal("Work developer", retained.GetProperty("authorName").GetString());
        Assert.Equal("The caller retains ownership.", retained.GetProperty("review").GetProperty("findings")[0].GetProperty("explanation").GetString());
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            Assert.False(await db.Set<PersonalWorkLink>().AnyAsync(x => x.WorkId == h.Work && x.Active));
            Assert.False(await db.Set<KnowledgeReviewAuthorization>().AnyAsync(x => x.WorkId == h.Work && x.State == "Approved"));
            Assert.False(await db.Set<CliGrant>().AnyAsync(x => x.OwnerId == h.Work && !x.Revoked));
            Assert.False(await db.Set<ProjectMembership>().AnyAsync(x => x.OwnerId == h.Work));
            Assert.Equal(receipt.Digest, (await db.Set<WorkReport>().SingleAsync(x => x.Id == id)).Digest);
            Assert.Single(await db.Set<WorkOffboarding>().Where(x => x.OwnerId == h.Work).ToArrayAsync());
        }
        var people = (await Get(h.ManagerClient, $"/api/v1/organizations/{h.Company}/employees")).GetProperty("items");
        if (deleteIdentity) Assert.DoesNotContain(people.EnumerateArray(), x => x.GetProperty("id").GetGuid() == h.Work);
        else
        {
            Assert.DoesNotContain(people.EnumerateArray(), x => x.GetProperty("id").GetGuid() == h.Work);
            var departed = await Get(h.ManagerClient, $"/api/v1/organizations/{h.Company}/offboarded-employees");
            Assert.Contains(departed.GetProperty("ownerIds").EnumerateArray(), x => x.GetGuid() == h.Work);
            Assert.Contains(departed.GetProperty("employees").EnumerateArray(), x => x.GetProperty("id").GetGuid() == h.Work && x.GetProperty("displayName").GetString() == "Work developer");
        }
    }
}
