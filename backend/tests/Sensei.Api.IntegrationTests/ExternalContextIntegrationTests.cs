using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.ExternalContext;
using Sensei.Host.GitLab;
using Sensei.Host.Reports;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Domain;
using Sensei.Modules.Organizations.Application;
using Sensei.BuildingBlocks.Api;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class ExternalContextIntegrationTests(PostgreSqlFixture fixture)
{
    private sealed class Remote : HttpMessageHandler
    {
        public string Requirement = "Return at most five results.";
        public bool Denied, Unavailable;
        public string OwnerEmail = "";
        public string UpdatedAt = "2026-12-08T10:00:00Z";
        public readonly List<string> Destinations = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var uri = r.RequestUri!; Destinations.Add(uri.Host);
            Assert.Equal("https", uri.Scheme);
            Assert.Contains(uri.Host, new[] { "gitlab.com", "gitlab.company.test" });
            var path = Uri.UnescapeDataString(uri.AbsolutePath);
            if (Unavailable) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            var userId = long.Parse((r.Headers.Authorization?.Parameter ?? "access-101").Split('-')[1]);
            object result;
            if (path.EndsWith("/oauth/token")) result = new { access_token = "access-101", refresh_token = "refresh", token_type = "Bearer", scope = "read_api", expires_in = 7200 };
            else if (path.EndsWith("/api/v4/user")) result = new { id = 101, username = "developer", state = "active", locked = false };
            else if (path.EndsWith("/api/v4/user/emails")) result = new[] { new { email = OwnerEmail, confirmed_at = "2026-12-08T10:00:00Z" } };
            else if (path.EndsWith("/api/graphql")) result = new { data = new { currentUser = new { id = $"gid://gitlab/User/{userId}", active = true }, project = new { id = "gid://gitlab/Project/700", userPermissions = new { downloadCode = true } } } };
            else if (path.Contains("/members/all/")) result = new { id = userId, state = "active", expires_at = (string?)null };
            else if (Denied && (path.Contains("/issues/") || path.Contains("/wikis/") || path.Contains("/repository/"))) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            else if (path.EndsWith("/projects/700/issues"))
            {
                Assert.Contains("state=opened", uri.Query);
                if (Denied) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
                result = uri.Query.Contains("scope=assigned_to_me") || uri.Query.Contains("page=2&") || uri.Query.EndsWith("page=2") ? Array.Empty<object>() : new object[]{new {iid=1, project_id=700, state="opened",title="Catalogue limit"}};
            }
            else if (path.EndsWith("/issues/1/discussions")) result = new[] { new { id = "thread", notes = new[] { new { id = 91, body = "Use stable ordering.", system = false, author = new { username = "lead" }, updated_at = UpdatedAt } } } };
            else if (path.EndsWith("/issues/1/notes/91")) result = new { id = 91, body = "Use stable ordering.", author = new { username = "lead" }, updated_at = UpdatedAt };
            else if (path.EndsWith("/issues/1")) result = new { id = 9001, iid = 1, title = "Catalogue limit", description = Requirement, author = new { username = "lead" }, updated_at = UpdatedAt };
            else if (path.EndsWith("/merge_requests/2/discussions")) result = Array.Empty<object>();
            else if (path.EndsWith("/merge_requests/2")) result = new { id = 9002, iid = 2, title = "Catalogue change", description = "Preserve authorization.", author = new { username = "developer" }, updated_at = UpdatedAt };
            else if (path.EndsWith("/wikis/requirements")) result = new { title = "Catalogue requirements", content = "Validate the result limit.", format = "markdown" };
            else if (path.EndsWith("/repository/files/docs/spec.md")) result = new { encoding = "base64", content = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("Documented catalogue contract.")), commit_id = new string('b', 40) };
            else if (path.EndsWith("/projects/700") || path.EndsWith("/projects/company/repository")) result = new { id = 700, path_with_namespace = "company/repository", web_url = uri.GetLeftPart(UriPartial.Authority) + (uri.Host == "gitlab.company.test" ? "/gitlab" : "") + "/company/repository", http_url_to_repo = uri.GetLeftPart(UriPartial.Authority) + (uri.Host == "gitlab.company.test" ? "/gitlab" : "") + "/company/repository.git", ssh_url_to_repo = "git@" + uri.Host + ":company/repository.git" };
            else if (path.Contains("/repository/files/")) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            else throw new InvalidOperationException("Unexpected provider request: " + path);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result) });
        }
    }
    private sealed class ConversationProvider : IExternalContextProvider
    {
        public string Provider => "conversation-test";
        private static ExternalContextSource Source => new(new("conversation-test", Guid.Empty, "workspace-alpha", "thread", "opaque-message-id"), "https://messages.test/thread", "Thread context", "person", "one", DateTimeOffset.UtcNow, "Selected conversation text.", ExternalContextContract.Hash("Selected conversation text."), []);
        public Task<ExternalContextProvider[]> Instances(Guid owner, Guid company, CancellationToken ct) => Task.FromResult(new[] { new ExternalContextProvider(Provider, Guid.Empty, "https://messages.test", ["thread"]) });
        public Task<ExternalContextSource[]> Resolve(Guid owner, Guid company, ExternalContextResolve input, CancellationToken ct) => Task.FromResult(new[] { Source });
        public Task<ExternalContextSource> Read(Guid owner, Guid company, ExternalResourceRef reference, CancellationToken ct) => Task.FromResult(Source);
    }
    private sealed class Factory(string connection, Remote remote) : SenseiWebApplicationFactory(connection)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["GitLab:PublicOrigin"] = "https://localhost" }));
            builder.ConfigureTestServices(s => { s.AddHttpClient<GitLabApi>().ConfigurePrimaryHttpMessageHandler(() => remote); s.AddScoped<IExternalContextProvider, ConversationProvider>(); });
        }
    }
    private sealed class Harness : IAsyncDisposable
    {
        public readonly Remote Remote = new();
        public readonly Factory Factory;
        public Guid Company, Project, Repository, Owner, Lead, Observer;
        public readonly Guid PrivateInstance = Guid.NewGuid();
        public Harness(string connection) => Factory = new(connection, Remote);
        public async Task Seed()
        {
            await using var scope = Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var company = Organization.Create("Context fixture", DateTimeOffset.UtcNow); Company = company.Id; db.Add(company);
            var users = Enumerable.Range(0, 3).Select(i => UserAccount.CreateWork(Company, $"context-{Guid.NewGuid():N}@company.test", "Context user " + i, "en", "en", "UTC", DateTimeOffset.UtcNow)).ToArray();
            db.AddRange(users); Owner = users[0].Id; Lead = users[1].Id; Observer = users[2].Id;
            Remote.OwnerEmail = users[0].Email;
            db.Add(OrganizationManager.Assign(Company, Owner));
            foreach (var user in users) db.Add(new LoginAccount { Id = user.Id, Email = user.Email, NormalizedEmail = user.Email.ToUpperInvariant(), UserName = user.Email, NormalizedUserName = user.Email.ToUpperInvariant(), EmailConfirmed = true, SecurityStamp = Guid.NewGuid().ToString() });
            var project = ProductProject.Create(Company, "Catalogue", "", DateTimeOffset.UtcNow); Project = project.Id; db.Add(project);
            var repository = RegisteredRepository.Register(Company, "Catalogue", "https://gitlab.com/company/repository.git", DateTimeOffset.UtcNow); Repository = repository.Id; db.Add(repository);
            db.Add(ProjectRepository.Link(Company, Project, Repository));
            db.Add(ProjectMembership.Assign(Company, Project, Owner, ProjectRole.Developer)); db.Add(ProjectMembership.Assign(Company, Project, Lead, ProjectRole.Lead)); db.Add(ProjectMembership.Assign(Company, Project, Observer, ProjectRole.Observer));
            db.Add(RepositoryAssignment.Assign(Company, Project, Repository, Owner)); db.Add(RepositoryAssignment.Assign(Company, Project, Repository, Lead));
            await db.SaveChangesAsync();
            var protection = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
            foreach (var instance in new[] { Guid.Empty, PrivateInstance })
            {
                var origin = instance == Guid.Empty ? "https://gitlab.com" : "https://gitlab.company.test/gitlab";
                db.Add(new GitLabConfiguration { OrganizationId = Company, InstanceId = instance, Instance = origin, Enabled = true, ClientId = "client", ProtectedSecret = "unused-with-unexpired-token" });
                foreach (var user in users)
                {
                    var protector = instance == Guid.Empty ? protection.CreateProtector("Sensei.GitLab.v1", Company.ToString(), user.Id.ToString(), "tokens") : protection.CreateProtector("Sensei.GitLab.v2", Company.ToString(), user.Id.ToString(), instance.ToString(), "tokens");
                    db.Add(new GitLabConnection { OrganizationId = Company, OwnerId = user.Id, InstanceId = instance, Instance = origin, State = "Connected", ProviderUserId = user == users[0] ? 101 : user == users[1] ? 102 : 103,
                        ProtectedTokens = protector.Protect(JsonSerializer.Serialize(new GitLabTokens("access-" + (user == users[0] ? 101 : user == users[1] ? 102 : 103), "refresh", DateTimeOffset.UtcNow.AddHours(1)))) });
                }
            }
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<IOrganizationService>().SaveReviewRules(Lead, Company, Project, ReviewRulesSettings.Empty with { AllowRepositoryContext = true }, 1, default);
        }
        public async Task<T> With<T, S>(Func<S, Task<T>> action) where S : notnull
        { await using var scope = Factory.Services.CreateAsyncScope(); return await action(scope.ServiceProvider.GetRequiredService<S>()); }
        public Task<ExternalContextSource[]> Resolve(string locator, Guid instance = default) => With<ExternalContextSource[], ExternalContextService>(s => s.Resolve(Owner, Company, Project, Repository, "gitlab", new(instance, locator), default));
        public Task<ExternalContextSnapshot> Capture(params ExternalContextSource[] sources) => With<ExternalContextSnapshot, ExternalContextService>(s => s.Capture(Owner, Company, Project, Repository,
            new(sources.Select(x => new ExternalContextSelection(x.Reference, x.Hash)).ToArray()), default));
        public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
    }
    [Fact]
    public async Task Repository_documents_cannot_bypass_project_context_policy_while_issues_remain_available()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        await h.With<ReviewRulesView, IOrganizationService>(s => s.SaveReviewRules(h.Lead, h.Company, h.Project, ReviewRulesSettings.Empty, 2, default));
        var rejected = await Assert.ThrowsAsync<ApiContractException>(() => h.Resolve("https://gitlab.com/company/repository/-/blob/main/docs/spec.md"));
        Assert.Equal("external_context_repository_reading_denied", rejected.Code);
        Assert.NotEmpty(await h.Resolve("https://gitlab.com/company/repository/-/issues/1"));
    }
    [Fact]
    public async Task Self_managed_OAuth_keeps_the_default_connection_and_numeric_identities_separate()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        var before = await h.With<string, SenseiDbContext>(db => db.Set<GitLabConnection>().Where(x => x.OrganizationId == h.Company && x.OwnerId == h.Owner && x.InstanceId == Guid.Empty).Select(x => x.ProtectedTokens).SingleAsync());
        await h.With<int, GitLabService>(s => s.Configure(h.Owner, h.Company, new(true, "client", "secret", "https://gitlab.company.test/gitlab"), 1, default, h.PrivateInstance));
        var flow = await h.With<(string Id, string Binding, string Redirect), GitLabService>(s => s.Start(h.Owner, h.Company, default, h.PrivateInstance));
        Assert.StartsWith("https://gitlab.company.test/gitlab/oauth/authorize?", flow.Redirect);
        Assert.Contains("code_challenge_method=S256", flow.Redirect);
        var outcome = await h.With<string, GitLabService>(s => s.Complete(h.Owner, h.Company, flow.Id, flow.Binding, "fixture-code", null, default));
        Assert.Equal("connected", outcome);
        var after = await h.With<string, SenseiDbContext>(db => db.Set<GitLabConnection>().Where(x => x.OrganizationId == h.Company && x.OwnerId == h.Owner && x.InstanceId == Guid.Empty).Select(x => x.ProtectedTokens).SingleAsync());
        Assert.Equal(before, after);
        var connections = await h.With<GitLabConnection[], SenseiDbContext>(db => db.Set<GitLabConnection>().AsNoTracking().Where(x => x.OrganizationId == h.Company && x.OwnerId == h.Owner).ToArrayAsync());
        Assert.Equal(2, connections.Length); Assert.All(connections, x => Assert.Equal(101, x.ProviderUserId)); Assert.All(connections, x => Assert.Equal("Connected", x.State));
    }
    [Fact]
    public async Task A_conversation_adapter_uses_the_shared_snapshot_flow_without_task_or_GitLab_identifiers()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        var sources = await h.With<ExternalContextSource[], ExternalContextService>(s => s.Resolve(h.Owner, h.Company, h.Project, h.Repository, "conversation-test", new(Guid.Empty, "opaque-thread-locator"), default));
        var snapshot = await h.Capture(sources);
        Assert.Equal("thread", snapshot.Sources[0].Reference.Kind); Assert.Equal("workspace-alpha", snapshot.Sources[0].Reference.ContainerId);
        Assert.False((await h.With<ExternalContextFreshness, ExternalContextService>(s => s.CheckOwn(h.Owner, h.Company, h.Project, h.Repository, snapshot, default))).Changed);
    }
    [Fact]
    public async Task Sources_are_instance_scoped_selected_and_signed_without_a_server_draft_cache()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        var issue = await h.Resolve("https://gitlab.com/company/repository/-/issues/1"); Assert.Equal(2, issue.Length);
        var alias = await h.Resolve("https://gitlab.com/company/repository/-/work_items/1");
        Assert.Equal(issue[0].Reference, alias[0].Reference); Assert.Equal(issue[0].Url, alias[0].Url);
        Task<GitLabIssueChoice[]> Choices(bool mine, int page=1) => h.With<GitLabIssueChoice[], GitLabService>(g=>g.IssueChoices(h.Owner,h.Company,h.Repository,"https://gitlab.com/company/repository.git",mine,page,default));
        await h.With<int,SenseiDbContext>(async db=>{
            if (!await db.Set<GitLabRepositoryIdentity>().AnyAsync(p=>p.RepositoryId==h.Repository && p.OrganizationId==h.Company))
                db.Add(new GitLabRepositoryIdentity{OrganizationId=h.Company,RepositoryId=h.Repository,ProviderProjectId=700});
            return await db.SaveChangesAsync();
        });
        Assert.Empty(await Choices(true));
        Assert.Equal(issue[0].Url, Assert.Single(await Choices(false)).Locator);
        Assert.Empty(await Choices(false,2));

        var privateIssue = await h.Resolve("https://gitlab.company.test/gitlab/company/repository/-/issues/1", h.PrivateInstance);
        Assert.Equal(issue[0].Reference.ContainerId, privateIssue[0].Reference.ContainerId);
        Assert.NotEqual(issue[0].Reference.InstanceId, privateIssue[0].Reference.InstanceId);
        var wiki = await h.Resolve("https://gitlab.com/company/repository/-/wikis/requirements");
        var doc = await h.Resolve("https://gitlab.com/company/repository/-/blob/main/docs/spec.md");
        var mr = await h.Resolve("https://gitlab.com/company/repository/-/merge_requests/2");
        var snapshot = await h.Capture(issue[0], issue[1], wiki[0], doc[0], mr[0]);
        Assert.Equal(5, snapshot.Sources.Length); Assert.False(string.IsNullOrWhiteSpace(snapshot.Proof));
        await h.With<bool, ExternalContextService>(s => { s.Verify(snapshot, h.Owner, h.Company, h.Project, h.Repository); return Task.FromResult(true); });
        await Assert.ThrowsAnyAsync<Exception>(() => h.With<bool, ExternalContextService>(s => { s.Verify(snapshot with { Sources = [issue[0] with { Text = "Forged requirements", Hash = ExternalContextContract.Hash("Forged requirements") }] }, h.Owner, h.Company, h.Project, h.Repository); return Task.FromResult(true); }));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Resolve("https://untrusted.test/company/repository/-/issues/1"));
        h.Remote.UpdatedAt = "2026-12-08T11:00:00Z";
        Assert.False((await h.With<ExternalContextFreshness, ExternalContextService>(s => s.CheckOwn(h.Owner, h.Company, h.Project, h.Repository, snapshot, default))).Changed);
        h.Remote.Requirement = "Return at most ten results.";
        var freshness = await h.With<ExternalContextFreshness, ExternalContextService>(s => s.CheckOwn(h.Owner, h.Company, h.Project, h.Repository, snapshot, default));
        Assert.True(freshness.Changed); Assert.True(freshness.Accessible); Assert.Contains("five", snapshot.Sources[0].Text);
        await Assert.ThrowsAnyAsync<Exception>(() => h.Capture(issue[0]));
        h.Remote.Requirement = new string('я', 24000);
        var unicode = (await h.Resolve("https://gitlab.com/company/repository/-/issues/1"))[0];
        Assert.Contains("source_truncated", unicode.Limitations);
        var unicodeSnapshot = await h.Capture(unicode);
        await h.With<bool, ExternalContextService>(s => { s.Verify(unicodeSnapshot, h.Owner, h.Company, h.Project, h.Repository); return Task.FromResult(true); });
        h.Remote.Unavailable = true;
        var unavailable = await h.With<ExternalContextFreshness, ExternalContextService>(s => s.Check(h.Owner, h.Company, snapshot, default));
        Assert.False(unavailable.Accessible); Assert.All(unavailable.Sources, x => Assert.Equal("Unavailable", x.State));
    }
    [Fact]
    public async Task Reports_retain_exact_context_after_questionnaire_expiry_and_gate_even_summary_on_current_source_access()
    {
        await using var h = new Harness(fixture.ConnectionString); await h.Seed();
        var snapshot = await h.Capture((await h.Resolve("https://gitlab.com/company/repository/-/issues/1"))[0]);
        var id = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        var payload = new WorkReportSubmission(id, 2, h.Company, h.Project, h.Repository, id, 1, new string('a', 64), new("Catalogue update", "Requirement-sensitive summary"), "company/model", false, false, now,
            [new("q1", [Guid.NewGuid()], "What changed?", "Result limit.", 1, "Assessed.", "Describe the limit.")], "Reviewed", new(Guid.NewGuid(), 1, now, 1, [], []), snapshot, true);
        var receipt = await h.With<WorkReportReceipt, WorkReportService>(s => s.Submit(h.Owner, payload, default));
        h.Remote.Requirement = "Return at most ten results.";
        var detail = JsonSerializer.SerializeToElement(await h.With<object, WorkReportService>(s => s.Detail(h.Owner, h.Company, h.Project, id, default)), ReportCardContract.Json);
        Assert.Contains("five", detail.GetProperty("externalContext").GetProperty("sources")[0].GetProperty("text").GetString());
        Assert.False(detail.GetProperty("externalContext").TryGetProperty("proof", out _));
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); var row = await db.Set<WorkReport>().SingleAsync(x => x.Id == id);
            Assert.DoesNotContain("five", row.ExternalContext); row.DetailsExpireAt = now.AddDays(-1); await db.SaveChangesAsync();
        }
        Task<WorkReportService.RelatedReport[]> Related(Guid actor, Guid instance = default, long repository = 700, long iid = 1) =>
            h.With<WorkReportService.RelatedReport[], WorkReportService>(s => s.RecentForIssue(actor, h.Company, h.Project, instance, repository, iid, default));
        Assert.Equal(id, Assert.Single(await Related(h.Owner)).Id);
        Assert.Equal(id, Assert.Single(await Related(h.Lead)).Id);
        Assert.Empty(await Related(h.Owner, h.PrivateInstance));
        Assert.Empty(await Related(h.Owner, repository: 701));
        Assert.Empty(await Related(h.Owner, iid: 2));
        await Assert.ThrowsAsync<Sensei.BuildingBlocks.Application.ResourceNotFoundException>(() => Related(h.Observer));
        var leadDetail = JsonSerializer.SerializeToElement(await h.With<object, WorkReportService>(s => s.Detail(h.Lead, h.Company, h.Project, id, default)), ReportCardContract.Json);
        Assert.True(leadDetail.TryGetProperty("externalContext", out _));
        h.Remote.Denied = true;
        Assert.Empty(await Related(h.Owner));
        Assert.Empty(await Related(h.Lead));
        var hidden = JsonSerializer.SerializeToElement(await h.With<object, WorkReportService>(s => s.Detail(h.Owner, h.Company, h.Project, id, default)), ReportCardContract.Json);
        Assert.Equal("Denied", hidden.GetProperty("contextAccess").GetString()); Assert.DoesNotContain("Requirement-sensitive", hidden.GetRawText());
        var list = JsonSerializer.SerializeToElement(await h.With<object, WorkReportService>(s => s.List(h.Observer, h.Company, h.Project, null, null, default)), ReportCardContract.Json);
        Assert.DoesNotContain("Requirement-sensitive", list.GetRawText());
        var replay = await h.With<WorkReportReceipt, WorkReportService>(s => s.Submit(h.Owner, payload, default)); Assert.Equal(receipt.Digest, replay.Digest);
        h.Remote.Denied = false;
        var retained = JsonSerializer.SerializeToElement(await h.With<object, WorkReportService>(s => s.Detail(h.Owner, h.Company, h.Project, id, default)), ReportCardContract.Json);
        Assert.True(retained.GetProperty("detailsExpired").GetBoolean()); Assert.Contains("five", retained.GetProperty("externalContext").GetRawText());
        var hotfixId = Guid.NewGuid();
        var hotfix = payload with { Id = hotfixId, CheckId = hotfixId, Mode = "HOTFIX", Model = "", CompletedAt = default, Questions = [], Review = null };
        await h.With<WorkReportReceipt, WorkReportService>(s => s.Submit(h.Owner, hotfix, default));
        h.Remote.Denied = true;
        Assert.Empty(await Related(h.Owner));
        h.Remote.Denied = false;
        Assert.Contains(await Related(h.Owner), row => row.Id == hotfixId && row.Mode == "HOTFIX");
        h.Remote.Denied = true;
        var marker = JsonSerializer.SerializeToElement(await h.With<object, WorkReportService>(s => s.Detail(h.Observer, h.Company, h.Project, hotfixId, default)), ReportCardContract.Json);
        Assert.Equal("HOTFIX", marker.GetProperty("mode").GetString()); Assert.Equal("", marker.GetProperty("summary").GetString());
    }
}
