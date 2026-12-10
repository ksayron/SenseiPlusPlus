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
using Sensei.Host.Authentication;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class MobileAuthenticationIntegrationTests(PostgreSqlFixture fixture)
{
    private static HttpClient Client(SenseiWebApplicationFactory f, bool cookies = true) => f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = cookies });
    private static async Task<Guid> Register(HttpClient browser)
    {
        async Task Csrf()
        {
            var token = await browser.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
            browser.DefaultRequestHeaders.Remove("X-CSRF-Token"); browser.DefaultRequestHeaders.Add("X-CSRF-Token", token.GetProperty("token").GetString());
        }
        await Csrf();
        var response = await browser.PostAsJsonAsync("/api/v1/auth/register", new { email = $"mobile-{Guid.NewGuid():N}@example.test", password = "Correct-Horse-Password1!", displayName = "Mobile learner" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode); await Csrf();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
    private static async Task<JsonElement> Authorize(HttpClient browser, HttpClient native, string? scopes = null, bool wrongVerifier = false)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = MobileAuthentication.ClientId, ["redirect_uri"] = MobileAuthentication.Callback,
            ["response_type"] = "code", ["scope"] = scopes ?? string.Join(' ', MobileAuthentication.AllowedScopes),
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["code_challenge_method"] = "S256", ["state"] = "mobile-state", ["nonce"] = "mobile-nonce"
        };
        var initial = await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", parameters));
        Assert.Equal(HttpStatusCode.Redirect, initial.StatusCode);
        var ticket = QueryHelpers.ParseQuery(initial.Headers.Location!.Query)["request"].ToString();
        var preview = await browser.GetFromJsonAsync<JsonElement>($"/api/v1/auth/cli-consent/{ticket}");
        Assert.Equal("Sensei++ Android", preview.GetProperty("clientName").GetString());
        var consent = await browser.PostAsJsonAsync($"/api/v1/auth/cli-consent/{ticket}", new { approve = true });
        Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        var grant = await browser.GetAsync((await consent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirect").GetString());
        Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);
        Assert.StartsWith(MobileAuthentication.Callback, grant.Headers.Location!.ToString());
        var callback = QueryHelpers.ParseQuery(grant.Headers.Location.Query); Assert.Equal("mobile-state", callback["state"]);
        var response = await native.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["client_id"] = MobileAuthentication.ClientId, ["redirect_uri"] = MobileAuthentication.Callback,
            ["code"] = callback["code"].ToString(), ["code_verifier"] = wrongVerifier ? WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)) : verifier
        }));
        Assert.Equal(wrongVerifier ? HttpStatusCode.BadRequest : HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    [Fact]
    public async Task Native_tokens_allow_only_explicit_learning_operations_and_preserve_cookie_csrf()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var browser = Client(f); using var native = Client(f, false); var owner = await Register(browser);
        var tokens = await Authorize(browser, native);
        native.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        var profile = await native.GetFromJsonAsync<JsonElement>("/api/v1/auth/me"); Assert.Equal(owner, profile.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await native.GetAsync("/api/v1/learning/topics")).StatusCode);
        using var retired = await native.PostAsJsonAsync("/api/v1/learning/session-previews", new { count = 3 });
        Assert.Equal(HttpStatusCode.Gone, retired.StatusCode);
        var problem = await retired.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("practice_schema_retired", problem.GetProperty("code").GetString());
        Assert.Equal("/practice", problem.GetProperty("practiceUrl").GetString());
        foreach (var path in new[] { "/api/v1/learning/concepts", "/api/v1/learning/offline-packs", "/api/v1/evidence/observations", "/api/v1/auth/connections" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await native.GetAsync("/api/v1/agent/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.PostAsJsonAsync("/api/v1/learning/concept-relations", new { })).StatusCode);
        browser.DefaultRequestHeaders.Remove("X-CSRF-Token");
        browser.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/v1/auth/logout", new { })).StatusCode);
        browser.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/v1/learning/session-previews", new { count = 3 })).StatusCode);
        native.DefaultRequestHeaders.Add("X-Expected-Owner", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await native.GetAsync("/api/v1/learning/topics")).StatusCode);
    }
    [Fact]
    public async Task Native_scope_rotation_revocation_and_PKCE_are_enforced()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var browser = Client(f); using var native = Client(f, false); await Register(browser);
        await Authorize(browser, native, wrongVerifier: true);
        var tokens = await Authorize(browser, native, "openid profile offline_access account:read learning:read");
        native.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.OK, (await native.GetAsync("/api/v1/learning/topics")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await native.PostAsJsonAsync("/api/v1/learning/session-previews", new { count = 3 })).StatusCode);
        var oldRefresh = tokens.GetProperty("refresh_token").GetString()!;
        var refreshed = await native.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["client_id"] = MobileAuthentication.ClientId, ["refresh_token"] = oldRefresh }));
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var rotated = await refreshed.Content.ReadFromJsonAsync<JsonElement>(); Assert.NotEqual(oldRefresh, rotated.GetProperty("refresh_token").GetString());
        var revoke = await native.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = MobileAuthentication.ClientId, ["token"] = rotated.GetProperty("refresh_token").GetString()! }));
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        native.DefaultRequestHeaders.Authorization = new("Bearer", rotated.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/v1/auth/me")).StatusCode);
    }
    [Fact]
    public async Task Native_material_views_keep_owner_scoped_replay_receipts_and_retired_writes_are_gone()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        await using (var scope = f.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<Sensei.Modules.Learning.Application.LearningFixtures>().Seed();
        using var browserA = Client(f); using var a = Client(f, false); await Register(browserA);
        using var browserB = Client(f); using var b = Client(f, false); await Register(browserB);
        var tokensA = await Authorize(browserA, a); var tokensB = await Authorize(browserB, b);
        a.DefaultRequestHeaders.Authorization = new("Bearer", tokensA.GetProperty("access_token").GetString());
        b.DefaultRequestHeaders.Authorization = new("Bearer", tokensB.GetProperty("access_token").GetString());
        Guid material;
        await using (var scope = f.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            material = await db.Set<Sensei.Modules.Learning.Domain.MaterialLocalization>()
                .Where(x => x.Available && x.PackVersionId == null).Select(x => x.Id).FirstAsync();
        }
        var input = new { operationId = Guid.NewGuid(), materialVersionId = material };
        async Task<bool> Record(HttpClient native)
        {
            using var response = await native.PostAsJsonAsync("/api/v1/learning/material-views", input);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var receipt = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(input.operationId, receipt.GetProperty("operationId").GetGuid());
            return receipt.GetProperty("replayed").GetBoolean();
        }
        Assert.False(await Record(a));
        Assert.True(await Record(a));
        Assert.False(await Record(b));
        Assert.True(await Record(b));
        using var retired = await a.PostAsJsonAsync("/api/v1/learning/sessions", new { operationId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Gone, retired.StatusCode);
        Assert.Equal("practice_schema_retired", (await retired.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Unregistered_redirects_foreign_scopes_and_expired_grants_are_rejected()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, testOwners: false);
        using var browser = Client(f); using var native = Client(f, false); var owner = await Register(browser);
        var query = new Dictionary<string, string?> { ["client_id"] = MobileAuthentication.ClientId, ["redirect_uri"] = "other.app:/callback", ["response_type"] = "code", ["scope"] = "openid learning:read", ["code_challenge"] = new string('x', 43), ["code_challenge_method"] = "S256" };
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", query))).StatusCode);
        query["redirect_uri"] = MobileAuthentication.Callback; query["scope"] = "openid professional-events:write";
        var rejected = await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", query));
        Assert.True(rejected.StatusCode == HttpStatusCode.BadRequest || rejected.Headers.Location?.Query.Contains("error=") == true);
        var tokens = await Authorize(browser, native);
        await using var scope = f.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var grant = await db.Set<MobileGrant>().SingleAsync(x => x.OwnerId == owner); grant.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1); await db.SaveChangesAsync();
        native.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/v1/learning/topics")).StatusCode);
    }
}
