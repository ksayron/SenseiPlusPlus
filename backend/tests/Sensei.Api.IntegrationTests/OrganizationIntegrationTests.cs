using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Sensei.Host.Authentication;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Evidence.Domain;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class OrganizationIntegrationTests(PostgreSqlFixture fixture)
{
    private const string Password = "Organization-Test-Password1!";
    private sealed class Permissions : IExternalRepositoryPermissions
    {
        public ConcurrentDictionary<(Guid, Guid), ExternalRepositoryDecision> Values { get; } = new();
        public Task<ExternalRepositoryDecision> ReadAsync(Guid organization, Guid owner, Guid repository, CancellationToken ct)
            => Task.FromResult(Values.GetValueOrDefault((owner, repository), ExternalRepositoryDecision.Unknown));
        public async Task<ExternalRepositoryPermission> InspectAsync(Guid organization, Guid owner, Guid repository, CancellationToken ct)
            => new(await ReadAsync(organization, owner, repository, ct), "GitLab.com", "", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5));
    }
    private sealed class Factory(string connection, Permissions permissions) : SenseiWebApplicationFactory(connection, testOwners: false)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services => { services.RemoveAll<IExternalRepositoryPermissions>(); services.AddSingleton<IExternalRepositoryPermissions>(permissions); });
        }
    }
    private sealed record Company(Guid Id, UserAccount[] People);
    private sealed class Harness : IAsyncDisposable
    {
        public readonly Permissions Permissions = new();
        public readonly Factory Factory;
        public Harness(string connection) => Factory = new(connection, Permissions);
        public async Task<Company> Seed(string name, int people = 4)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var company = Organization.Create(name, DateTimeOffset.UtcNow); db.Add(company); await db.SaveChangesAsync();
            var employees = new List<UserAccount>();
            for (var i = 0; i < people; i++)
            {
                var user = UserAccount.CreateWork(company.Id, $"work-{Guid.NewGuid():N}@example.test", $"Employee {i}", "en", "en", "UTC", DateTimeOffset.UtcNow);
                db.Add(user);
                var result = await users.CreateAsync(new LoginAccount { Id = user.Id, UserName = user.Email, Email = user.Email }, Password);
                Assert.True(result.Succeeded, string.Join(";", result.Errors.Select(x => x.Description)));
                employees.Add(user);
            }
            db.Add(OrganizationManager.Assign(company.Id, employees[0].Id)); await db.SaveChangesAsync(); await transaction.CommitAsync();
            return new(company.Id, employees.ToArray());
        }
        public async Task<HttpClient> Login(UserAccount account)
        {
            var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
            await Csrf(client); var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { account.Email, Password });
            await Success(response); var session = await Json(response);
            Assert.Equal("Work", session.GetProperty("accountType").GetString()); Assert.Equal(account.OrganizationId, session.GetProperty("organizationId").GetGuid());
            await Csrf(client); return client;
        }
        public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
    }
    private static async Task Csrf(HttpClient client)
    { var value = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Remove("X-CSRF-Token"); client.DefaultRequestHeaders.Add("X-CSRF-Token", value.GetProperty("token").GetString()); }
    private static Task<JsonElement> Json(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<JsonElement>();
    private static async Task Success(HttpResponseMessage response) => Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    private static string Projects(Company c) => $"/api/v1/organizations/{c.Id}/projects";
    private static string Project(Company c, Guid p) => $"{Projects(c)}/{p}";
    private static async Task<Guid> CreateProject(HttpClient manager, Company company, string name)
    { var response = await manager.PostAsJsonAsync(Projects(company), new { name, summary = "Product implementation" }); await Success(response); return (await Json(response)).GetProperty("id").GetGuid(); }
    private static async Task<string> Version(HttpClient manager, Company company, Guid project)
    { var response = await manager.GetAsync(Project(company, project)); await Success(response); return response.Headers.ETag!.ToString(); }
    private static async Task<HttpResponseMessage> Change(HttpClient actor, HttpClient manager, Company company, Guid project, string suffix, object? body = null, bool delete = false, string? version = null)
    {
        using var request = new HttpRequestMessage(delete ? HttpMethod.Delete : HttpMethod.Put, Project(company, project) + suffix);
        request.Headers.TryAddWithoutValidation("If-Match", version ?? await Version(manager, company, project));
        if (body is not null) request.Content = JsonContent.Create(body);
        return await actor.SendAsync(request);
    }
    private static async Task Assign(HttpClient actor, HttpClient manager, Company c, Guid project, UserAccount employee, string role)
        => await Success(await Change(actor, manager, c, project, $"/members/{employee.Id}", new { role }));

    [Fact]
    public async Task Work_profile_is_owner_only_versioned_and_does_not_change_personal()
    {
        const string url = "/api/v1/work/me/profile";
        await using var h = new Harness(fixture.ConnectionString);
        var company = await h.Seed("Work profiles");
        using var manager = await h.Login(company.People[0]);
        using var employee = await h.Login(company.People[1]);
        using var personal = h.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await personal.GetAsync(url)).StatusCode);
        await Csrf(personal);
        await Success(await personal.PostAsJsonAsync("/api/v1/auth/register", new {
            email = $"profile-personal-{Guid.NewGuid():N}@example.test", Password, displayName = "Personal Original"
        }));
        await Csrf(personal);
        Assert.Equal(HttpStatusCode.Forbidden, (await personal.GetAsync(url)).StatusCode);

        async Task<HttpResponseMessage> Save(HttpClient client, object body, string? tag = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body) };
            if (tag is not null) request.Headers.TryAddWithoutValidation("If-Match", tag);
            return await client.SendAsync(request);
        }
        using var initial = await employee.GetAsync(url);
        await Success(initial);
        var version = initial.Headers.ETag!.ToString();
        Assert.Equal(JsonValueKind.Null, (await Json(initial)).GetProperty("avatar").ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, (await Save(personal, new { displayName = "Blocked", avatar = "mentor" }, version)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Save(employee, new { displayName = "Employee Edited", avatar = "mentor" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(employee, new { displayName = "Employee Edited", avatar = "https://example.test/img" }, version)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(employee, new { displayName = "   ", avatar = "mentor" }, version)).StatusCode);

        using var updated = await Save(employee, new {
            displayName = " Employee Edited ", avatar = "mentor", ownerId = company.People[0].Id, organizationId = Guid.NewGuid()
        }, version);
        await Success(updated);
        var profile = await Json(updated);
        Assert.Equal("Employee Edited", profile.GetProperty("displayName").GetString());
        Assert.Equal("mentor", profile.GetProperty("avatar").GetString());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Save(employee, new { displayName = "Stale", avatar = "robot" }, version)).StatusCode);
        var employeeSession = await employee.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal("Employee Edited", employeeSession.GetProperty("displayName").GetString());
        Assert.Equal("mentor", employeeSession.GetProperty("avatar").GetString());
        Assert.Equal(company.Id, employeeSession.GetProperty("organizationId").GetGuid());
        var managerProfile = await manager.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(company.People[0].DisplayName, managerProfile.GetProperty("displayName").GetString());
        Assert.Equal(JsonValueKind.Null, managerProfile.GetProperty("avatar").ValueKind);
        var personalSession = await personal.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal("Personal Original", personalSession.GetProperty("displayName").GetString());
        Assert.False(personalSession.TryGetProperty("avatar", out _));

        using var cleared = await Save(employee, new { displayName = "Employee Edited", avatar = (string?)null }, updated.Headers.ETag!.ToString());
        await Success(cleared);
        Assert.Equal(JsonValueKind.Null, (await Json(cleared)).GetProperty("avatar").ValueKind);
    }

    [Fact]
    public async Task Project_review_rules_enforce_authority_preconditions_and_append_only_history()
    {
        await using var h = new Harness(fixture.ConnectionString);
        var c = await h.Seed("Review rules"); var other = await h.Seed("Other review company");
        using var manager = await h.Login(c.People[0]); using var lead = await h.Login(c.People[1]);
        using var developer = await h.Login(c.People[2]); using var observer = await h.Login(c.People[3]);
        using var stranger = await h.Login(other.People[0]);
        var project = await CreateProject(manager, c, "Review product");
        await Assign(manager, manager, c, project, c.People[1], "Lead");
        await Assign(manager, manager, c, project, c.People[2], "Developer");
        await Assign(manager, manager, c, project, c.People[3], "Observer");
        var url = Project(c, project) + "/review-rules";
        var initial = await lead.GetAsync(url); await Success(initial);
        var empty = (await Json(initial)).GetProperty("rules");
        Assert.Equal(0, empty.GetProperty("revision").GetInt32());
        Assert.False(empty.GetProperty("settings").GetProperty("allowRepositoryContext").GetBoolean());
        var token = initial.Headers.ETag!.ToString();
        object Settings(string text) => new { instruction = text, guidelines = "Use explicit null checks.", useCodeStyleFile = true,
            allowRepositoryContext = false, wikiLinks = new[] { new { title = "Architecture", url = "https://wiki.example.test/architecture" } } };
        async Task<HttpResponseMessage> Save(HttpClient client, string text, string? version)
        {
            using var message = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(Settings(text)) };
            if (version is not null) message.Headers.TryAddWithoutValidation("If-Match", version);
            return await client.SendAsync(message);
        }
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Save(lead, "Missing token", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Save(developer, "Unauthorized", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Save(observer, "Unauthorized", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await developer.GetAsync(url + "/history")).StatusCode);
        await Success(await observer.GetAsync(url));

        var competing = await Task.WhenAll(Save(lead, "Lead revision", token), Save(manager, "Manager revision", token));
        Assert.Single(competing, x => x.IsSuccessStatusCode);
        Assert.Single(competing, x => x.StatusCode == HttpStatusCode.PreconditionFailed);
        var first = (await Json(competing.Single(x => x.IsSuccessStatusCode))).GetProperty("rules");
        Assert.Equal(1, first.GetProperty("revision").GetInt32());
        var refreshed = await lead.GetAsync(url); await Success(refreshed);
        Assert.True(refreshed.Headers.CacheControl!.NoStore);
        await Success(await Save(manager, "Second revision", refreshed.Headers.ETag!.ToString()));
        var history = await manager.GetFromJsonAsync<JsonElement>(url + "/history?limit=1");
        var historical = history.GetProperty("items")[0];
        Assert.Equal(first.GetProperty("settings").GetRawText(), historical.GetProperty("settings").GetRawText());
        Assert.Equal(first.GetProperty("createdBy").GetGuid(), historical.GetProperty("createdBy").GetGuid());
        Assert.Equal(1, historical.GetProperty("revision").GetInt32());
        Assert.InRange(Math.Abs((first.GetProperty("createdAt").GetDateTimeOffset() - historical.GetProperty("createdAt").GetDateTimeOffset()).Ticks), 0, 9);
        Assert.Equal(JsonValueKind.String, history.GetProperty("nextCursor").ValueKind);
        var next = await manager.GetFromJsonAsync<JsonElement>(url + "/history?limit=1&cursor=" + Uri.EscapeDataString(history.GetProperty("nextCursor").GetString()!));
        Assert.Equal("Second revision", next.GetProperty("items")[0].GetProperty("settings").GetProperty("instruction").GetString());
        var current = await lead.GetAsync(url);
        await Assign(manager, manager, c, project, c.People[1], "Developer");
        Assert.Equal(HttpStatusCode.Forbidden, (await Save(lead, "Demoted lead", current.Headers.ETag!.ToString())).StatusCode);
        var after = await manager.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(2, after.GetProperty("rules").GetProperty("revision").GetInt32());
        using var bad = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(new {
            instruction = "Rules", guidelines = "", useCodeStyleFile = false, allowRepositoryContext = true,
            wikiLinks = new[] { new { title = "Invalid URL", url = "file:///secrets" } } }) };
        bad.Headers.TryAddWithoutValidation("If-Match", await Version(manager, c, project));
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.SendAsync(bad)).StatusCode);
    }

    [Fact]
    public async Task Work_reading_and_bookmarks_are_private_and_never_create_estimates()
    {
        await using var h = new Harness(fixture.ConnectionString);
        var c = await h.Seed("Reading privacy");
        using var reader = await h.Login(c.People[1]);
        using var manager = await h.Login(c.People[0]);
        Guid material;
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var concept = Concept.Create($"work-reading-{Guid.NewGuid():N}", "Cancellation", "Cancellation propagation", "en", ConceptDifficulty.Beginner, DateTimeOffset.UtcNow);
            var article = new MaterialLocalization { ConceptId = concept.Id, BlocksJson = "[{\"kind\":\"paragraph\",\"text\":\"Reading fixture.\"}]" };
            material = article.Id;
            db.AddRange(concept, article);
            await db.SaveChangesAsync();
        }
        var path = $"/api/v1/learning/reading-materials/{material}";
        await Success(await reader.PostAsJsonAsync("/api/v1/learning/material-views", new { operationId = Guid.NewGuid(), materialVersionId = material }));
        var detail = await reader.GetFromJsonAsync<JsonElement>(path);
        var version = detail.GetProperty("material").GetProperty("reading").GetProperty("version").GetInt32();
        await Success(await reader.PutAsJsonAsync(path + "/state", new { action = "bookmark", value = true, version }));
        Assert.True((await reader.GetFromJsonAsync<JsonElement>(path)).GetProperty("material").GetProperty("reading").GetProperty("isBookmarked").GetBoolean());
        Assert.False((await manager.GetFromJsonAsync<JsonElement>(path)).GetProperty("material").GetProperty("reading").GetProperty("isBookmarked").GetBoolean());
        reader.DefaultRequestHeaders.Add("X-Expected-Owner", c.People[0].Id.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await reader.GetAsync(path)).StatusCode);
        await using var verification = h.Factory.Services.CreateAsyncScope();
        var verify = verification.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await verify.Set<EvidenceObservation>().AnyAsync(x => x.OwnerId == c.People[1].Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Bearer_requests_recheck_persisted_account_type_instead_of_trusting_existing_token_scopes(bool mobile)
    {
        await using var h = new Harness(fixture.ConnectionString);
        var company = await h.Seed("Bearer boundaries");
        using var browser = h.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        using var bearer = h.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false, HandleCookies = false });
        await Csrf(browser);
        var registered = await browser.PostAsJsonAsync("/api/v1/auth/register", new { email = $"token-{Guid.NewGuid():N}@example.test", Password, displayName = "Token fixture" });
        await Success(registered);
        var owner = (await Json(registered)).GetProperty("id").GetGuid();
        await Csrf(browser);
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var client = mobile ? MobileAuthentication.ClientId : AgentOAuth.ClientId;
        var redirect = mobile ? MobileAuthentication.Callback : "http://localhost:51111/";
        var query = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?> {
            ["client_id"] = client, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = string.Join(' ', mobile ? MobileAuthentication.AllowedScopes : AgentOAuth.AllowedScopes),
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["code_challenge_method"] = "S256", ["state"] = "organization-fixture", ["nonce"] = "organization-fixture" });
        var start = await browser.GetAsync(query);
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var ticket = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["request"].ToString();
        var consent = await browser.PostAsJsonAsync($"/api/v1/auth/cli-consent/{ticket}", new { approve = true });
        await Success(consent);
        var grant = await browser.GetAsync((await Json(consent)).GetProperty("redirect").GetString());
        Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);
        var code = QueryHelpers.ParseQuery(grant.Headers.Location!.Query)["code"].ToString();
        var tokens = await bearer.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["client_id"] = client, ["redirect_uri"] = redirect, ["code"] = code, ["code_verifier"] = verifier }));
        await Success(tokens);
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await Json(tokens)).GetProperty("access_token").GetString());
        // Trusted fixture SQL exercises defense against previously issued credentials.
        // No public account-conversion operation is introduced by this test.
        await using (var scope = h.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.users SET account_type = 'Work', organization_id = {company.Id} WHERE id = {owner}");
        if (mobile)
        {
            Assert.Equal("Work", (await bearer.GetFromJsonAsync<JsonElement>("/api/v1/auth/me")).GetProperty("accountType").GetString());
            Assert.Equal(HttpStatusCode.Forbidden, (await bearer.GetAsync("/api/v1/learning/sessions")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await bearer.PostAsJsonAsync("/api/v1/learning/sessions", new { })).StatusCode);
        }
        else
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await bearer.GetAsync("/api/v1/agent/concepts")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await bearer.PostAsJsonAsync("/api/v1/agent/code-checks", new { })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync(query)).StatusCode);
    }

    [Fact]
    public async Task Work_cookie_keeps_personal_features_private_and_registration_cannot_select_work_type()
    {
        await using var h = new Harness(fixture.ConnectionString); var company = await h.Seed("Account boundary"); using var work = await h.Login(company.People[0]);
        foreach (var path in new[] { "/api/v1/profile", "/api/v1/learning/sessions", "/api/v1/learning/code-checks", "/api/v1/learning/knowledge-changes", "/api/v1/evidence/knowledge", "/api/v1/evidence/observations", "/api/v1/sync/snapshot", "/api/v1/learning/offline-packs/personal-library", "/api/v1/admin/session" })
            Assert.Equal(HttpStatusCode.Forbidden, (await work.GetAsync(path)).StatusCode);
        await Success(await work.GetAsync("/api/v1/interviews"));
        Assert.True((await work.GetFromJsonAsync<JsonElement>("/api/v1/interviews/access")).GetProperty("canConduct").GetBoolean());
        var interview = await work.PostAsJsonAsync("/api/v1/interviews", new { mode = "Human", targetKind = "Role", target = "C# .NET", level = "junior", language = "en" });
        await Success(interview); Assert.True((await Json(interview)).GetProperty("ownerIsInterviewer").GetBoolean());
        using var unassigned = await h.Login(company.People[1]);
        Assert.Equal(HttpStatusCode.Forbidden, (await unassigned.GetAsync("/api/v1/interviews")).StatusCode);
        Assert.False((await unassigned.GetFromJsonAsync<JsonElement>("/api/v1/interviews/access")).GetProperty("canConduct").GetBoolean());
        foreach (var path in new[] { "/api/v1/learning/sessions", "/api/v1/sync/push", $"/api/v1/learning/attempts/{Guid.NewGuid()}/assessments" })
            Assert.Equal(HttpStatusCode.Forbidden, (await work.PostAsJsonAsync(path, new { })).StatusCode);
        await Success(await work.GetAsync("/api/v1/learning/reading-catalogue")); await Success(await work.GetAsync("/api/v1/learning/reading-materials"));
        var own = await work.GetAsync($"/api/v1/identity/users/{company.People[0].Id}"); await Success(own);
        using var update = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/identity/users/{company.People[0].Id}") { Content = JsonContent.Create(new { displayName = "Updated", uiLocale = "ru", answerLanguage = "en", timeZone = "UTC", accountType = "Personal", organizationId = Guid.NewGuid() }) };
        update.Headers.TryAddWithoutValidation("If-Match", own.Headers.ETag!.ToString()); await Success(await work.SendAsync(update));
        var me = await work.GetFromJsonAsync<JsonElement>("/api/v1/auth/me"); Assert.Equal("Work", me.GetProperty("accountType").GetString()); Assert.Equal(company.Id, me.GetProperty("organizationId").GetGuid());
        using var personal = h.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost") }); await Csrf(personal);
        var registered = await personal.PostAsJsonAsync("/api/v1/auth/register", new { email = $"personal-{Guid.NewGuid():N}@example.test", Password, displayName = "Personal", accountType = "Work", organizationId = company.Id });
        await Success(registered); var session = await Json(registered); Assert.Equal("Personal", session.GetProperty("accountType").GetString()); Assert.Equal(JsonValueKind.Null, session.GetProperty("organizationId").ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, (await personal.GetAsync("/api/v1/organizations/current")).StatusCode);
        await Success(await personal.GetAsync("/api/v1/profile"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await work.PostAsJsonAsync("/api/v1/agent/code-checks", new { })).StatusCode);
    }

    [Fact]
    public async Task Projects_have_direct_independent_roles_multiple_leads_and_company_isolation()
    {
        await using var h = new Harness(fixture.ConnectionString); var a = await h.Seed("Company A"); var b = await h.Seed("Company B");
        using var manager = await h.Login(a.People[0]); using var other = await h.Login(b.People[0]); using var employee = await h.Login(a.People[1]); using var observer = await h.Login(a.People[3]);
        var p = await CreateProject(manager, a, "Product A"); var q = await CreateProject(manager, a, "Product B"); var foreign = await CreateProject(other, b, "Other company");
        await Assign(manager, manager, a, p, a.People[1], "Developer"); await Assign(manager, manager, a, q, a.People[1], "Lead");
        await Assign(manager, manager, a, q, a.People[2], "Lead"); await Assign(manager, manager, a, q, a.People[3], "Observer");
        var list = await employee.GetFromJsonAsync<JsonElement>(Projects(a)); Assert.Equal(2, list.GetProperty("items").GetArrayLength());
        Assert.Equal("Developer", (await employee.GetFromJsonAsync<JsonElement>(Project(a, p))).GetProperty("role").GetString());
        Assert.Equal("Lead", (await employee.GetFromJsonAsync<JsonElement>(Project(a, q))).GetProperty("role").GetString());
        var members = await employee.GetFromJsonAsync<JsonElement>(Project(a, q) + "/members"); Assert.Equal(2, members.GetProperty("items").EnumerateArray().Count(x => x.GetProperty("role").GetString() == "Lead"));
        Assert.Equal(HttpStatusCode.Forbidden, (await Change(employee, manager, a, p, $"/members/{a.People[3].Id}", new { role = "Lead" })).StatusCode);
        await Assign(employee, manager, a, q, a.People[2], "Lead");
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(Project(b, foreign))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(Project(a, foreign))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Change(manager, manager, a, q, $"/members/{b.People[1].Id}", new { role = "Developer" })).StatusCode);
        var safe = await observer.GetFromJsonAsync<JsonElement>(Project(a, q)); Assert.DoesNotContain("remote", safe.GetRawText()); Assert.DoesNotContain("email", safe.GetRawText());
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.GetAsync(Project(a, q) + "/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.GetAsync(Project(a, q) + "/repository-links")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/v1/admin/users")).StatusCode);
        using var scope = h.Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<AccountAccess>().AnyAsync(x => x.OwnerId == a.People[0].Id && x.Role == StaffRole.Admin));
    }

    [Fact]
    public async Task Last_lead_can_leave_without_random_successor_and_only_manager_restores_leadership()
    {
        await using var h = new Harness(fixture.ConnectionString); var c = await h.Seed("Lead replacement"); using var manager = await h.Login(c.People[0]); using var first = await h.Login(c.People[1]); using var second = await h.Login(c.People[2]); using var developer = await h.Login(c.People[3]);
        var p = await CreateProject(manager, c, "Product"); await Assign(manager, manager, c, p, c.People[1], "Lead"); await Assign(first, manager, c, p, c.People[2], "Lead"); await Assign(first, manager, c, p, c.People[3], "Developer");
        await Success(await Change(first, manager, c, p, $"/members/{c.People[1].Id}", delete: true));
        await Success(await Change(second, manager, c, p, $"/members/{c.People[2].Id}", delete: true));
        var members = await manager.GetFromJsonAsync<JsonElement>(Project(c, p) + "/members"); Assert.Single(members.GetProperty("items").EnumerateArray()); Assert.Equal("Developer", members.GetProperty("items")[0].GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await Change(developer, manager, c, p, $"/members/{c.People[3].Id}", new { role = "Lead" })).StatusCode);
        await Assign(manager, manager, c, p, c.People[3], "Lead"); await Success(await developer.GetAsync(Project(c, p) + "/members"));
        Assert.Equal(HttpStatusCode.NotFound, (await first.GetAsync(Project(c, p))).StatusCode);
    }

    [Fact]
    public async Task Repository_access_intersects_direct_assignment_with_external_acl_on_every_read()
    {
        await using var h = new Harness(fixture.ConnectionString); var c = await h.Seed("Repository access"); using var manager = await h.Login(c.People[0]); using var developer = await h.Login(c.People[1]); using var observer = await h.Login(c.People[2]);
        var p = await CreateProject(manager, c, "Product"); var q = await CreateProject(manager, c, "Other product"); await Assign(manager, manager, c, p, c.People[1], "Developer"); await Assign(manager, manager, c, p, c.People[2], "Observer");
        var registered = await manager.PostAsJsonAsync($"/api/v1/organizations/{c.Id}/repositories", new { name = "Monorepo", remote = "https://git.example.test/products/main.git" }); await Success(registered); var r = (await Json(registered)).GetProperty("id").GetGuid();
        await Success(await manager.GetAsync(registered.Headers.Location));
        await Success(await Change(manager, manager, c, p, $"/repository-links/{r}")); await Success(await Change(manager, manager, c, q, $"/repository-links/{r}"));
        foreach (var decision in new[] { ExternalRepositoryDecision.Unknown, ExternalRepositoryDecision.Denied })
        { h.Permissions.Values[(c.People[1].Id, r)] = decision; Assert.Equal(HttpStatusCode.Forbidden, (await Change(manager, manager, c, p, $"/repositories/{r}/members/{c.People[1].Id}")).StatusCode); }
        h.Permissions.Values[(c.People[1].Id, r)] = ExternalRepositoryDecision.Allowed;
        Assert.Equal(HttpStatusCode.NotFound, (await developer.GetAsync(Project(c, p) + $"/repositories/{r}")).StatusCode);
        await Success(await Change(manager, manager, c, p, $"/repositories/{r}/members/{c.People[1].Id}")); await Success(await developer.GetAsync(Project(c, p) + $"/repositories/{r}"));
        foreach (var decision in new[] { ExternalRepositoryDecision.Unknown, ExternalRepositoryDecision.Denied })
        {
            h.Permissions.Values[(c.People[1].Id, r)] = decision;
            Assert.Equal(HttpStatusCode.Forbidden, (await developer.GetAsync(Project(c, p) + $"/repositories/{r}")).StatusCode);
            Assert.Empty((await developer.GetFromJsonAsync<JsonElement>(Project(c, p) + "/repositories")).GetProperty("items").EnumerateArray());
        }
        h.Permissions.Values[(c.People[1].Id, r)] = ExternalRepositoryDecision.Allowed;
        h.Permissions.Values[(c.People[2].Id, r)] = ExternalRepositoryDecision.Allowed;
        Assert.Equal(HttpStatusCode.Forbidden, (await Change(manager, manager, c, p, $"/repositories/{r}/members/{c.People[2].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await observer.GetAsync(Project(c, p) + $"/repositories/{r}")).StatusCode);
        // Leadership or company management alone never supplies a code-access assignment.
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync(Project(c, p) + $"/repositories/{r}")).StatusCode);
        await Assign(manager, manager, c, p, c.People[1], "Observer"); await Assign(manager, manager, c, p, c.People[1], "Developer");
        Assert.Equal(HttpStatusCode.NotFound, (await developer.GetAsync(Project(c, p) + $"/repositories/{r}")).StatusCode);
        await Success(await Change(manager, manager, c, p, $"/repositories/{r}/members/{c.People[1].Id}"));
        await Success(await Change(manager, manager, c, p, $"/repository-links/{r}", delete: true));
        Assert.Empty((await developer.GetFromJsonAsync<JsonElement>(Project(c, p) + "/repositories")).GetProperty("items").EnumerateArray());
        var bad = await manager.PostAsJsonAsync($"/api/v1/organizations/{c.Id}/repositories", new { name = "Credential leak", remote = "https://token:secret@git.example.test/project.git" }); Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task Project_leads_select_registered_names_and_manage_an_isolated_access_roster()
    {
        await using var h = new Harness(fixture.ConnectionString); var c = await h.Seed("Access roster"); var other = await h.Seed("Other company");
        using var manager = await h.Login(c.People[0]); using var lead = await h.Login(c.People[1]);
        using var developer = await h.Login(c.People[2]); using var observer = await h.Login(c.People[3]); using var outsider = await h.Login(other.People[0]);
        var p = await CreateProject(manager, c, "Product"); var q = await CreateProject(manager, c, "Separate product");
        await Assign(manager, manager, c, p, c.People[1], "Lead"); await Assign(manager, manager, c, p, c.People[2], "Developer"); await Assign(manager, manager, c, p, c.People[3], "Observer");
        var registered = await manager.PostAsJsonAsync($"/api/v1/organizations/{c.Id}/repositories", new { name = "Registered repository", remote = "git@gitlab.com:private/product.git" });
        await Success(registered); var r = (await Json(registered)).GetProperty("id").GetGuid();
        var options = await lead.GetFromJsonAsync<JsonElement>(Project(c, p) + "/repository-options");
        var option = Assert.Single(options.GetProperty("items").EnumerateArray());
        Assert.Equal(r, option.GetProperty("id").GetGuid()); Assert.False(option.TryGetProperty("remote", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.GetAsync($"/api/v1/organizations/{c.Id}/repositories")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.PostAsJsonAsync($"/api/v1/organizations/{c.Id}/repositories", new { name = "Denied", remote = "https://gitlab.com/x/y" })).StatusCode);
        await Success(await Change(lead, manager, c, p, $"/repository-links/{r}"));
        var url = Project(c, p) + $"/repositories/{r}/access";
        foreach (var actor in new[] { developer, observer })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await actor.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await actor.GetAsync(Project(c, p) + "/repository-options")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await lead.GetAsync(Project(c, q) + "/repository-options")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync(Project(c, q) + $"/repositories/{r}/access")).StatusCode);
        h.Permissions.Values[(c.People[2].Id, r)] = ExternalRepositoryDecision.Allowed;
        await Success(await Change(lead, manager, c, p, $"/repositories/{r}/members/{c.People[2].Id}"));
        async Task<JsonElement> Row()
        {
            var response = await lead.GetAsync(url); await Success(response); Assert.True(response.Headers.CacheControl!.NoStore);
            var json = await Json(response); return json.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == c.People[2].Id);
        }
        var allowed = await Row(); Assert.True(allowed.GetProperty("assigned").GetBoolean()); Assert.True(allowed.GetProperty("effectiveAccess").GetBoolean());
        Assert.False(allowed.TryGetProperty("email", out _)); Assert.False(allowed.TryGetProperty("remote", out _));
        Assert.Equal("GitLab.com", allowed.GetProperty("permission").GetProperty("source").GetString());
        foreach (var decision in new[] { ExternalRepositoryDecision.Denied, ExternalRepositoryDecision.Unknown })
        {
            h.Permissions.Values[(c.People[2].Id, r)] = decision;
            var denied = await Row(); Assert.True(denied.GetProperty("assigned").GetBoolean()); Assert.False(denied.GetProperty("effectiveAccess").GetBoolean());
        }
        // Revocation needs no fresh external grant, and is scoped to this project.
        await Success(await Change(lead, manager, c, p, $"/repositories/{r}/members/{c.People[2].Id}", delete: true));
        Assert.False((await Row()).GetProperty("assigned").GetBoolean());
        await Assign(manager, manager, c, p, c.People[1], "Developer");
        Assert.Equal(HttpStatusCode.Forbidden, (await lead.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Revoked_lead_cannot_finish_a_mutation_waiting_for_the_company_lock()
    {
        await using var h = new Harness(fixture.ConnectionString); var c = await h.Seed("Concurrent roles"); using var manager = await h.Login(c.People[0]); using var lead = await h.Login(c.People[1]);
        var p = await CreateProject(manager, c, "Product"); await Assign(manager, manager, c, p, c.People[1], "Lead"); var version = await Version(manager, c, p);
        await using var scope = h.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"organization:{c.Id}"}, 0))");
        var pending = Change(lead, manager, c, p, $"/members/{c.People[2].Id}", new { role = "Lead" }, version: version);
        var deadline = DateTime.UtcNow.AddSeconds(15); var waiting = false;
        while (DateTime.UtcNow < deadline && !waiting)
        {
            // Activity snapshots can be retained for this transaction; observe the new waiter each poll.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_stat_clear_snapshot()");
            waiting = await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event = 'advisory'").SingleAsync() > 0;
            if (!waiting) await Task.Delay(30);
        }
        Assert.True(waiting, "The mutation did not wait for the company lock.");
        db.Remove(await db.Set<ProjectMembership>().SingleAsync(x => x.ProjectId == p && x.OwnerId == c.People[1].Id));
        (await db.Set<ProductProject>().SingleAsync(x => x.Id == p)).Touch(); await db.SaveChangesAsync(); await transaction.CommitAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await pending).StatusCode);
        Assert.False(await db.Set<ProjectMembership>().AnyAsync(x => x.ProjectId == p && x.OwnerId == c.People[2].Id));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Change(manager, manager, c, p, "", new { name = "Stale", summary = "" }, version: version)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await manager.PutAsJsonAsync(Project(c, p), new { name = "Missing version", summary = "" })).StatusCode);
    }

    [Fact]
    public async Task Database_rejects_cross_company_membership_manager_and_repository_links()
    {
        await using var h = new Harness(fixture.ConnectionString); var a = await h.Seed("Database A"); var b = await h.Seed("Database B"); using var manager = await h.Login(a.People[0]); var p = await CreateProject(manager, a, "Product");
        await using var scope = h.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        db.Add(ProjectMembership.Assign(a.Id, p, b.People[1].Id, ProjectRole.Lead)); await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE organizations.managers SET owner_id = {b.People[0].Id} WHERE organization_id = {a.Id}"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.users SET account_type = 'Personal' WHERE id = {a.People[1].Id}"));
        var foreignRepo = RegisteredRepository.Register(b.Id, "Foreign", "git@git.example.test:foreign/repo.git", DateTimeOffset.UtcNow); db.Add(foreignRepo); await db.SaveChangesAsync();
        db.Add(ProjectRepository.Link(a.Id, p, foreignRepo.Id)); await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
