using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Host.GitLab;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class GitLabIntegrationTests(PostgreSqlFixture fixture)
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Provider : HttpMessageHandler
    {
        public readonly ConcurrentDictionary<long, string> Emails = new();
        public long NextUser = 101;
        public bool Member = true, Download = true, Active = true, Outage, RevokeFails, BadRefresh, Malformed;
        public long ProjectId = 4321;
        public int GraphCalls, RefreshCalls, TokenCalls;
        private static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = JsonContent.Create(value) };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Assert.Equal("gitlab.com", r.RequestUri!.Host); Assert.Equal("https", r.RequestUri.Scheme);
            var path = r.RequestUri.AbsolutePath;
            if (Outage) return Json(new { error = "unavailable" }, HttpStatusCode.ServiceUnavailable);
            if (path == "/oauth/token")
            {
                var form = QueryHelpers.ParseQuery(await r.Content!.ReadAsStringAsync(ct));
                Assert.Equal("fixture-client", form["client_id"]);
                Assert.Equal("fixture-secret", form["client_secret"]);
                var refresh = form["grant_type"] == "refresh_token";
                if (refresh) { Interlocked.Increment(ref RefreshCalls); if (BadRefresh) return Json(new { error = "invalid_grant" }, HttpStatusCode.BadRequest); }
                else Assert.True(form["code_verifier"].ToString().Length >= 43);
                var id = refresh ? long.Parse(form["refresh_token"].ToString().Split('-')[1]) : NextUser;
                var generation = Interlocked.Increment(ref TokenCalls);
                return Json(new { access_token = $"access-{id}-{generation}", refresh_token = $"refresh-{id}-{generation}", token_type = "Bearer", scope = "read_api", expires_in = 7200 });
            }
            if (path == "/oauth/revoke") return Json(new { }, RevokeFails ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);
            Assert.Equal("Bearer", r.Headers.Authorization?.Scheme);
            var user = long.Parse(r.Headers.Authorization!.Parameter!.Split('-')[1]);
            if (path == "/api/v4/user") return Json(new { id = user, username = $"employee{user}", state = Active ? "active" : "blocked", locked = !Active });
            if (path == "/api/v4/user/emails") return Json(new[] { new { email = Emails.GetValueOrDefault(user, "other@example.test"), confirmed_at = "2026-12-01T00:00:00Z" } });
            if (path == "/api/graphql")
            {
                Interlocked.Increment(ref GraphCalls);
                if (Malformed) return Json(new { errors = new[] { new { message = "partial response" } }, data = new { } });
                var body = await r.Content!.ReadFromJsonAsync<JsonElement>(ct);
                Assert.Equal("gavriki/sensei-integration-demo", body.GetProperty("variables").GetProperty("path").GetString());
                return Json(new { data = new { currentUser = new { id = $"gid://gitlab/User/{user}", active = Active }, project = new { id = $"gid://gitlab/Project/{ProjectId}", userPermissions = new { downloadCode = Download } } } });
            }
            if (path == $"/api/v4/projects/{ProjectId}") return Json(new { http_url_to_repo = "https://gitlab.com/gavriki/sensei-integration-demo.git", ssh_url_to_repo = "git@gitlab.com:gavriki/sensei-integration-demo.git" });
            Assert.Equal($"/api/v4/projects/{ProjectId}/members/all/{user}", path);
            // The effective-membership endpoint is used for both direct and inherited/group access.
            return Member ? Json(new { id = user, state = "active", expires_at = (string?)null }) : Json(new { message = "404" }, HttpStatusCode.NotFound);
        }
    }
    private sealed class Factory(string connection, Clock clock, Provider remote) : SenseiWebApplicationFactory(connection, false)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["GitLab:PublicOrigin"] = "https://localhost" }));
            builder.ConfigureTestServices(s =>
            {
                s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock);
                s.AddHttpClient<GitLabApi>().ConfigurePrimaryHttpMessageHandler(() => remote);
            });
        }
    }
    private sealed class Harness : IAsyncDisposable
    {
        public readonly Clock Clock = new(); public readonly Provider Remote = new(); public readonly Factory Factory;
        public Guid Company; public UserAccount[] Users = []; public Guid Repository;
        private const string Password = "GitLab-Test-Password1!";
        public Harness(string connection) => Factory = new(connection, Clock, Remote);
        public async Task Seed()
        {
            await using var scope = Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            var company = Organization.Create("GitLab fixture", Clock.Now); db.Add(company); Company = company.Id;
            Users = Enumerable.Range(0, 3).Select(i => UserAccount.CreateWork(Company, $"gitlab-{Guid.NewGuid():N}@example.test", $"Employee {i}", "en", "en", "UTC", Clock.Now)).ToArray();
            db.AddRange(Users); await db.SaveChangesAsync();
            foreach (var account in Users) Assert.True((await users.CreateAsync(new LoginAccount { Id = account.Id, Email = account.Email, UserName = account.Email, EmailConfirmed = true }, Password)).Succeeded);
            db.Add(OrganizationManager.Assign(Company, Users[0].Id));
            var repository = RegisteredRepository.Register(Company, "GitLab demo", "git@gitlab.com:gavriki/sensei-integration-demo.git", Clock.Now); db.Add(repository); Repository = repository.Id;
            await db.SaveChangesAsync();
        }
        public string Base => $"/api/v1/organizations/{Company}/gitlab";
        public async Task<HttpClient> Login(int index)
        {
            var c = Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
            await Csrf(c); await Good(await c.PostAsJsonAsync("/api/v1/auth/login", new { Users[index].Email, Password })); await Csrf(c); return c;
        }
        public async Task Configure(HttpClient manager)
        {
            var settings = await manager.GetFromJsonAsync<JsonElement>(Base + "/configuration");
            using var request = new HttpRequestMessage(HttpMethod.Put, Base + "/configuration") { Content = JsonContent.Create(new { enabled = true, clientId = "fixture-client", clientSecret = "fixture-secret" }) };
            request.Headers.IfMatch.Add(new EntityTagHeaderValue('"' + settings.GetProperty("versionToken").GetString() + '"'));
            await Good(await manager.SendAsync(request));
        }
        public async Task<string> Start(HttpClient employee)
        {
            var r = await employee.PostAsJsonAsync(Base + "/start", new { }); await Good(r);
            var redirect = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirect").GetString()!;
            var query = QueryHelpers.ParseQuery(new Uri(redirect).Query);
            Assert.Equal("read_api", query["scope"]); Assert.Equal("S256", query["code_challenge_method"]);
            return query["state"].ToString();
        }
        public async Task<string> Connect(HttpClient employee, int index, long gitlabId = 101, bool match = true)
        {
            Remote.NextUser = gitlabId; Remote.Emails[gitlabId] = match ? Users[index].Email : "different@example.test";
            var state = await Start(employee); var response = await employee.GetAsync(Base + $"/callback?state={state}&code=fixture-code");
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode); return response.Headers.Location!.OriginalString;
        }
        public async Task<ExternalRepositoryDecision> Permission(bool force = false)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            return force ? await scope.ServiceProvider.GetRequiredService<GitLabService>().Permission(Company, Users[1].Id, Repository, true, default) :
                await scope.ServiceProvider.GetRequiredService<IExternalRepositoryPermissions>().ReadAsync(Company, Users[1].Id, Repository, default);
        }
        public async Task<T[]> Rows<T>() where T : class
        { await using var scope = Factory.Services.CreateAsyncScope(); return await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<T>().AsNoTracking().ToArrayAsync(); }
        public async Task<ExternalRepositoryPermission> Inspect()
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IExternalRepositoryPermissions>().InspectAsync(Company, Users[1].Id, Repository, default);
        }
        public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
    }
    private static async Task Csrf(HttpClient c)
    { var r = await c.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); c.DefaultRequestHeaders.Remove("X-CSRF-Token"); c.DefaultRequestHeaders.Add("X-CSRF-Token", r.GetProperty("token").GetString()); }
    private static async Task Good(HttpResponseMessage r) => Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync()}");

    [Fact]
    public async Task OAuth_is_owner_bound_single_use_and_does_not_transfer_a_conflicting_identity()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        using var manager = await h.Login(0); using var employee = await h.Login(1); using var other = await h.Login(2); await h.Configure(manager);
        var state = await h.Start(employee);
        var wrong = await other.GetAsync(h.Base + $"/callback?state={state}&code=fixture");
        Assert.Contains("callback_invalid", wrong.Headers.Location!.OriginalString); Assert.Equal(0, h.Remote.TokenCalls);
        h.Remote.Emails[101] = h.Users[1].Email;
        var success = await employee.GetAsync(h.Base + $"/callback?state={state}&code=fixture"); Assert.Contains("connected", success.Headers.Location!.OriginalString);
        var replay = await employee.GetAsync(h.Base + $"/callback?state={state}&code=fixture"); Assert.Contains("callback_invalid", replay.Headers.Location!.OriginalString); Assert.Equal(1, h.Remote.TokenCalls);
        Assert.Contains("identity_conflict", await h.Connect(other, 2));
        var row = (await h.Rows<GitLabConnection>()).Single(x => x.OwnerId == h.Users[1].Id);
        Assert.Equal(101, row.ProviderUserId); Assert.DoesNotContain("access-", row.ProtectedTokens);
        Assert.Equal("Connected", row.State);
        Assert.DoesNotContain("fixture-secret", await (await manager.GetAsync(h.Base + "/configuration")).Content.ReadAsStringAsync());
    }
    [Fact]
    public async Task Unmatched_email_requires_audited_manager_review_and_cannot_grant_acl()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        using var manager = await h.Login(0); using var employee = await h.Login(1); await h.Configure(manager);
        Assert.Contains("pending_review", await h.Connect(employee, 1, match: false)); Assert.Equal(ExternalRepositoryDecision.Unknown, await h.Permission());
        var pending = await manager.GetFromJsonAsync<JsonElement[]>(h.Base + "/pending"); var row = Assert.Single(pending!);
        var review = new { approve = true, reason = "Checked OAuth owner with employee", version = row.GetProperty("version").GetInt32() };
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync(h.Base + $"/pending/{h.Users[1].Id}", review)).StatusCode);
        await Good(await manager.PostAsJsonAsync(h.Base + $"/pending/{h.Users[1].Id}", review));
        h.Remote.Member = false; Assert.Equal(ExternalRepositoryDecision.Denied, await h.Permission());
        Assert.Contains(await h.Rows<AdminAuditEntry>(), x => x.Action == "GitLabMappingApproved" && x.ActorId == h.Users[0].Id && x.Details.Contains("Checked OAuth owner"));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await manager.PostAsJsonAsync(h.Base + $"/pending/{h.Users[1].Id}", review)).StatusCode);
    }
    [Fact]
    public async Task Five_minute_grants_survive_brief_outages_but_never_extend_and_public_read_needs_membership()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        using var manager = await h.Login(0); using var employee = await h.Login(1); await h.Configure(manager); await h.Connect(employee, 1);
        Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission()); var calls = h.Remote.GraphCalls;
        h.Remote.Outage = true; h.Clock.Now += TimeSpan.FromMinutes(4); Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission()); Assert.Equal(calls, h.Remote.GraphCalls);
        h.Clock.Now += TimeSpan.FromMinutes(1); Assert.Equal(ExternalRepositoryDecision.Unknown, await h.Permission());
        h.Remote.Outage = false; h.Remote.Member = false; Assert.Equal(ExternalRepositoryDecision.Denied, await h.Permission(true));
        h.Remote.Member = true; Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission(true));
        h.Remote.Download = false; Assert.Equal(ExternalRepositoryDecision.Denied, await h.Permission(true)); Assert.Equal(ExternalRepositoryDecision.Denied, await h.Permission());
        h.Remote.Download = true; h.Remote.Malformed = true; Assert.Equal(ExternalRepositoryDecision.Unknown, await h.Permission(true));
    }
    [Fact]
    public async Task Roster_verification_rejects_expired_disconnected_and_changed_configuration_without_provider_calls()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        using var manager = await h.Login(0); using var employee = await h.Login(1);
        Assert.Equal("provider_not_configured", (await h.Inspect()).Reason);
        await h.Configure(manager); Assert.Equal("connection_required", (await h.Inspect()).Reason);
        await h.Connect(employee, 1); Assert.Equal("verification_required", (await h.Inspect()).Reason);
        Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission()); var calls = h.Remote.GraphCalls;
        var verified = await h.Inspect(); Assert.Equal(ExternalRepositoryDecision.Allowed, verified.Decision);
        Assert.NotNull(verified.ExpiresAt);
        // PostgreSQL stores microseconds; DateTimeOffset also carries sub-microsecond ticks.
        Assert.InRange((h.Clock.Now.AddMinutes(5) - verified.ExpiresAt.Value).Duration(), TimeSpan.Zero, TimeSpan.FromTicks(9));
        h.Clock.Now += TimeSpan.FromMinutes(5);
        var expired = await h.Inspect(); Assert.Equal(ExternalRepositoryDecision.Unknown, expired.Decision); Assert.Equal("verification_expired", expired.Reason);
        Assert.Equal(calls, h.Remote.GraphCalls);
        Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission());
        await h.Configure(manager); Assert.Equal("connection_required", (await h.Inspect()).Reason);
        await h.Connect(employee, 1);
        Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission());
        await Good(await employee.DeleteAsync(h.Base + "/connection"));
        Assert.Equal("Allowed", (await h.Rows<GitLabPermission>()).Single(x => x.OwnerId == h.Users[1].Id).Decision);
        var disconnected = await h.Inspect(); Assert.Equal(ExternalRepositoryDecision.Unknown, disconnected.Decision); Assert.Null(disconnected.ExpiresAt);
        await h.Connect(employee, 1); Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission());
        var settings = await manager.GetFromJsonAsync<JsonElement>(h.Base + "/configuration");
        using var disable = new HttpRequestMessage(HttpMethod.Put, h.Base + "/configuration") { Content = JsonContent.Create(new { enabled = false, clientId = "fixture-client", clientSecret = (string?)null }) };
        disable.Headers.IfMatch.Add(new EntityTagHeaderValue('"' + settings.GetProperty("versionToken").GetString() + '"'));
        await Good(await manager.SendAsync(disable)); Assert.Equal("provider_not_configured", (await h.Inspect()).Reason);
        Assert.Equal("Allowed", (await h.Rows<GitLabPermission>()).Single(x => x.OwnerId == h.Users[1].Id).Decision);
    }

    [Fact]
    public async Task Refresh_rotation_is_serialized_across_scopes_and_revocation_or_local_disconnect_invalidates_grants()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        using var manager = await h.Login(0); using var employee = await h.Login(1); await h.Configure(manager); await h.Connect(employee, 1);
        h.Clock.Now += TimeSpan.FromHours(3);
        var checks = await Task.WhenAll(h.Permission(), h.Permission()); Assert.All(checks, x => Assert.Equal(ExternalRepositoryDecision.Allowed, x)); Assert.Equal(1, h.Remote.RefreshCalls);
        h.Remote.BadRefresh = true; h.Clock.Now += TimeSpan.FromHours(3); Assert.Equal(ExternalRepositoryDecision.Unknown, await h.Permission());
        var reconnect = await employee.GetFromJsonAsync<GitLabConnectionView>(h.Base + "/connection"); Assert.Equal("ReconnectRequired", reconnect!.State);
        h.Remote.BadRefresh = false; await h.Connect(employee, 1); Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission());
        h.Remote.RevokeFails = true; await Good(await employee.DeleteAsync(h.Base + "/connection")); Assert.Equal(ExternalRepositoryDecision.Unknown, await h.Permission());
        Assert.Equal("", (await h.Rows<GitLabConnection>()).Single(x => x.OwnerId == h.Users[1].Id).ProtectedTokens);
    }
    [Fact]
    public async Task Company_scope_and_configuration_changes_cannot_reuse_other_credentials_or_pinned_project_ids()
    {
        await using var a = new Harness(fixture.ConnectionString); await a.Seed(); await using var b = new Harness(fixture.ConnectionString); await b.Seed();
        using var manager = await a.Login(0); using var employee = await a.Login(1); await a.Configure(manager); await a.Connect(employee, 1);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(b.Base + "/connection")).StatusCode);
        Assert.Equal(ExternalRepositoryDecision.Allowed, await a.Permission()); a.Remote.ProjectId++;
        Assert.Equal(ExternalRepositoryDecision.Denied, await a.Permission(true));
        await a.Configure(manager); Assert.Equal(ExternalRepositoryDecision.Unknown, await a.Permission());
        Assert.Equal(ExternalRepositoryDecision.Unknown, await b.Permission());
        Assert.Equal(0, b.Remote.GraphCalls);
    }
    [Theory]
    [InlineData("git@gitlab.com:gavriki/sensei-integration-demo.git", "gavriki/sensei-integration-demo")]
    [InlineData("https://gitlab.com/gavriki/sensei-integration-demo", "gavriki/sensei-integration-demo")]
    [InlineData("ssh://git@gitlab.com/gavriki/sensei-integration-demo.git", "gavriki/sensei-integration-demo")]
    [InlineData("https://gitlab.com.evil.test/gavriki/demo", null)]
    [InlineData("https://gitlab.com/gavriki/demo?token=secret", null)]
    [InlineData("https://gitlab.com:444/gavriki/demo", null)]
    [InlineData("git@gitlab.com:gavriki/../demo", null)]
    public void Repository_identity_never_creates_an_arbitrary_fetch_target(string remote, string? expected) => Assert.Equal(expected, GitLabApi.RepositoryPath(remote));

    [Fact]
    public async Task Project_transaction_rollback_cannot_roll_back_rotated_tokens_and_local_role_removal_is_immediate()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        using var manager = await h.Login(0); using var employee = await h.Login(1); await h.Configure(manager); await h.Connect(employee, 1);
        ProjectView project;
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOrganizationService>();
            project = await service.CreateProject(h.Users[0].Id, h.Company, "GitLab project", "", default);
            project = await service.AssignMember(h.Users[0].Id, h.Company, project.Id, h.Users[1].Id, ProjectRole.Developer, project.Version, default);
            project = await service.LinkRepository(h.Users[0].Id, h.Company, project.Id, h.Repository, true, project.Version, default);
            h.Clock.Now += TimeSpan.FromHours(3);
            await Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<TransactionRunner>().RunAsync<int>(async () =>
            {
                await service.AssignRepository(h.Users[0].Id, h.Company, project.Id, h.Repository, h.Users[1].Id, true, project.Version, default);
                throw new InvalidOperationException("Simulated later project mutation failure");
            }, default));
        }
        Assert.Equal(1, h.Remote.RefreshCalls); Assert.Equal(ExternalRepositoryDecision.Allowed, await h.Permission()); Assert.Equal(1, h.Remote.RefreshCalls);
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOrganizationService>();
            project = await service.AssignRepository(h.Users[0].Id, h.Company, project.Id, h.Repository, h.Users[1].Id, true, project.Version, default);
            Assert.Equal(h.Repository, (await service.Repository(h.Users[1].Id, h.Company, project.Id, h.Repository, default)).Id);
            var calls = h.Remote.GraphCalls;
            project = await service.AssignMember(h.Users[0].Id, h.Company, project.Id, h.Users[1].Id, ProjectRole.Observer, project.Version, default);
            await Assert.ThrowsAsync<Sensei.BuildingBlocks.Application.ResourceNotFoundException>(() => service.Repository(h.Users[1].Id, h.Company, project.Id, h.Repository, default));
            Assert.Equal(calls, h.Remote.GraphCalls);
        }
    }

    [Fact]
    public async Task Disconnect_invalidates_an_outstanding_callback_and_configuration_requires_company_authority()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        using var manager = await h.Login(0); using var employee = await h.Login(1); await h.Configure(manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync(h.Base + "/configuration")).StatusCode);
        var state = await h.Start(employee); var disconnected = await employee.DeleteAsync(h.Base + "/connection"); await Good(disconnected);
        Assert.False((await disconnected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("providerRevocationConfirmed").GetBoolean());
        var callback = await employee.GetAsync(h.Base + $"/callback?state={state}&code=fixture");
        Assert.Contains("callback_invalid", callback.Headers.Location!.OriginalString); Assert.Equal(0, h.Remote.TokenCalls);
    }
}
