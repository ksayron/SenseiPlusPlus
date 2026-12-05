using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.ModelConnections;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class ModelConnectionIntegrationTests(PostgreSqlFixture fixture)
{
    private const string Password = "Model-Connection-Test1!";
    private const string Key = "fixture-company-secret-never-returned";
    private sealed class Harness(string connection) : IAsyncDisposable
    {
        public readonly SenseiWebApplicationFactory Factory = new(connection, testOwners: false);
        public async Task<(Guid Company, UserAccount Manager, UserAccount Employee)> Seed()
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            var org = Organization.Create("Model settings fixture", DateTimeOffset.UtcNow); db.Add(org);
            var people = Enumerable.Range(0, 2).Select(i => UserAccount.CreateWork(org.Id, $"model-{Guid.NewGuid():N}@example.test", $"Employee {i}", "en", "en", "UTC", DateTimeOffset.UtcNow)).ToArray();
            db.AddRange(people); await db.SaveChangesAsync();
            foreach (var person in people)
                Assert.True((await users.CreateAsync(new LoginAccount { Id = person.Id, UserName = person.Email, Email = person.Email, EmailConfirmed = true }, Password)).Succeeded);
            db.Add(OrganizationManager.Assign(org.Id, people[0].Id)); await db.SaveChangesAsync();
            return (org.Id, people[0], people[1]);
        }
        public async Task<HttpClient> Login(UserAccount account)
        {
            var c = Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
            await Csrf(c); Assert.True((await c.PostAsJsonAsync("/api/v1/auth/login", new { account.Email, Password })).IsSuccessStatusCode); await Csrf(c); return c;
        }
        public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
    }
    private static async Task Csrf(HttpClient c)
    {
        var token = await c.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        c.DefaultRequestHeaders.Remove("X-CSRF-Token"); c.DefaultRequestHeaders.Add("X-CSRF-Token", token.GetProperty("token").GetString());
    }
    private static string Path(Guid company) => $"/api/v1/organizations/{company}/model-connection";
    private static async Task<JsonElement> Read(HttpClient c, Guid company)
    {
        var response = await c.GetAsync(Path(company)); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var value = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal('"' + value.GetProperty("versionToken").GetString() + '"', response.Headers.ETag?.Tag);
        return value;
    }
    private static Task<HttpResponseMessage> Save(HttpClient c, Guid company, string version, string? key = Key,
        string endpoint = "https://model.corporate.example/v1/chat/completions", string model = "review-model", bool enabled = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, Path(company)) { Content = JsonContent.Create(new { endpoint, model, apiKey = key, enabled }) };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue('"' + version + '"')); return c.SendAsync(request);
    }

    [Fact]
    public async Task Manager_configuration_is_company_scoped_versioned_and_never_returns_the_key()
    {
        await using var h = new Harness(fixture.ConnectionString); var a = await h.Seed(); var b = await h.Seed();
        using var manager = await h.Login(a.Manager); using var employee = await h.Login(a.Employee); using var foreign = await h.Login(b.Manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync(Path(a.Company))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await foreign.GetAsync(Path(a.Company))).StatusCode);
        var initial = await Read(manager, a.Company); Assert.False(initial.GetProperty("hasKey").GetBoolean());
        var version = initial.GetProperty("versionToken").GetString()!;
        Assert.Equal(HttpStatusCode.Forbidden, (await Save(employee, a.Company, version)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Save(foreign, a.Company, version)).StatusCode);
        var saved = await Save(manager, a.Company, version); Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.DoesNotContain(Key, await saved.Content.ReadAsStringAsync());
        var first = await Read(manager, a.Company); Assert.True(first.GetProperty("hasKey").GetBoolean()); Assert.True(first.GetProperty("keyAvailable").GetBoolean());
        Assert.Equal(1, first.GetProperty("recipientRevision").GetInt32()); Assert.Equal(1, first.GetProperty("credentialRevision").GetInt32());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Save(manager, a.Company, version, "stale-key")).StatusCode);
        var rotated = await Save(manager, a.Company, first.GetProperty("versionToken").GetString()!, "rotated-fixture-key"); Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var second = await Read(manager, a.Company); Assert.Equal(1, second.GetProperty("recipientRevision").GetInt32()); Assert.Equal(2, second.GetProperty("credentialRevision").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await Save(manager, a.Company, second.GetProperty("versionToken").GetString()!, null, model: "replacement-model", enabled: false)).StatusCode);
        var disabled = await Read(manager, a.Company); Assert.False(disabled.GetProperty("enabled").GetBoolean());
        Assert.Equal(2, disabled.GetProperty("recipientRevision").GetInt32()); Assert.Equal(2, disabled.GetProperty("credentialRevision").GetInt32());
        await using var scope = h.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var stored = await db.Set<CompanyModelConnection>().SingleAsync(x => x.OrganizationId == a.Company);
        Assert.DoesNotContain("rotated-fixture-key", stored.ProtectedKey);
        var protection = scope.ServiceProvider.GetRequiredService<ModelCredentialProtection>();
        Assert.True(protection.Readable(a.Company, stored.ProtectedKey)); Assert.False(protection.Readable(b.Company, stored.ProtectedKey));
        var audit = await db.Set<Sensei.Host.Administration.AdminAuditEntry>().Where(x => x.TargetId == a.Company).Select(x => x.Details).ToArrayAsync();
        Assert.All(audit, detail => { Assert.DoesNotContain(Key, detail); Assert.DoesNotContain("rotated-fixture-key", detail); });
    }

    [Fact]
    public async Task Configuration_requires_csrf_a_key_and_strong_preconditions_and_rejects_unsafe_urls()
    {
        await using var h = new Harness(fixture.ConnectionString); var a = await h.Seed(); using var c = await h.Login(a.Manager);
        var initial = await Read(c, a.Company); var version = initial.GetProperty("versionToken").GetString()!;
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await c.PutAsJsonAsync(Path(a.Company), new { endpoint = "https://model.test/chat", model = "model", apiKey = Key })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(c, a.Company, version, null)).StatusCode);
        foreach (var endpoint in new[] { "http://model.test/chat", "https://name:password@model.test/chat", "https://model.test/chat?key=secret", "https://model.test/chat#secret", "file:///private/key" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Save(c, a.Company, version, endpoint: endpoint)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(c, a.Company, version, "key\r\nInjected: header")).StatusCode);
        c.DefaultRequestHeaders.Remove("X-CSRF-Token"); Assert.Equal(HttpStatusCode.BadRequest, (await Save(c, a.Company, version)).StatusCode);
    }

    [Fact]
    public async Task Personal_accounts_cannot_read_settings_and_unreadable_keys_cannot_be_enabled()
    {
        await using var h = new Harness(fixture.ConnectionString); var a = await h.Seed(); using var manager = await h.Login(a.Manager);
        using var personal = h.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        await Csrf(personal);
        Assert.Equal(HttpStatusCode.Created, (await personal.PostAsJsonAsync("/api/v1/auth/register", new { email = $"personal-model-{Guid.NewGuid():N}@example.test", Password, displayName = "Personal fixture" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await personal.GetAsync(Path(a.Company))).StatusCode);
        var initial = await Read(manager, a.Company);
        Assert.Equal(HttpStatusCode.OK, (await Save(manager, a.Company, initial.GetProperty("versionToken").GetString()!)).StatusCode);
        await using (var scope = h.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<CompanyModelConnection>()
                .Where(x => x.OrganizationId == a.Company).ExecuteUpdateAsync(update => update.SetProperty(x => x.ProtectedKey, "corrupted-ciphertext"));
        var unreadable = await Read(manager, a.Company);
        Assert.True(unreadable.GetProperty("hasKey").GetBoolean()); Assert.False(unreadable.GetProperty("keyAvailable").GetBoolean());
        Assert.DoesNotContain("corrupted-ciphertext", unreadable.GetRawText());
        var version = unreadable.GetProperty("versionToken").GetString()!;
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(manager, a.Company, version, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Save(manager, a.Company, version, null, enabled: false)).StatusCode);
        var disabled = await Read(manager, a.Company);
        Assert.Equal(HttpStatusCode.OK, (await Save(manager, a.Company, disabled.GetProperty("versionToken").GetString()!, "replacement-readable-key")).StatusCode);
        Assert.True((await Read(manager, a.Company)).GetProperty("keyAvailable").GetBoolean());
    }

    [Fact]
    public async Task Concurrent_saves_commit_once_and_revoked_manager_cannot_change_settings()
    {
        await using var h = new Harness(fixture.ConnectionString); var a = await h.Seed(); using var c = await h.Login(a.Manager);
        var initial = await Read(c, a.Company); var version = initial.GetProperty("versionToken").GetString()!;
        var results = await Task.WhenAll(Save(c, a.Company, version), Save(c, a.Company, version, "other-fixture-key"));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK); Assert.Single(results, r => r.StatusCode == HttpStatusCode.PreconditionFailed);
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            await db.Set<OrganizationManager>().Where(x => x.OrganizationId == a.Company).ExecuteDeleteAsync();
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await Save(c, a.Company, (await results.Single(r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("versionToken").GetString()!)).StatusCode);
    }
}
