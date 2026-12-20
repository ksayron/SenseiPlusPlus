using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Sensei.LocalAgent.Sync;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Authentication;
using Sensei.Host.ModelConnections;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class WorkModelAccessTests(PostgreSqlFixture fixture)
{
    private const string Password = "Work-Model-Test1!";
    private const string Key = "work-model-secret-fixture";
    private sealed class Permissions : IExternalRepositoryPermissions
    {
        public ExternalRepositoryDecision Decision = ExternalRepositoryDecision.Allowed;
        public bool Expired;
        public int Checks;
        public Task<ExternalRepositoryDecision> ReadAsync(Guid o, Guid u, Guid r, CancellationToken ct) { Checks++; return Task.FromResult(Decision); }
        public Task<ExternalRepositoryPermission> InspectAsync(Guid o, Guid u, Guid r, CancellationToken ct) => Task.FromResult(new ExternalRepositoryPermission(Decision, "GitLab.com", "", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(Expired ? -1 : 5)));
    }
    private sealed class Factory(string connection, Permissions permissions, Uri? native = null, string? ring = null) : SenseiWebApplicationFactory(connection, testOwners: false)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            if (native is not null)
            {
                builder.UseEnvironment("Development");
                // OAuth is configured while the minimal host is built; these must be host settings,
                // rather than configuration callbacks that run after AddAgentOAuth has read them.
                builder.UseSetting("AgentOAuth:Issuer", native.AbsoluteUri).UseSetting("AgentOAuth:WebOrigin", native.AbsoluteUri)
                    .UseSetting("AgentOAuth:AllowInsecureLoopback", "true").UseSetting("ModelCredentials:KeyRingPath", ring!);
            }
            builder.ConfigureTestServices(s => { s.RemoveAll<IExternalRepositoryPermissions>(); s.AddSingleton<IExternalRepositoryPermissions>(permissions); });
        }
    }
    private sealed class Harness : IAsyncDisposable
    {
        public readonly Permissions Permissions = new();
        public readonly Factory Factory;
        public Guid Company, Project, Repository;
        public UserAccount Employee = null!, Manager = null!;
        private readonly Uri origin;
        private readonly string? ring;
        public Harness(string connection, bool native = false)
        {
            origin = new("https://localhost");
            if (native)
            {
                using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); listener.Start();
                origin = new($"http://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/");
                ring = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sensei-work-native-" + Guid.NewGuid().ToString("N"));
            }
            Factory = new(connection, Permissions, native ? origin : null, ring);
            if (native) Factory.UseKestrel(origin.Port);
        }
        public HttpClient Client(bool cookies = true) => ring is not null
            ? new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = cookies }) { BaseAddress = origin }
            : Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = origin, AllowAutoRedirect = false, HandleCookies = cookies });
        public async Task Seed()
        {
            await using var scope = Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var org = Organization.Create("Work model fixture", DateTimeOffset.UtcNow); Company = org.Id;
            Manager = UserAccount.CreateWork(Company, $"manager-{Guid.NewGuid():N}@example.test", "Manager", "en", "en", "UTC", DateTimeOffset.UtcNow);
            Employee = UserAccount.CreateWork(Company, $"employee-{Guid.NewGuid():N}@example.test", "Employee", "en", "en", "UTC", DateTimeOffset.UtcNow);
            var project = ProductProject.Create(Company, "Project", "", DateTimeOffset.UtcNow); Project = project.Id;
            var repo = RegisteredRepository.Register(Company, "Repository", "https://gitlab.com/example/repository.git", DateTimeOffset.UtcNow); Repository = repo.Id;
            db.AddRange(org, Manager, Employee, project, repo, OrganizationManager.Assign(Company, Manager.Id),
                ProjectMembership.Assign(Company, Project, Employee.Id, ProjectRole.Developer), ProjectRepository.Link(Company, Project, Repository), RepositoryAssignment.Assign(Company, Project, Repository, Employee.Id));
            await db.SaveChangesAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            foreach (var u in new[] { Manager, Employee }) Assert.True((await users.CreateAsync(new LoginAccount { Id = u.Id, UserName = u.Email, Email = u.Email, EmailConfirmed = true }, Password)).Succeeded);
            db.Add(new CompanyModelConnection { OrganizationId = Company, Endpoint = "https://model.test/v1/chat/completions", Model = "fixture", Enabled = true, RecipientRevision = 1, CredentialRevision = 1, ProtectedKey = scope.ServiceProvider.GetRequiredService<ModelCredentialProtection>().Protect(Company, Key) });
            await db.SaveChangesAsync();
        }
        public async Task<HttpClient> Login(UserAccount u)
        {
            var c = Client(); await Csrf(c); Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/auth/login", new { u.Email, Password })).StatusCode); await Csrf(c); return c;
        }
        public string Path => $"/api/v1/agent/work/organizations/{Company}/projects/{Project}/repositories/{Repository}";
        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            if (ring is not null && System.IO.Path.GetFullPath(ring).StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()) + "sensei-work-native-", StringComparison.OrdinalIgnoreCase) && Directory.Exists(ring)) Directory.Delete(ring, true);
        }
    }
    private static async Task Csrf(HttpClient c)
    { var j = await c.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); c.DefaultRequestHeaders.Remove("X-CSRF-Token"); c.DefaultRequestHeaders.Add("X-CSRF-Token", j.GetProperty("token").GetString()); }
    private static string Authorization(string scopes, string verifier) => QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?> {
        ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = "http://localhost:51111/", ["response_type"] = "code", ["scope"] = scopes,
        ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["code_challenge_method"] = "S256", ["state"] = "fixture-state", ["nonce"] = "fixture-nonce" });
    private static async Task<JsonElement> Authorize(HttpClient browser, HttpClient cli, bool work = true)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var initial = await browser.GetAsync(Authorization(string.Join(' ', work ? AgentOAuth.WorkScopes : AgentOAuth.AllowedScopes), verifier));
        Assert.Equal(HttpStatusCode.Redirect, initial.StatusCode);
        Assert.Equal(work ? "/agent/work/authorize" : "/agent/authorize", initial.Headers.Location!.AbsolutePath);
        var ticket = QueryHelpers.ParseQuery(initial.Headers.Location.Query)["request"].ToString();
        var path = $"/api/v1/auth/{(work ? "work-cli-consent" : "cli-consent")}/{ticket}";
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(path)).StatusCode);
        var otherConsent = await browser.GetAsync($"/api/v1/auth/{(work ? "cli-consent" : "work-cli-consent")}/{ticket}");
        Assert.Contains(otherConsent.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        var csrf = browser.DefaultRequestHeaders.GetValues("X-CSRF-Token").Single(); browser.DefaultRequestHeaders.Remove("X-CSRF-Token");
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync(path, new { approve = true })).StatusCode); browser.DefaultRequestHeaders.Add("X-CSRF-Token", csrf);
        var consent = await browser.PostAsJsonAsync(path, new { approve = true }); Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        var grant = await browser.GetAsync((await consent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirect").GetString()); Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);
        var callback = QueryHelpers.ParseQuery(grant.Headers.Location!.Query); Assert.Equal("fixture-state", callback["state"]);
        var token = await cli.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = "http://localhost:51111/", ["code"] = callback["code"].ToString(), ["code_verifier"] = verifier }));
        Assert.Equal(HttpStatusCode.OK, token.StatusCode); var result = await token.Content.ReadFromJsonAsync<JsonElement>();
        cli.DefaultRequestHeaders.Authorization = new("Bearer", result.GetProperty("access_token").GetString()); return result;
    }
    private static async Task<JsonElement> Json(HttpResponseMessage r)
    { Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync()}"); return await r.Content.ReadFromJsonAsync<JsonElement>(); }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Automatic_agent_consent_issues_only_the_authenticated_account_scopes(bool work)
    {
        await using var h = new Harness(fixture.ConnectionString);
        if (work) await h.Seed();
        using var browser = work ? await h.Login(h.Employee) : h.Client();
        using var cli = h.Client(false);
        var owner = h.Employee?.Id ?? Guid.Empty;
        if (!work)
        {
            await Csrf(browser);
            var registered = await browser.PostAsJsonAsync("/api/v1/auth/register", new { email = $"agent-auto-{Guid.NewGuid():N}@example.test", password = Password, displayName = "Personal fixture" });
            Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
            owner = (await Json(registered)).GetProperty("id").GetGuid();
            await Csrf(browser);
        }
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var initial = await browser.GetAsync(Authorization(string.Join(' ', AgentOAuth.WorkScopes.Concat(AgentOAuth.AllowedScopes).Distinct()), verifier));
        Assert.Equal(HttpStatusCode.Redirect, initial.StatusCode);
        Assert.Equal("/agent/connect", initial.Headers.Location!.AbsolutePath);
        var query = QueryHelpers.ParseQuery(initial.Headers.Location.Query);
        var ticket = query["request"];
        var path = $"/api/v1/auth/agent-cli-consent/{ticket}";
        var disclosure = await Json(await browser.GetAsync(path));
        var expected = work ? AgentOAuth.WorkScopes : AgentOAuth.AllowedScopes;
        Assert.Equal(expected.Order().ToArray(), disclosure.GetProperty("scopes").EnumerateArray().Select(x => x.GetString()).Order().ToArray());
        Assert.Equal(owner, disclosure.GetProperty("account").GetGuid());
        var oldConsent = await browser.GetAsync($"/api/v1/auth/{(work ? "work-cli-consent" : "cli-consent")}/{ticket}");
        Assert.Equal(HttpStatusCode.NotFound, oldConsent.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsJsonAsync(path, new { approve = true, reviewedAccount = Guid.NewGuid() })).StatusCode);
        var consent = await Json(await browser.PostAsJsonAsync(path, new { approve = true, reviewedAccount = owner }));
        var grant = await browser.GetAsync(consent.GetProperty("redirect").GetString());
        Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);
        var callback = QueryHelpers.ParseQuery(grant.Headers.Location!.Query);
        Assert.Equal("fixture-state", callback["state"]);
        async Task<JsonElement> Exchange(Dictionary<string, string> data)
        {
            data["client_id"] = AgentOAuth.ClientId;
            return await Json(await cli.PostAsync("/connect/token", new FormUrlEncodedContent(data)));
        }
        var token = await Exchange(new() { ["grant_type"] = "authorization_code", ["redirect_uri"] = "http://localhost:51111/", ["code"] = callback["code"].ToString(), ["code_verifier"] = verifier });
        async Task AssertPermission(JsonElement grantToken)
        {
            cli.DefaultRequestHeaders.Authorization = new("Bearer", grantToken.GetProperty("access_token").GetString());
            var profile = await Json(await cli.GetAsync(work ? "/api/v1/agent/work/profile" : "/api/v1/agent/profile"));
            Assert.Equal(owner, profile.GetProperty("ownerId").GetGuid());
            Assert.Equal(HttpStatusCode.Forbidden, (await cli.GetAsync(work ? "/api/v1/agent/profile" : "/api/v1/agent/work/profile")).StatusCode);
        }
        await AssertPermission(token);
        await AssertPermission(await Exchange(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = token.GetProperty("refresh_token").GetString()! }));
    }

    [Fact]
    public async Task Codex_requires_manager_opt_in_and_fresh_repo_grants_without_a_gateway()
    {
        await using var h = new Harness(fixture.ConnectionString);
        await h.Seed();
        using var browser = await h.Login(h.Employee);
        using var cli = h.Client(false);
        await Authorize(browser, cli);
        using var manager = await h.Login(h.Manager);
        var path = $"/api/v1/organizations/{h.Company}/model-connection/codex-cli";
        var grant = h.Path + "/codex-cli-grant";
        var requestId = Guid.NewGuid();
        Task<HttpResponseMessage> Issue(int revision) => cli.PostAsJsonAsync(grant, new { expectedRecipientRevision = revision, requestId });
        async Task<HttpResponseMessage> Configure(HttpClient actor, bool enabled, string version)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(new { enabled }) };
            request.Headers.TryAddWithoutValidation("If-Match", version);
            return await actor.SendAsync(request);
        }

        var initial = await manager.GetAsync(path);
        Assert.False((await Json(initial)).GetProperty("enabled").GetBoolean());
        var initialVersion = initial.Headers.ETag!.ToString();
        Assert.Equal(HttpStatusCode.Forbidden, (await Configure(browser, true, initialVersion)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsJsonAsync(grant, new { expectedRecipientRevision = 1, requestId })).StatusCode);
        var blocked = await Issue(1);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("model_connection_disabled", await blocked.Content.ReadAsStringAsync());
        var before = await Json(await cli.GetAsync(h.Path + "/quiz-context"));
        Assert.False(before.TryGetProperty("cliModel", out var prior) && prior.ValueKind == JsonValueKind.Object);
        var enabled = await Configure(manager, true, initialVersion);
        Assert.True((await Json(enabled)).GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Configure(manager, false, initialVersion)).StatusCode);
        var both = await Json(await cli.GetAsync(h.Path + "/quiz-context"));
        Assert.True(both.GetProperty("model").GetProperty("enabled").GetBoolean());
        Assert.True(both.GetProperty("cliModel").GetProperty("enabled").GetBoolean());
        await using (var scope = h.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<CompanyModelConnection>()
                .Where(x => x.OrganizationId == h.Company).ExecuteDeleteAsync();
        var context = await Json(await cli.GetAsync(h.Path + "/quiz-context"));
        Assert.False(context.GetProperty("model").GetProperty("enabled").GetBoolean());
        var model = context.GetProperty("cliModel");
        var revision = model.GetProperty("recipientRevision").GetInt32();
        Assert.Equal("cli://codex", model.GetProperty("endpoint").GetString());
        Assert.Equal("Codex CLI", model.GetProperty("model").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await cli.GetAsync(h.Path + "/model-connection")).StatusCode);
        var result = await Issue(revision);
        Assert.Equal("no-store", result.Headers.CacheControl?.ToString());
        var value = await Json(result);
        Assert.Equal(h.Employee.Id, value.GetProperty("actorId").GetGuid());
        Assert.Equal(h.Company, value.GetProperty("organizationId").GetGuid());
        Assert.Equal(h.Project, value.GetProperty("projectId").GetGuid());
        Assert.Equal(h.Repository, value.GetProperty("repositoryId").GetGuid());
        Assert.Equal(requestId, value.GetProperty("requestId").GetGuid());
        Assert.Equal(revision, value.GetProperty("recipientRevision").GetInt32());
        Assert.InRange(value.GetProperty("dispatchBefore").GetDateTimeOffset(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddSeconds(31));
        Assert.False(value.TryGetProperty("apiKey", out _));
        h.Permissions.Expired = true;
        Assert.Equal(HttpStatusCode.Forbidden, (await Issue(revision)).StatusCode);
        h.Permissions.Expired = false;
        h.Permissions.Decision = ExternalRepositoryDecision.Denied;
        Assert.Equal(HttpStatusCode.Forbidden, (await Issue(revision)).StatusCode);
        h.Permissions.Decision = ExternalRepositoryDecision.Allowed;
        var disabled = await Configure(manager, false, enabled.Headers.ETag!.ToString());
        Assert.False((await Json(disabled)).GetProperty("enabled").GetBoolean());
        Assert.Contains("model_connection_disabled", await (await Issue(revision)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await Configure(manager, true, disabled.Headers.ETag!.ToString())).StatusCode);
        Assert.Contains("model_recipient_changed", await (await Issue(revision)).Content.ReadAsStringAsync());
    }

    [WindowsNativeFact]
    [Trait("Journey", "NativeAgentJourneyTests")]
    public async Task NativeAgentJourneyTests_Work_PKCE_callback_refresh_and_logout_use_real_loopback_sockets()
    {
        await using var h = new Harness(fixture.ConnectionString, native: true); await h.Seed(); using var browser = await h.Login(h.Employee);
        Assert.Equal("Development", h.Factory.Services.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>().EnvironmentName);
        Assert.Equal(browser.BaseAddress!.AbsoluteUri, h.Factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<OpenIddict.Server.OpenIddictServerOptions>>().Value.Issuer!.AbsoluteUri);
        using var discoveryClient = new HttpClient();
        var discovery = await discoveryClient.GetAsync(new Uri(browser.BaseAddress!, ".well-known/openid-configuration"));
        var configuration = await Json(discovery);
        Assert.Equal(browser.BaseAddress!.AbsoluteUri, configuration.GetProperty("issuer").GetString());
        var transport = new AgentConnection(async (uri, ct) =>
        {
            Assert.Contains("work%3Amodel%3Ainvoke", uri.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal("/connect/authorize", uri.AbsolutePath);
            Assert.Equal(browser.BaseAddress!.Authority, uri.Authority);
            var initial = await browser.GetAsync(uri, ct); Assert.True(initial.StatusCode == HttpStatusCode.Redirect, $"{initial.StatusCode}: {await initial.Content.ReadAsStringAsync(ct)}");
            var ticket = QueryHelpers.ParseQuery(initial.Headers.Location!.Query)["request"].ToString();
            var consent = await Json(await browser.PostAsJsonAsync($"/api/v1/auth/work-cli-consent/{ticket}", new { approve = true }, ct));
            var grant = await browser.GetAsync(consent.GetProperty("redirect").GetString(), ct); Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);
            using var callback = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            await callback.GetAsync(grant.Headers.Location!, ct);
        }, TimeSpan.FromSeconds(40), work: true);
        var connection = await transport.Login(browser.BaseAddress!.AbsoluteUri, true, default);
        Assert.True(connection.Work); Assert.Equal(h.Employee.Id, connection.OwnerId); Assert.Equal(h.Company, connection.OrganizationId);
        var refreshed = await transport.Refresh(connection, default); Assert.NotEqual(connection.RefreshToken, refreshed.RefreshToken);
        await transport.Logout(refreshed, default);
        using var cli = h.Client(false); cli.DefaultRequestHeaders.Authorization = new("Bearer", refreshed.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cli.GetAsync(h.Path + "/model-connection")).StatusCode);
    }

    [Fact]
    public async Task Remote_candidates_require_current_company_membership_assignment_and_unexpired_permission()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        Guid secondId;
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var second = RegisteredRepository.Register(h.Company, "API", "git@gitlab.com:example/api.git", DateTimeOffset.UtcNow); secondId = second.Id;
            var unassigned = RegisteredRepository.Register(h.Company, "Unassigned", "https://gitlab.com/example/unassigned", DateTimeOffset.UtcNow);
            var other = Organization.Create("Other company", DateTimeOffset.UtcNow);
            var sameRemote = RegisteredRepository.Register(other.Id, "Other repository", "https://gitlab.com/example/repository.git", DateTimeOffset.UtcNow);
            db.AddRange(second, unassigned, other, sameRemote,
                ProjectRepository.Link(h.Company, h.Project, second.Id), ProjectRepository.Link(h.Company, h.Project, unassigned.Id),
                RepositoryAssignment.Assign(h.Company, h.Project, second.Id, h.Employee.Id));
            await db.SaveChangesAsync();
        }
        using var browser = await h.Login(h.Employee); using var cli = h.Client(false); await Authorize(browser, cli);
        async Task<JsonElement[]> Candidates()
        {
            var response = await cli.GetAsync("/api/v1/agent/work/repositories");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            return (await Json(response)).EnumerateArray().ToArray();
        }
        var candidates = await Candidates(); Assert.Equal(2, candidates.Length);
        Assert.All(candidates, x => { Assert.Equal(h.Company, x.GetProperty("organizationId").GetGuid()); Assert.Equal(h.Project, x.GetProperty("projectId").GetGuid()); });
        Assert.Contains(candidates, x => x.GetProperty("repositoryId").GetGuid() == secondId);
        foreach (var decision in new[] { ExternalRepositoryDecision.Unknown, ExternalRepositoryDecision.Denied })
        {
            h.Permissions.Decision = decision; Assert.Empty(await Candidates());
            Assert.Equal(HttpStatusCode.Forbidden, (await cli.GetAsync(h.Path + "/quiz-context")).StatusCode);
        }
        h.Permissions.Decision = ExternalRepositoryDecision.Allowed; h.Permissions.Expired = true;
        Assert.Empty(await Candidates()); Assert.Equal(HttpStatusCode.Forbidden, (await cli.GetAsync(h.Path + "/quiz-context")).StatusCode);
        h.Permissions.Expired = false;
        await using (var scope = h.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<RepositoryAssignment>().Where(x => x.OwnerId == h.Employee.Id).ExecuteDeleteAsync();
        Assert.Empty(await Candidates()); Assert.Equal(HttpStatusCode.NotFound, (await cli.GetAsync(h.Path + "/quiz-context")).StatusCode);
    }

    [Fact]
    public async Task Work_grant_is_separate_refreshable_revocable_and_cookie_cannot_issue_credentials()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed(); using var browser = await h.Login(h.Employee); using var cli = h.Client(false);
        var tokens = await Authorize(browser, cli);
        var repositories = await cli.GetFromJsonAsync<JsonElement>("/api/v1/agent/work/repositories");
        Assert.Contains(repositories.EnumerateArray(), x => x.GetProperty("repositoryId").GetGuid() == h.Repository);
        var context = await cli.GetAsync(h.Path + "/quiz-context"); Assert.Equal(HttpStatusCode.OK, context.StatusCode);
        Assert.Equal("no-store", context.Headers.CacheControl?.ToString()); Assert.DoesNotContain(Key, await context.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync(h.Path + "/quiz-context")).StatusCode);
        h.Permissions.Decision = ExternalRepositoryDecision.Denied;
        Assert.Equal(HttpStatusCode.Forbidden, (await cli.GetAsync(h.Path + "/quiz-context")).StatusCode);
        h.Permissions.Decision = ExternalRepositoryDecision.Allowed;

        Assert.Equal(h.Company, (await cli.GetFromJsonAsync<JsonElement>("/api/v1/agent/work/profile")).GetProperty("organizationId").GetGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await cli.GetAsync("/api/v1/agent/concepts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsJsonAsync(h.Path + "/model-credential", new { expectedRecipientRevision = 1, requestId = Guid.NewGuid() })).StatusCode);
        var refreshed = await Json(await cli.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["client_id"] = AgentOAuth.ClientId, ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()! })));
        cli.DefaultRequestHeaders.Authorization = new("Bearer", refreshed.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.OK, (await cli.GetAsync(h.Path + "/model-connection")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cli.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = AgentOAuth.ClientId, ["token"] = refreshed.GetProperty("refresh_token").GetString()! }))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cli.GetAsync(h.Path + "/model-connection")).StatusCode);
    }

    [Fact]
    public async Task Each_issuance_checks_current_access_rotation_destination_and_disabled_state()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed(); using var browser = await h.Login(h.Employee); using var cli = h.Client(false); await Authorize(browser, cli);
        var metadata = await Json(await cli.GetAsync(h.Path + "/model-connection")); Assert.DoesNotContain(Key, metadata.GetRawText());
        async Task<HttpResponseMessage> Issue(int revision = 1) => await cli.PostAsJsonAsync(h.Path + "/model-credential", new { expectedRecipientRevision = revision, requestId = Guid.NewGuid() });
        var first = await Issue(); Assert.Equal("no-store", first.Headers.CacheControl?.ToString()); Assert.Equal(Key, (await Json(first)).GetProperty("apiKey").GetString());
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); var p = scope.ServiceProvider.GetRequiredService<ModelCredentialProtection>();
            await db.Set<CompanyModelConnection>().Where(x => x.OrganizationId == h.Company).ExecuteUpdateAsync(u => u.SetProperty(x => x.ProtectedKey, p.Protect(h.Company, "rotated-work-fixture")).SetProperty(x => x.CredentialRevision, 2));
        }
        Assert.Equal("rotated-work-fixture", (await Json(await Issue())).GetProperty("apiKey").GetString());
        h.Permissions.Decision = ExternalRepositoryDecision.Denied; Assert.Equal(HttpStatusCode.Forbidden, (await Issue()).StatusCode);
        h.Permissions.Decision = ExternalRepositoryDecision.Allowed;
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            await db.Set<CompanyModelConnection>().Where(x => x.OrganizationId == h.Company).ExecuteUpdateAsync(u => u.SetProperty(x => x.Model, "changed").SetProperty(x => x.RecipientRevision, 2));
        }
        var changed = await Issue(); Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode); Assert.Contains("model_recipient_changed", await changed.Content.ReadAsStringAsync()); Assert.DoesNotContain("rotated-work-fixture", await changed.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await Issue(2)).StatusCode);
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            await db.Set<CompanyModelConnection>().Where(x => x.OrganizationId == h.Company).ExecuteUpdateAsync(u => u.SetProperty(x => x.Enabled, false));
        }
        Assert.Equal(HttpStatusCode.Conflict, (await Issue(2)).StatusCode);
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            await db.Set<RepositoryAssignment>().Where(x => x.OwnerId == h.Employee.Id).ExecuteDeleteAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await Issue(2)).StatusCode); Assert.True(h.Permissions.Checks >= 7);
    }

    [Fact]
    public async Task Manager_has_no_repository_bypass_and_personal_tokens_cannot_call_work_routes()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed(); using var manager = await h.Login(h.Manager); using var cli = h.Client(false); await Authorize(manager, cli);
        Assert.Equal(HttpStatusCode.NotFound, (await cli.GetAsync(h.Path + "/model-connection")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cli.GetAsync(h.Path.Replace(h.Company.ToString(), Guid.NewGuid().ToString()) + "/model-connection")).StatusCode);
        using var personal = h.Client(); await Csrf(personal);
        Assert.Equal(HttpStatusCode.Created, (await personal.PostAsJsonAsync("/api/v1/auth/register", new { email = $"personal-{Guid.NewGuid():N}@example.test", Password, displayName = "Personal" })).StatusCode); await Csrf(personal);
        using var personalCli = h.Client(false); await Authorize(personal, personalCli, false);
        Assert.Equal(HttpStatusCode.Forbidden, (await personalCli.GetAsync(h.Path + "/model-connection")).StatusCode);
        var wrong = await personal.GetAsync(Authorization(string.Join(' ', AgentOAuth.WorkScopes), new string('a', 43)));
        var ticket = QueryHelpers.ParseQuery(wrong.Headers.Location!.Query)["request"].ToString();
        Assert.Equal(HttpStatusCode.Forbidden, (await personal.PostAsJsonAsync($"/api/v1/auth/work-cli-consent/{ticket}", new { approve = true })).StatusCode);
        var mixed = await manager.GetAsync(Authorization(string.Join(' ', AgentOAuth.WorkScopes) + " concepts:read", new string('a', 43)));
        Assert.Equal(HttpStatusCode.Redirect, mixed.StatusCode); Assert.Contains("error=invalid_request", mixed.Headers.Location!.ToString());
    }
}

public sealed class WindowsNativeFactAttribute : FactAttribute
{
    public WindowsNativeFactAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Native Windows callback journey runs in the Windows agent job."; }
}
