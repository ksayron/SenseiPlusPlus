using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.AccountLinks;
using Sensei.Host.Administration;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Evidence.Application;
using Sensei.Modules.Organizations.Domain;
using Sensei.Modules.Organizations.Application;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed partial class AccountLinkIntegrationTests(PostgreSqlFixture fixture)
{
    private const string Password = "Account-Link-Test-Password1!";
    private sealed class Permissions : IExternalRepositoryPermissions
    {
        public Task<ExternalRepositoryDecision> ReadAsync(Guid o, Guid u, Guid r, CancellationToken ct) => Task.FromResult(ExternalRepositoryDecision.Allowed);
        public Task<ExternalRepositoryPermission> InspectAsync(Guid o, Guid u, Guid r, CancellationToken ct) => Task.FromResult(new ExternalRepositoryPermission(ExternalRepositoryDecision.Allowed, "Test", "Fixture", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5)));
    }
    private sealed class LinkFactory(string connection) : SenseiWebApplicationFactory(connection, testOwners: false)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        { base.ConfigureWebHost(builder); builder.ConfigureTestServices(s => { s.RemoveAll<IExternalRepositoryPermissions>(); s.AddSingleton<IExternalRepositoryPermissions, Permissions>(); }); }
    }
    private sealed class Harness : IAsyncDisposable
    {
        public readonly SenseiWebApplicationFactory Factory;
        public Guid Company, Manager, Work, Personal, OtherPersonal, Concept, OtherConcept;
        public HttpClient PersonalClient = null!, WorkClient = null!, ManagerClient = null!, OtherClient = null!, Native = null!;
        public Harness(string connection) => Factory = new LinkFactory(connection);
        public HttpClient Client() => Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        public async Task Init()
        {
            Native = Client();
            PersonalClient = await Register(); Personal = (await Get(PersonalClient, "/api/v1/auth/me")).GetProperty("id").GetGuid();
            OtherClient = await Register(); OtherPersonal = (await Get(OtherClient, "/api/v1/auth/me")).GetProperty("id").GetGuid();
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            var company = Organization.Create("Link integration", DateTimeOffset.UtcNow); db.Add(company); Company = company.Id;
            async Task<UserAccount> Employee(string name)
            {
                var p = UserAccount.CreateWork(Company, $"link-{Guid.NewGuid():N}@example.test", name, "en", "en", "UTC", DateTimeOffset.UtcNow); db.Add(p);
                Assert.True((await users.CreateAsync(new LoginAccount { Id = p.Id, UserName = p.Email, Email = p.Email }, Password)).Succeeded); return p;
            }
            var manager = await Employee("Company manager"); var work = await Employee("Work developer"); Manager = manager.Id; Work = work.Id;
            db.Add(OrganizationManager.Assign(Company, Manager));
            // Use an existing active public concept where available; tests can run against an empty database too.
            var concepts = await db.Set<Concept>().Where(x => x.IsActive).Take(2).ToArrayAsync();
            if (concepts.Length < 2)
            {
                var first = ConceptFactory("Link concept"); var second = ConceptFactory("Other link concept"); db.Add(first); db.Add(second); concepts = [first, second];
            }
            Concept = concepts[0].Id; OtherConcept = concepts[1].Id;
            await db.SaveChangesAsync(); ManagerClient = await Login(manager.Email); WorkClient = await Login(work.Email);
        }
        private static Concept ConceptFactory(string name) => Sensei.Modules.Learning.Domain.Concept.Create("link-" + Guid.NewGuid().ToString("N"), name, "A public technical concept.", "en", ConceptDifficulty.Beginner, DateTimeOffset.UtcNow);
        private async Task<HttpClient> Register()
        {
            var c = Client(); await Csrf(c);
            await Ok(await c.PostAsJsonAsync("/api/v1/auth/register", new { email = $"personal-{Guid.NewGuid():N}@example.test", Password, displayName = "Personal developer" }));
            await Csrf(c); return c;
        }
        private async Task<HttpClient> Login(string email)
        { var c = Client(); await Csrf(c); await Ok(await c.PostAsJsonAsync("/api/v1/auth/login", new { email, Password })); await Csrf(c); return c; }
        public async Task Enable()
        {
            var path = $"/api/v1/organizations/{Company}/knowledge-transfer-policy";
            var policy = await Get(ManagerClient, path);
            using var change = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(new { enabled = true }) };
            change.Headers.TryAddWithoutValidation("If-Match", '"' + policy.GetProperty("versionToken").GetString() + '"');
            await Ok(await ManagerClient.SendAsync(change));
        }
        public async Task<JsonElement> Link()
        {
            var start = await Json(await PersonalClient.PostAsync("/api/v1/auth/account-link/requests", null));
            var claimed = await Json(await WorkClient.PostAsJsonAsync("/api/v1/auth/account-link/claim", new { code = start.GetProperty("code").GetString() }));
            using var confirm = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/auth/account-link/requests/{start.GetProperty("id").GetGuid()}/confirm");
            confirm.Headers.TryAddWithoutValidation("If-Match", '"' + claimed.GetProperty("versionToken").GetString() + '"');
            return await Json(await PersonalClient.SendAsync(confirm));
        }
        public async Task<(Guid Authorization, string Token, WorkKnowledgeSnapshot Snapshot)> Authorize(Guid? review = null, Guid[]? concepts = null)
        {
            var request = await Native.PostAsJsonAsync("/connect/work-knowledge/request", new WorkKnowledgeRequest(review ?? Guid.NewGuid(), concepts ?? [Concept], "Fixture review model"));
            var connection = await Read<WorkKnowledgeConnection>(request);
            await Ok(await PersonalClient.PostAsJsonAsync($"/api/v1/work-knowledge/requests/{connection.Id}", new { approve = true }));
            var access = await Read<WorkKnowledgeAccess>(await Native.PostAsJsonAsync("/connect/work-knowledge/poll", new WorkKnowledgePoll(connection.Id, connection.PollSecret)));
            var snapshot = await Snapshot(access.Capability!);
            return (connection.Id, access.Capability!, snapshot);
        }
        public async Task<WorkKnowledgeSnapshot> Snapshot(string token, bool refresh = false)
        { using var c = Client(); c.DefaultRequestHeaders.Authorization = new("Bearer", token); return await Read<WorkKnowledgeSnapshot>(refresh ? await c.PostAsync("/api/v1/agent/work-knowledge/snapshot/refresh", null) : await c.GetAsync("/api/v1/agent/work-knowledge/snapshot")); }
        public async Task<HttpResponseMessage> Stage(string token, WorkKnowledgeReport report)
        { using var c = Client(); c.DefaultRequestHeaders.Authorization = new("Bearer", token); return await c.PostAsJsonAsync("/api/v1/agent/work-knowledge/reports", report); }
        public Task<HttpResponseMessage> Apply(WorkKnowledgeReport report) => PersonalClient.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{report.Id}/apply", new { digest = WorkKnowledgeContract.Digest(report) });
        public async Task<double?> Value()
        {
            var items = (await Get(PersonalClient, "/api/v1/work-knowledge/values")).GetProperty("items");
            return items.GetArrayLength() == 0 || items[0].GetProperty("value").ValueKind == JsonValueKind.Null ? null : items[0].GetProperty("value").GetDouble();
        }
        public async ValueTask DisposeAsync()
        { PersonalClient?.Dispose(); WorkClient?.Dispose(); ManagerClient?.Dispose(); OtherClient?.Dispose(); Native?.Dispose(); await Factory.DisposeAsync(); }
    }
    private static WorkKnowledgeReport Report(WorkKnowledgeSnapshot snapshot, double value, Guid? family = null, Guid? replaces = null, int revision = 1) =>
        new(Guid.NewGuid(), 1, snapshot.ReviewId, snapshot.Id, family ?? Guid.NewGuid(), revision, "Fixture evaluator", "work-knowledge-agent-v1", DateTimeOffset.UtcNow,
            snapshot.Concepts.Select(x => new WorkConceptUpdate(x.ConceptId, x.Version, x.Value, value, "Changed", "Basic propagation is understood; lifetime handling needs clarification.", "HintUsed", false)).ToArray(), replaces);
    private static async Task Csrf(HttpClient c)
    { var token = await c.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); c.DefaultRequestHeaders.Remove("X-CSRF-Token"); c.DefaultRequestHeaders.Add("X-CSRF-Token", token.GetProperty("token").GetString()); }
    private static async Task Ok(HttpResponseMessage r) => Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
    private static async Task<T> Read<T>(HttpResponseMessage r) { await Ok(r); return (await r.Content.ReadFromJsonAsync<T>())!; }
    private static async Task<JsonElement> Json(HttpResponseMessage r) => await Read<JsonElement>(r);
    private static Task<JsonElement> Get(HttpClient c, string path) => GetCore(c, path);
    private static async Task<JsonElement> GetCore(HttpClient c, string path) => await Json(await c.GetAsync(path));

    [Fact]
    public async Task Linking_requires_both_owners_and_enforces_one_active_pair_under_race()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init();
        var request = await Json(await h.PersonalClient.PostAsync("/api/v1/auth/account-link/requests", null));
        var id = request.GetProperty("id").GetGuid(); var code = request.GetProperty("code").GetString();
        Assert.Equal(HttpStatusCode.BadRequest, (await h.OtherClient.PostAsJsonAsync("/api/v1/auth/account-link/claim", new { code })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await h.OtherClient.GetAsync($"/api/v1/auth/account-link/requests/{id}")).StatusCode);
        var candidate = await Json(await h.WorkClient.PostAsJsonAsync("/api/v1/auth/account-link/claim", new { code }));
        async Task<HttpResponseMessage> Confirm()
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/auth/account-link/requests/{id}/confirm");
            message.Headers.TryAddWithoutValidation("If-Match", '"' + candidate.GetProperty("versionToken").GetString() + '"'); return await h.PersonalClient.SendAsync(message);
        }
        var results = await Task.WhenAll(Confirm(), Confirm()); Assert.Single(results, x => x.IsSuccessStatusCode);
        Assert.Single(results, x => x.StatusCode == HttpStatusCode.PreconditionFailed);
        Assert.Equal(HttpStatusCode.Conflict, (await h.WorkClient.PostAsync("/api/v1/auth/account-link/requests", null)).StatusCode);
        await using var scope = h.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.Single(await db.Set<PersonalWorkLink>().Where(x => x.PersonalId == h.Personal && x.Active).ToArrayAsync());
    }

    [Fact]
    public async Task Private_report_applies_exact_values_once_and_cannot_expose_personal_history_to_work()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var auth = await h.Authorize(); Assert.Single(auth.Snapshot.Concepts); Assert.Null(auth.Snapshot.Concepts[0].Value);
        var serializedSnapshot = JsonSerializer.Serialize(auth.Snapshot);
        Assert.DoesNotContain("email", serializedSnapshot, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("history", serializedSnapshot, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.WorkClient.GetAsync("/api/v1/work-knowledge/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.PersonalClient.GetAsync("/api/v1/agent/work-knowledge/snapshot")).StatusCode);
        var report = Report(auth.Snapshot, .62); await Ok(await h.Stage(auth.Token, report)); Assert.Null(await h.Value());
        Assert.Equal(HttpStatusCode.NotFound, (await h.OtherClient.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{report.Id}/apply", new { digest = WorkKnowledgeContract.Digest(report) })).StatusCode);
        await Ok(await h.Apply(report)); await Ok(await h.Apply(report)); Assert.Equal(.62, await h.Value());
        await Ok(await h.Stage(auth.Token, report));
        var history = await Get(h.PersonalClient, "/api/v1/work-knowledge/reports"); Assert.Single(history.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.Conflict, (await h.Stage(auth.Token, report with { Concepts = [report.Concepts[0] with { NewValue = .9 }] })).StatusCode);
        using var native = h.Client(); native.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/v1/profile")).StatusCode);
    }

    [Fact]
    public async Task Stale_snapshot_rejects_atomic_update_and_same_agent_can_refresh_for_a_decrease()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var first = await h.Authorize(); var second = await h.Authorize();
        var a = Report(first.Snapshot, .75); var b = Report(second.Snapshot, .5);
        await Ok(await h.Stage(first.Token, a)); await Ok(await h.Stage(second.Token, b)); await Ok(await h.Apply(a));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await h.Apply(b)).StatusCode); Assert.Equal(.75, await h.Value());
        var snapshot = await h.Snapshot(second.Token, refresh: true); Assert.Equal(.75, snapshot.Concepts[0].Value);
        var revised = Report(snapshot, .5, b.FamilyId); await Ok(await h.Stage(second.Token, revised)); await Ok(await h.Apply(revised));
        Assert.Equal(.5, await h.Value());
    }

    [Fact]
    public async Task Policy_owner_consent_and_unlink_revoke_access_but_preserve_saved_values()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); var link = await h.Link();
        var policy = await Get(h.ManagerClient, $"/api/v1/organizations/{h.Company}/knowledge-transfer-policy"); Assert.False(policy.GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await h.WorkClient.GetAsync($"/api/v1/organizations/{h.Company}/knowledge-transfer-policy")).StatusCode);
        var pending = await Read<WorkKnowledgeConnection>(await h.Native.PostAsJsonAsync("/connect/work-knowledge/request", new WorkKnowledgeRequest(Guid.NewGuid(), [h.Concept], "Fixture")));
        Assert.Equal(HttpStatusCode.Forbidden, (await h.PersonalClient.PostAsJsonAsync($"/api/v1/work-knowledge/requests/{pending.Id}", new { approve = true })).StatusCode);
        await h.Enable(); var auth = await h.Authorize(); var report = Report(auth.Snapshot, .4); await Ok(await h.Stage(auth.Token, report)); await Ok(await h.Apply(report));
        // Work is temporarily restricted. Personal can still unlink independently.
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        { var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); db.Add(new AccountAccess { OwnerId = h.Work, Suspended = true }); await db.SaveChangesAsync(); }
        var current = await Get(h.PersonalClient, "/api/v1/auth/account-link"); Assert.Equal(link.GetProperty("id").GetGuid(), current.GetProperty("id").GetGuid());
        using var unlink = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/auth/account-link/" + current.GetProperty("id").GetGuid());
        unlink.Headers.TryAddWithoutValidation("If-Match", '"' + HttpContract.VersionToken(current.GetProperty("version").GetInt32()) + '"');
        await Ok(await h.PersonalClient.SendAsync(unlink));
        using var native = h.Client(); native.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/v1/agent/work-knowledge/snapshot")).StatusCode);
        Assert.Equal(.4, await h.Value()); await Ok(await h.PersonalClient.GetAsync("/api/v1/profile"));
    }

    [Fact]
    public async Task Permanent_offboarding_ends_link_without_deleting_personal_history()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var auth = await h.Authorize(); var report = Report(auth.Snapshot, .6); await Ok(await h.Stage(auth.Token, report)); await Ok(await h.Apply(report));
        await Ok(await h.ManagerClient.PostAsync($"/api/v1/organizations/{h.Company}/employees/{h.Work}/offboard", null));
        var link = await Get(h.PersonalClient, "/api/v1/auth/account-link"); Assert.Equal(JsonValueKind.Null, link.GetProperty("id").ValueKind);
        Assert.Equal(.6, await h.Value()); Assert.Equal(HttpStatusCode.Unauthorized, (await h.WorkClient.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await h.ManagerClient.PostAsync($"/api/v1/organizations/{h.Company}/employees/{h.Manager}/offboard", null)).StatusCode);
    }

    [Fact]
    public async Task Withdrawal_invalidates_dependent_values_without_recalculating_practice()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var first = await h.Authorize(); var a = Report(first.Snapshot, .7); await Ok(await h.Stage(first.Token, a)); await Ok(await h.Apply(a));
        static string PracticeValues(JsonElement profile) => JsonSerializer.Serialize(profile.GetProperty("topics").EnumerateArray().Select(x=>new { id=x.GetProperty("id").GetGuid(), practice=x.GetProperty("practiceEstimate").Clone(), groups=x.GetProperty("learningFamilies").GetInt32() }));
        var practiceBefore = PracticeValues(await Get(h.PersonalClient, "/api/v1/profile"));
        var second = await h.Authorize(); var b = Report(second.Snapshot, .5); await Ok(await h.Stage(second.Token, b)); await Ok(await h.Apply(b));
        var preview = await Get(h.PersonalClient, $"/api/v1/work-knowledge/reports/{a.Id}/deletion"); Assert.Equal(2, preview.GetProperty("count").GetInt32());
        await Ok(await h.PersonalClient.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{a.Id}/withdraw", new { digest = preview.GetProperty("digest").GetString() }));
        Assert.Null(await h.Value());
        Assert.Equal(practiceBefore, PracticeValues(await Get(h.PersonalClient, "/api/v1/profile")));
        var history = await Get(h.PersonalClient, "/api/v1/work-knowledge/reports");
        Assert.Equal("Invalidated", history.GetProperty("items")[0].GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await h.Apply(b)).StatusCode);
        var invalidated = await Get(h.PersonalClient, $"/api/v1/work-knowledge/reports/{b.Id}/deletion");
        await Ok(await h.PersonalClient.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{b.Id}/withdraw", new { digest = invalidated.GetProperty("digest").GetString() }));
        Assert.Empty((await Get(h.PersonalClient, "/api/v1/work-knowledge/reports")).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Snapshot_scope_and_report_schema_prevent_extra_concepts_raw_context_and_cookie_bypass()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var auth = await h.Authorize(); var valid = Report(auth.Snapshot, .6);
        var outside = valid with { Concepts = [valid.Concepts[0] with { ConceptId = h.OtherConcept }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Stage(auth.Token, outside)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Stage(auth.Token, valid with { Concepts = [valid.Concepts[0] with { Feedback = "See https://internal.example/repository" }] })).StatusCode);
        using var native = h.Client(); native.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        var json = JsonSerializer.Serialize(valid, WorkKnowledgeContract.Json).TrimEnd('}') + ",\"rawAnswer\":\"corporate secret\"}";
        Assert.Equal(HttpStatusCode.BadRequest, (await native.PostAsync("/api/v1/agent/work-knowledge/reports", new StringContent(json, System.Text.Encoding.UTF8, "application/json"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.PersonalClient.PostAsJsonAsync("/api/v1/agent/work-knowledge/reports", valid)).StatusCode);
        await Ok(await h.PersonalClient.DeleteAsync($"/api/v1/work-knowledge/authorizations/{auth.Authorization}"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/v1/agent/work-knowledge/snapshot")).StatusCode);
    }

    [Fact]
    public async Task Separate_link_challenges_cannot_race_into_two_personal_owners_for_one_work_account()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init();
        async Task<(Guid Id, string Version)> Prepare(HttpClient personal)
        {
            var start = await Json(await personal.PostAsync("/api/v1/auth/account-link/requests", null));
            var claimed = await Json(await h.WorkClient.PostAsJsonAsync("/api/v1/auth/account-link/claim", new { code = start.GetProperty("code").GetString() }));
            return (start.GetProperty("id").GetGuid(), claimed.GetProperty("versionToken").GetString()!);
        }
        var a = await Prepare(h.PersonalClient); var b = await Prepare(h.OtherClient);
        async Task<HttpResponseMessage> Confirm(HttpClient c, (Guid Id, string Version) row)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/auth/account-link/requests/{row.Id}/confirm");
            message.Headers.TryAddWithoutValidation("If-Match", '"' + row.Version + '"'); return await c.SendAsync(message);
        }
        var results = await Task.WhenAll(Confirm(h.PersonalClient, a), Confirm(h.OtherClient, b));
        Assert.Single(results, x => x.IsSuccessStatusCode); Assert.Single(results, x => x.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Deleting_work_identity_ends_its_link_and_revokes_snapshot_without_erasing_retained_reports()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var auth = await h.Authorize(); var report = Report(auth.Snapshot, .65); await Ok(await h.Stage(auth.Token, report)); await Ok(await h.Apply(report));
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            db.Remove(await db.Set<LoginAccount>().SingleAsync(x => x.Id == h.Work)); await db.SaveChangesAsync();
            db.Remove(await db.Set<UserAccount>().SingleAsync(x => x.Id == h.Work)); await db.SaveChangesAsync();
        }
        Assert.Equal(JsonValueKind.Null, (await Get(h.PersonalClient, "/api/v1/auth/account-link")).GetProperty("id").ValueKind);
        Assert.Equal(.65, await h.Value());
        using var native = h.Client(); native.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/v1/agent/work-knowledge/snapshot")).StatusCode);
    }

    [Fact]
    public async Task Corrected_assessment_supersedes_one_family_and_deletion_restores_exact_prior_agent_value()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var first = await h.Authorize(); var a = Report(first.Snapshot, .8); await Ok(await h.Stage(first.Token, a)); await Ok(await h.Apply(a));
        var second = await h.Authorize(); var b = Report(second.Snapshot, .55, a.FamilyId, a.Id, 2);
        await Ok(await h.Stage(second.Token, b)); await Ok(await h.Apply(b)); Assert.Equal(.55, await h.Value());
        var delete = await Get(h.PersonalClient, $"/api/v1/work-knowledge/reports/{b.Id}/deletion");
        await Ok(await h.PersonalClient.PostAsJsonAsync($"/api/v1/work-knowledge/reports/{b.Id}/withdraw", new { digest = delete.GetProperty("digest").GetString() }));
        Assert.Equal(.8, await h.Value());
        var reports = (await Get(h.PersonalClient, "/api/v1/work-knowledge/reports")).GetProperty("items");
        Assert.Equal("Applied", reports[0].GetProperty("state").GetString());
        // The existing Practice rebuild has no authority to replace a Work-derived agent value.
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<TransactionRunner>().RunAsync(() => sp.GetRequiredService<KnowledgeService>().RebuildAsync(h.Personal, h.Concept, default), default);
        }
        Assert.Equal(.8, await h.Value());
    }

    [Fact]
    public async Task Current_policy_and_security_stamp_block_new_access_but_not_prepared_Personal_confirmation()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var auth = await h.Authorize(); var report = Report(auth.Snapshot, .6); await Ok(await h.Stage(auth.Token, report));
        var path = $"/api/v1/organizations/{h.Company}/knowledge-transfer-policy";
        var policy = await Get(h.ManagerClient, path);
        using var disable = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(new { enabled = false }) };
        disable.Headers.TryAddWithoutValidation("If-Match", '"' + policy.GetProperty("versionToken").GetString() + '"');
        await Ok(await h.ManagerClient.SendAsync(disable));
        await Ok(await h.Apply(report)); Assert.Equal(.6, await h.Value());
        await h.Enable();
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            await users.UpdateSecurityStampAsync((await users.FindByIdAsync(h.Work.ToString()))!);
        }
        using var native = h.Client(); native.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/v1/agent/work-knowledge/snapshot")).StatusCode);
        await Ok(await h.Apply(report));
    }

    [Fact]
    public async Task Correcting_a_family_cannot_silently_drop_an_involved_concept()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var first = await h.Authorize(concepts: [h.Concept, h.OtherConcept]); var a = Report(first.Snapshot, .8);
        await Ok(await h.Stage(first.Token, a)); await Ok(await h.Apply(a));
        var second = await h.Authorize(); var partial = Report(second.Snapshot, .5, a.FamilyId, a.Id, 2);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Stage(second.Token, partial)).StatusCode);
        Assert.Equal(2, (await Get(h.PersonalClient, "/api/v1/work-knowledge/values")).GetProperty("items").GetArrayLength());
        Assert.Equal(.8, await h.Value());
    }

    [Fact]
    public async Task Account_type_transition_cannot_leave_a_personal_capability_active()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Init(); await h.Link(); await h.Enable();
        var auth = await h.Authorize();
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            await db.Set<UserAccount>().Where(x => x.Id == h.Personal).ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.AccountType, AccountType.Work).SetProperty(x => x.OrganizationId, (Guid?)h.Company));
        }
        using var native = h.Client(); native.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/v1/agent/work-knowledge/snapshot")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Get(h.PersonalClient, "/api/v1/auth/account-link")).GetProperty("id").ValueKind);
    }
}
