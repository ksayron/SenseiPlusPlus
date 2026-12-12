using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.Authentication;
using Sensei.Host.Integrations;
using Sensei.Modules.Evidence.Domain;
using Microsoft.AspNetCore.Identity;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Host.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;
using Microsoft.Extensions.Hosting;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class AgentImportIntegrationTests(PostgreSqlFixture fixture)
{
    private static HttpClient Client(SenseiWebApplicationFactory f, bool cookies = true) => f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = cookies });
    private static async Task<Guid> Register(HttpClient browser)
    {
        async Task Csrf() { var token = await browser.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); browser.DefaultRequestHeaders.Remove("X-CSRF-Token"); browser.DefaultRequestHeaders.Add("X-CSRF-Token", token.GetProperty("token").GetString()); }
        await Csrf(); var response = await browser.PostAsJsonAsync("/api/v1/auth/register", new { email = $"agent-{Guid.NewGuid():N}@example.test", password = "Correct-Horse-Password1!", displayName = "Agent tester" }); Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await Csrf(); return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
    private static async Task<JsonElement> Authorize(HttpClient browser, HttpClient cli, string? scope = null, bool wrongVerifier = false)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var uri = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?> { ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = "http://localhost:51111/", ["response_type"] = "code", ["scope"] = scope ?? string.Join(' ', AgentOAuth.AllowedScopes), ["code_challenge"] = challenge, ["code_challenge_method"] = "S256", ["state"] = "fixture-state", ["nonce"] = "fixture-nonce" });
        var initial = await browser.GetAsync(uri); Assert.Equal(HttpStatusCode.Redirect, initial.StatusCode);
        var ticket = QueryHelpers.ParseQuery(initial.Headers.Location!.Query)["request"].ToString();
        var csrf = browser.DefaultRequestHeaders.GetValues("X-CSRF-Token").Single(); browser.DefaultRequestHeaders.Remove("X-CSRF-Token");
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync($"/api/v1/auth/cli-consent/{ticket}", new { approve = true })).StatusCode);
        browser.DefaultRequestHeaders.Add("X-CSRF-Token", csrf);
        var consent = await browser.PostAsJsonAsync($"/api/v1/auth/cli-consent/{ticket}", new { approve = true }); Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        var grant = await browser.GetAsync((await consent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirect").GetString()); Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);
        var parameters = QueryHelpers.ParseQuery(grant.Headers.Location!.Query); Assert.Equal("fixture-state", parameters["state"]);
        var token = await cli.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = "http://localhost:51111/", ["code"] = parameters["code"].ToString(), ["code_verifier"] = wrongVerifier ? WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)) : verifier }));
        Assert.Equal(wrongVerifier ? HttpStatusCode.BadRequest : HttpStatusCode.OK, token.StatusCode);
        return await token.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Own_project_checks_apply_exact_experience_updates_without_changing_practice()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var browser = Client(f); using var cli = Client(f, false); var owner = await Register(browser);
        var created = await ContentTestFixtures.Topic(f, new { key = $"code-{Guid.NewGuid():N}", name = "Code reasoning", description = "Code check fixture", locale = "en", difficulty = "Beginner" });
        var concept = created.GetProperty("id").GetGuid();
        var p = new CodeQuizImport(Guid.NewGuid(),1,new string('a',64),"A staged feature","fixture/model:free",
            Enumerable.Range(1,4).Select(i=>new CodeQuizQuestion(i.ToString(),concept,"Explain the change","using System;\nnamespace Demo;","Explain the invariant","The invariant is preserved",.5,"Review this invariant")).ToArray(),false,false,DateTimeOffset.UtcNow);
        Assert.Equal(HttpStatusCode.Unauthorized,(await browser.PostAsJsonAsync("/api/v1/agent/code-checks",p)).StatusCode);
        var limited=await Authorize(browser,cli,"openid profile offline_access concepts:read");
        cli.DefaultRequestHeaders.Authorization=new("Bearer",limited.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.Forbidden,(await cli.GetAsync("/api/v1/agent/experience-baseline")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await cli.PostAsJsonAsync("/api/v1/agent/code-checks",p)).StatusCode);
        var tokens=await Authorize(browser,cli);cli.DefaultRequestHeaders.Authorization=new("Bearer",tokens.GetProperty("access_token").GetString());
        var baseline=(await cli.GetFromJsonAsync<ExperienceBaseline>("/api/v1/agent/experience-baseline"))!;
        var value=baseline.Concepts.Single(x=>x.ConceptId==concept);Assert.Null(value.Value);Assert.Equal(0,value.Version);
        p=p with {AssessmentEpoch=baseline.Epoch,ExperienceUpdates=[new(concept,value.Version,value.Value,.61,"Changed","The project evidence supports this value.","None",false)],
            Presentation=new("Invariant check", "Added an explicit invariant check before updating state.")};
        var imports=await Task.WhenAll(Enumerable.Range(0,3).Select(_=>cli.PostAsJsonAsync("/api/v1/agent/code-checks",p)));
        Assert.Single(imports,x=>x.StatusCode==HttpStatusCode.Created);Assert.All(imports,x=>Assert.True(x.IsSuccessStatusCode));
        async Task<JsonElement> Topic() => (await browser.GetFromJsonAsync<JsonElement>("/api/v1/profile")).GetProperty("topics").EnumerateArray().Single(x=>x.GetProperty("id").GetGuid()==concept);
        var topic=await Topic();Assert.Equal(JsonValueKind.Null,topic.GetProperty("practiceEstimate").ValueKind);Assert.Equal(.61,topic.GetProperty("experienceEstimate").GetDouble());
        Assert.Equal(HttpStatusCode.Conflict,(await cli.PostAsJsonAsync("/api/v1/agent/code-checks",p with{Id=Guid.NewGuid()})).StatusCode);
        var stale=p with{Id=Guid.NewGuid(),StageFingerprint=new string('c',64)};
        Assert.Equal(HttpStatusCode.PreconditionFailed,(await cli.PostAsJsonAsync("/api/v1/agent/code-checks",stale)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await cli.PostAsJsonAsync("/api/v1/agent/code-checks",stale with{AssessmentEpoch=Guid.NewGuid()})).StatusCode);
        var next=(await cli.GetFromJsonAsync<ExperienceBaseline>("/api/v1/agent/experience-baseline"))!.Concepts.Single(x=>x.ConceptId==concept);
        var replacement=p with{Id=Guid.NewGuid(),ReplacesId=p.Id,ExperienceUpdates=[new(concept,next.Version,next.Value,.24,"Changed","The revised assessment supports a decrease.","None",false)]};
        Assert.Equal(HttpStatusCode.Created,(await cli.PostAsJsonAsync("/api/v1/agent/code-checks",replacement)).StatusCode);
        Assert.Equal(.24,(await Topic()).GetProperty("experienceEstimate").GetDouble());
        var preview=await browser.GetFromJsonAsync<JsonElement>($"/api/v1/work-knowledge/reports/{replacement.Id}/deletion");
        Assert.Equal(HttpStatusCode.NoContent,(await browser.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{replacement.Id}/withdraw",new{digest=preview.GetProperty("digest").GetString()})).StatusCode);
        topic=await Topic();Assert.Equal(.61,topic.GetProperty("experienceEstimate").GetDouble());Assert.Equal(JsonValueKind.Null,topic.GetProperty("practiceEstimate").ValueKind);
        using var other=Client(f);await Register(other);Assert.DoesNotContain((await other.GetFromJsonAsync<JsonElement>("/api/v1/profile")).GetProperty("topics").EnumerateArray(),x=>x.GetProperty("experienceEstimate").ValueKind!=JsonValueKind.Null);
        await using var scope=f.Services.CreateAsyncScope();var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.Empty(await db.Set<PracticeEvidence>().Where(x=>x.OwnerId==owner).ToArrayAsync());
        Assert.Empty(await db.Set<CodeQuizConceptContribution>().Where(x=>x.OwnerId==owner).ToArrayAsync());
        var history = await browser.GetFromJsonAsync<JsonElement>("/api/v1/work-knowledge/reports");
        Assert.Contains(history.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == p.Id &&
            x.GetProperty("report").GetProperty("presentation").GetProperty("summary").GetString() == p.Presentation.Summary);
        db.ChangeTracker.Clear();
        var erased = await db.Set<CodeQuizAssessment>().SingleAsync(x => x.Id == replacement.Id);
        Assert.Null(JsonSerializer.Deserialize<CodeQuizImport>(erased.PayloadJson, CodeQuizContract.Json)!.Presentation);
        Assert.Equal(CodeQuizContract.Digest(replacement), erased.Digest);
    }

    [Fact]
    public async Task Unscored_work_records_supply_stack_and_old_source_checks_remain_owner_bound()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var browser = Client(f); using var cli = Client(f, false); var owner = await Register(browser);
        var created = await ContentTestFixtures.Topic(f, new { key = $"stack-{Guid.NewGuid():N}", name = "Stack fixture", description = "Work provenance", locale = "en", difficulty = "Beginner" });
        var concept = created.GetProperty("id").GetGuid();
        var secondary = (await ContentTestFixtures.Topic(f, new { key = $"secondary-{Guid.NewGuid():N}", name = "Secondary topic", description = "Repeated across questions", locale = "en", difficulty = "Beginner" })).GetProperty("id").GetGuid();
        var p = new CodeQuizImport(Guid.NewGuid(), 1, new string('b', 64), "Unscorable work check", "fixture/model:free",
            Enumerable.Range(1, 3).Select(i => new CodeQuizQuestion(i.ToString(), concept, "Explain the change", "import { useState } from 'react';", "Explain the invariant", "Not enough context", null, "Insufficient context")).ToArray(), false, false, DateTimeOffset.UtcNow);
        var tokens = await Authorize(browser, cli); cli.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        var baseline = (await cli.GetFromJsonAsync<ExperienceBaseline>("/api/v1/agent/experience-baseline"))!;
        var previous = baseline.Concepts.Single(x=>x.ConceptId==concept);
        p=p with {AssessmentEpoch=baseline.Epoch,ExperienceUpdates=[new(concept,previous.Version,previous.Value,previous.Value,"Unassessed","The available context is insufficient.","None",false)]};
        Assert.Equal(HttpStatusCode.Created, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", p)).StatusCode);
        var profile = await browser.GetFromJsonAsync<JsonElement>("/api/v1/profile");
        Assert.Equal("React", profile.GetProperty("focus").GetProperty("stack").GetString());
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            for (var i = 0; i < 31; i++)
            {
                var record = p with { Id = Guid.NewGuid(), StageFingerprint = i.ToString("x64"),
                    Questions = p.Questions.Select(q => q with { AdditionalConceptIds = [secondary] }).ToArray() };
                db.Add(new CodeQuizAssessment { Id = record.Id, OwnerId = owner, StageFingerprint = record.StageFingerprint,
                    Title = "Newer check", Model = record.Model, PayloadJson = JsonSerializer.Serialize(record, CodeQuizContract.Json),
                    Digest = CodeQuizContract.Digest(record), ReceivedAt = DateTimeOffset.UtcNow.AddSeconds(i + 1) });
            }
            await db.SaveChangesAsync();
        }
        var recent = await browser.GetFromJsonAsync<JsonElement>("/api/v1/learning/code-checks");
        Assert.Equal(30, recent.GetProperty("checks").GetArrayLength());
        static int CheckCount(JsonElement page, Guid id) => page.GetProperty("concepts").EnumerateArray()
            .Single(x => x.GetProperty("conceptId").GetGuid() == id).GetProperty("codeChecks").GetInt32();
        Assert.Equal(30, CheckCount(recent, concept));
        Assert.Equal(30, CheckCount(recent, secondary));
        Assert.DoesNotContain(recent.GetProperty("checks").EnumerateArray(), x => x.GetProperty("id").GetGuid() == p.Id);
        var selected = await browser.GetFromJsonAsync<JsonElement>($"/api/v1/learning/code-checks?check={p.Id}");
        Assert.Equal(31, selected.GetProperty("checks").GetArrayLength());
        Assert.Equal(p.Id, selected.GetProperty("checks")[0].GetProperty("id").GetGuid());
        Assert.Equal(31, CheckCount(selected, concept));
        Assert.Equal(30, CheckCount(selected, secondary));
        using var other = Client(f); await Register(other);
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>($"/api/v1/learning/code-checks?check={p.Id}")).GetProperty("checks").EnumerateArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await cli.PutAsJsonAsync("/api/v1/profile", new { displayName = "Other", avatar = "mentor", specialization = "backend", version = 1 })).StatusCode);
    }

    [Fact]
    public async Task PKCE_consent_csrf_scope_rotation_and_revocation_are_enforced()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false); using var browser = Client(f); using var cli = Client(f, false); await Register(browser);
        await Authorize(browser, cli, wrongVerifier: true);
        var tokens = await Authorize(browser, cli, scope: $"openid profile offline_access {AgentOAuth.ConceptScope}"); cli.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", new { })).StatusCode);
        var refresh = tokens.GetProperty("refresh_token").GetString()!;
        var exchange = await cli.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string,string> { ["grant_type"] = "refresh_token", ["client_id"] = AgentOAuth.ClientId, ["refresh_token"] = refresh })); Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);
        var updated = await exchange.Content.ReadFromJsonAsync<JsonElement>(); Assert.NotEqual(refresh, updated.GetProperty("refresh_token").GetString());
        var revoked = await cli.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string,string> { ["client_id"] = AgentOAuth.ClientId, ["token"] = updated.GetProperty("refresh_token").GetString()! })); Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        cli.DefaultRequestHeaders.Authorization = new("Bearer", updated.GetProperty("access_token").GetString()); Assert.Equal(HttpStatusCode.Unauthorized, (await cli.GetAsync("/api/v1/agent/profile")).StatusCode);
        browser.DefaultRequestHeaders.Remove("X-CSRF-Token"); browser.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/v1/auth/logout", new { })).StatusCode);
    }
    [Fact]
    public async Task Redirects_plain_PKCE_password_recovery_and_absolute_grant_expiry_are_rejected()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false); using var browser = Client(f); using var cli = Client(f, false); var owner = await Register(browser);
        var query = new Dictionary<string, string?> { ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = "https://unregistered.example/callback", ["response_type"] = "code", ["scope"] = "openid concepts:read", ["code_challenge"] = new string('x', 43), ["code_challenge_method"] = "S256" };
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", query))).StatusCode);
        query["redirect_uri"] = "http://localhost:51111/"; query["code_challenge_method"] = "plain";
        var plain = await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", query));
        Assert.True(plain.StatusCode == HttpStatusCode.BadRequest || plain.Headers.Location?.Query.Contains("error=") == true);
        var tokens = await Authorize(browser, cli); cli.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        Assert.InRange(tokens.GetProperty("expires_in").GetInt32(), 290, 300);
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>(); var account = (await users.FindByIdAsync(owner.ToString()))!;
            var recovery = await users.GeneratePasswordResetTokenAsync(account); Assert.True((await users.ResetPasswordAsync(account, recovery, "Recovered-Horse-Password2!")).Succeeded);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await cli.GetAsync("/api/v1/agent/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cli.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["client_id"] = AgentOAuth.ClientId, ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()! }))).StatusCode);
        // The stamp check protects CLI grants independently of the browser cookie's validation interval.
        using var freshBrowser = Client(f); await Register(freshBrowser); var expiring = await Authorize(freshBrowser, cli);
        cli.DefaultRequestHeaders.Authorization = new("Bearer", expiring.GetProperty("access_token").GetString());
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var grant = await db.Set<CliGrant>().OrderByDescending(x => x.CreatedAt).FirstAsync(); grant.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1); await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await cli.GetAsync("/api/v1/agent/profile")).StatusCode);
    }
}
