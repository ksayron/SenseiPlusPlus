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
    public async Task Code_check_is_owner_bound_idempotent_grouped_and_withdrawable_in_combined_knowledge()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var browser = Client(f); using var cli = Client(f, false); var owner = await Register(browser);
        var created = await ContentTestFixtures.Topic(f, new { key = $"code-{Guid.NewGuid():N}", name = "Code reasoning", description = "Code check fixture", locale = "en", difficulty = "Beginner" });
        var concept = created.GetProperty("id").GetGuid();
        var p = new CodeQuizImport(Guid.NewGuid(), 1, new string('a', 64), "A staged feature", "fixture/model:free",
            Enumerable.Range(1, 4).Select(i => new CodeQuizQuestion(i.ToString(), concept, "Explain the change", "using System;\nnamespace Demo;", "Explain the invariant", "The invariant is preserved", i <= 2 ? 1 : 0, "Review this invariant")).ToArray(), false, false, DateTimeOffset.UtcNow);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsJsonAsync("/api/v1/agent/code-checks", p)).StatusCode);
        var limited = await Authorize(browser, cli, "openid profile offline_access concepts:read");
        cli.DefaultRequestHeaders.Authorization = new("Bearer", limited.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", p)).StatusCode);
        var tokens = await Authorize(browser, cli); cli.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        Assert.Contains((await cli.GetFromJsonAsync<AgentConcept[]>("/api/v1/agent/code-check-concepts"))!, x => x.Id == concept);
        var imports = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => cli.PostAsJsonAsync("/api/v1/agent/code-checks", p)));
        Assert.Single(imports, x => x.StatusCode == HttpStatusCode.Created); Assert.All(imports, x => Assert.True(x.IsSuccessStatusCode));
        Assert.Equal(HttpStatusCode.Conflict, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", p with { Title = "Different payload" })).StatusCode);
        var overview = await browser.GetFromJsonAsync<JsonElement>("/api/v1/learning/code-checks");
        Assert.Single(overview.GetProperty("checks").EnumerateArray());
        Assert.Equal(.5, overview.GetProperty("concepts")[0].GetProperty("estimate").GetDouble());
        Assert.Equal(1, overview.GetProperty("concepts")[0].GetProperty("codeChecks").GetInt32());
        Assert.Equal(0, overview.GetProperty("concepts")[0].GetProperty("learningFamilies").GetInt32());
        Assert.Equal(HttpStatusCode.Created, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", p with { Id = Guid.NewGuid() })).StatusCode);
        var repeated = await browser.GetFromJsonAsync<JsonElement>("/api/v1/learning/code-checks");
        Assert.Equal(.5, repeated.GetProperty("concepts")[0].GetProperty("estimate").GetDouble());
        Assert.Equal(1, repeated.GetProperty("concepts")[0].GetProperty("codeChecks").GetInt32());
        var replacement = p with { Id = Guid.NewGuid(), ReplacesId = p.Id, Questions = p.Questions.Select(q => q with { Score = 1 }).ToArray() };
        Assert.Equal(HttpStatusCode.Created, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", replacement)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", replacement)).StatusCode);
        var replaced = await browser.GetFromJsonAsync<JsonElement>("/api/v1/learning/code-checks");
        Assert.Equal(1, replaced.GetProperty("concepts")[0].GetProperty("estimate").GetDouble());
        Assert.Equal(1, replaced.GetProperty("concepts")[0].GetProperty("codeChecks").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", replacement with { Id = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", p with { Id = Guid.NewGuid(), Questions = p.Questions.Select(q => q with { ConceptId = Guid.NewGuid() }).ToArray() })).StatusCode);
        using var other = Client(f); await Register(other);
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>("/api/v1/learning/code-checks")).GetProperty("checks").EnumerateArray());
        var profile = await browser.GetFromJsonAsync<JsonElement>("/api/v1/profile");
        var version = profile.GetProperty("account").GetProperty("version").GetInt32();
        var update = new { displayName = "Updated developer", avatar = "mentor", specialization = "backend", version };
        Assert.Equal(HttpStatusCode.OK, (await browser.PutAsJsonAsync("/api/v1/profile", update)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await browser.PutAsJsonAsync("/api/v1/profile", update)).StatusCode);
        var saved = await browser.GetFromJsonAsync<JsonElement>("/api/v1/profile");
        Assert.Equal("Updated developer", saved.GetProperty("account").GetProperty("displayName").GetString());
        Assert.Equal("mentor", saved.GetProperty("account").GetProperty("avatar").GetString());
        Assert.Equal("backend", saved.GetProperty("focus").GetProperty("specialization").GetString());
        Assert.Contains("C#", saved.GetProperty("focus").GetProperty("stack").GetString());
        Assert.DoesNotContain("PostgreSQL", saved.GetProperty("focus").GetProperty("stack").GetString());
        Assert.All(saved.GetProperty("technologies").EnumerateArray(), tech => Assert.Equal(replacement.Id, tech.GetProperty("checkIds")[0].GetGuid()));
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>("/api/v1/profile")).GetProperty("technologies").EnumerateArray());
        Assert.Equal(HttpStatusCode.Gone, (await browser.PutAsJsonAsync("/api/v1/learning/developer-focus", new { specialization = "Backend", stack = "PostgreSQL" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PutAsJsonAsync("/api/v1/profile", new { displayName = "Bad", avatar = "upload", specialization = "backend", version = version + 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PutAsJsonAsync("/api/v1/profile", new { displayName = "Bad", avatar = "robot", specialization = "Free text", version = version + 1 })).StatusCode);
        Guid observation;
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            observation = (await db.Set<CodeQuizConceptContribution>().SingleAsync(x => x.OwnerId == owner && x.IsCurrent)).ObservationId;
            Assert.Equal(1, await db.Set<CodeQuizConceptContribution>().CountAsync(x => x.OwnerId == owner && !x.IsCurrent));
            Assert.Equal(0, await db.Set<KnowledgeContribution>().CountAsync(x => x.OwnerId == owner));
        }
        var inspected = await browser.GetAsync($"/api/v1/evidence/observations/{observation}");
        using var withdraw = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/evidence/observations/{observation}/status") { Content = JsonContent.Create(new { status = "Withdrawn" }) };
        withdraw.Headers.IfMatch.ParseAdd(inspected.Headers.ETag!.ToString());
        Assert.Equal(HttpStatusCode.OK, (await browser.SendAsync(withdraw)).StatusCode);
        var final = await browser.GetFromJsonAsync<JsonElement>("/api/v1/learning/code-checks");
        Assert.Equal(JsonValueKind.Null, final.GetProperty("concepts")[0].GetProperty("estimate").ValueKind);
        Assert.Equal(0, final.GetProperty("concepts")[0].GetProperty("codeChecks").GetInt32());
        Assert.Equal(3, final.GetProperty("checks").GetArrayLength());
        Assert.Empty((await browser.GetFromJsonAsync<JsonElement>("/api/v1/profile")).GetProperty("technologies").EnumerateArray());
    }

    [Fact]
    public async Task Unscored_work_records_supply_stack_and_old_source_checks_remain_owner_bound()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var browser = Client(f); using var cli = Client(f, false); var owner = await Register(browser);
        var created = await ContentTestFixtures.Topic(f, new { key = $"stack-{Guid.NewGuid():N}", name = "Stack fixture", description = "Work provenance", locale = "en", difficulty = "Beginner" });
        var concept = created.GetProperty("id").GetGuid();
        var p = new CodeQuizImport(Guid.NewGuid(), 1, new string('b', 64), "Unscorable work check", "fixture/model:free",
            Enumerable.Range(1, 3).Select(i => new CodeQuizQuestion(i.ToString(), concept, "Explain the change", "import { useState } from 'react';", "Explain the invariant", "Not enough context", null, "Insufficient context")).ToArray(), false, false, DateTimeOffset.UtcNow);
        var tokens = await Authorize(browser, cli); cli.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.Created, (await cli.PostAsJsonAsync("/api/v1/agent/code-checks", p)).StatusCode);
        var profile = await browser.GetFromJsonAsync<JsonElement>("/api/v1/profile");
        Assert.Equal("React", profile.GetProperty("focus").GetProperty("stack").GetString());
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            for (var i = 0; i < 31; i++)
            {
                var record = p with { Id = Guid.NewGuid(), StageFingerprint = i.ToString("x64") };
                db.Add(new CodeQuizAssessment { Id = record.Id, OwnerId = owner, StageFingerprint = record.StageFingerprint,
                    Title = "Newer check", Model = record.Model, PayloadJson = JsonSerializer.Serialize(record, CodeQuizContract.Json),
                    Digest = CodeQuizContract.Digest(record), ReceivedAt = DateTimeOffset.UtcNow.AddSeconds(i + 1) });
            }
            await db.SaveChangesAsync();
        }
        var recent = await browser.GetFromJsonAsync<JsonElement>("/api/v1/learning/code-checks");
        Assert.DoesNotContain(recent.GetProperty("checks").EnumerateArray(), x => x.GetProperty("id").GetGuid() == p.Id);
        var selected = await browser.GetFromJsonAsync<JsonElement>($"/api/v1/learning/code-checks?check={p.Id}");
        Assert.Contains(selected.GetProperty("checks").EnumerateArray(), x => x.GetProperty("id").GetGuid() == p.Id);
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
        var query = new Dictionary<string, string?> { ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = "https://unregistered.example/callback", ["response_type"] = "code", ["scope"] = "openid professional-events:read", ["code_challenge"] = new string('x', 43), ["code_challenge_method"] = "S256" };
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
