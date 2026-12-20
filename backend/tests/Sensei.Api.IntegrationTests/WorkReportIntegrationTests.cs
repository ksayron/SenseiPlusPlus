using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Sync;
using Sensei.LocalAgent.Core;
using Sensei.Host.Authentication;
using Sensei.Host.Reports;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed partial class WorkReportIntegrationTests(PostgreSqlFixture fixture)
{
    private sealed class TempReportStore : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("sensei-reports-");
        public string Root => directory.FullName;
        public void Dispose() => directory.Delete(recursive: true);
    }
    private sealed class FixtureProtection : IContentProtector
    {
        public byte[] Protect(byte[] input) => input.ToArray();
        public byte[] Unprotect(byte[] input) => input.ToArray();
    }
    private sealed class DropFirstReceipt(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        public int Posts { get; private set; }
        private bool dropped;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Posts++;
            var result = await base.SendAsync(request, ct);
            if (result.IsSuccessStatusCode && !dropped)
            {
                result.Dispose();
                dropped = true;
                throw new HttpRequestException("Fixture lost the first accepted receipt");
            }
            return result;
        }
    }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Permissions(Clock clock) : IExternalRepositoryPermissions
    {
        public Task<ExternalRepositoryDecision> ReadAsync(Guid o, Guid u, Guid r, CancellationToken ct) => Task.FromResult(ExternalRepositoryDecision.Allowed);
        public Task<ExternalRepositoryPermission> InspectAsync(Guid o, Guid u, Guid r, CancellationToken ct) => Task.FromResult(new ExternalRepositoryPermission(ExternalRepositoryDecision.Allowed, "Test", "Fixture", clock.Now, clock.Now.AddMinutes(5)));
    }
    private sealed class Factory(string connection, Clock clock) : SenseiWebApplicationFactory(connection, testOwners: false)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); s.RemoveAll<IExternalRepositoryPermissions>(); s.AddSingleton<IExternalRepositoryPermissions>(new Permissions(clock));
                // Tests advance time explicitly; cleanup runs only at their asserted boundary.
                foreach (var d in s.Where(d => d.ImplementationType == typeof(WorkReportCleanup)).ToArray()) s.Remove(d);
            });
        }
    }
    private const string Password = "Report-Test-Password1!";
    internal static WorkReportSubmission Payload(Guid company, Guid project, Guid repository)
    {
        var id = Guid.NewGuid();
        return new(id, 1, company, project, repository, id, 4, new string('a', 64), new("Message retries", "Added duplicate detection and recovery for message processing."),
            "fixture-model", true, false, DateTimeOffset.UtcNow,
            [new("q1", [Guid.NewGuid()], "How is duplicate processing prevented?", "Store a stable operation identity before applying the change.", .5, "The identity is correct; explain atomicity too.", "Identify the atomicity boundary.")]);
    }
    private static async Task<HttpClient> Login(SenseiWebApplicationFactory f, UserAccount user, string password=Password)
    {
        var client = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-Token", csrf.GetProperty("token").GetString());
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { user.Email, password });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync()); return client;
    }
    internal static async Task<HttpClient> Agent(SenseiWebApplicationFactory factory, UserAccount account, bool reports, string password=Password)
    {
        using var browser = await Login(factory, account,password);
        var csrf = await browser.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        browser.DefaultRequestHeaders.Remove("X-CSRF-Token"); browser.DefaultRequestHeaders.Add("X-CSRF-Token", csrf.GetProperty("token").GetString());
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        const string redirect = "http://localhost:51111/";
        var scopes = AgentOAuth.WorkScopes.Where(x => reports || x != AgentOAuth.WorkReportScope);
        var query = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?> {
            ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = string.Join(' ', scopes),
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["code_challenge_method"] = "S256", ["state"] = "report-fixture", ["nonce"] = "report-fixture" });
        var start = await browser.GetAsync(query); Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var ticket = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["request"].ToString();
        var disclosed = await browser.GetFromJsonAsync<JsonElement>($"/api/v1/auth/work-cli-consent/{ticket}");
        Assert.Equal(reports, disclosed.GetProperty("scopes").EnumerateArray().Any(x => x.GetString() == AgentOAuth.WorkReportScope));
        var consent = await browser.PostAsJsonAsync($"/api/v1/auth/work-cli-consent/{ticket}", new { approve = true }); Assert.True(consent.IsSuccessStatusCode, await consent.Content.ReadAsStringAsync());
        var grant = await browser.GetAsync((await consent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirect").GetString());
        var code = QueryHelpers.ParseQuery(grant.Headers.Location!.Query)["code"].ToString();
        var agent = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        var tokens = await agent.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> {
            ["grant_type"] = "authorization_code", ["client_id"] = AgentOAuth.ClientId, ["redirect_uri"] = redirect, ["code"] = code, ["code_verifier"] = verifier }));
        Assert.True(tokens.IsSuccessStatusCode, await tokens.Content.ReadAsStringAsync());
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await tokens.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString());
        return agent;
    }
    private static async Task<(Guid, Guid, Guid, List<UserAccount>)> ReportProject(Factory factory, Clock clock)
    {
        Guid company, project, repo; var people = new List<UserAccount>();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            var org = Organization.Create("Reports " + Guid.NewGuid(), clock.Now); db.Add(org); await db.SaveChangesAsync(); company = org.Id;
            for (var i = 0; i < 5; i++)
            {
                var account = UserAccount.CreateWork(company, $"report-{Guid.NewGuid():N}@example.test", "Report author " + i, "en", "en", "UTC", clock.Now);
                db.Add(account);
                var result = await users.CreateAsync(new LoginAccount { Id = account.Id, UserName = account.Email, Email = account.Email }, Password);
                Assert.True(result.Succeeded); people.Add(account);
            }
            var p = ProductProject.Create(company, "Report project", "", clock.Now); db.Add(p); project = p.Id;
            var r = RegisteredRepository.Register(company, "Repository", "https://gitlab.com/example/reports.git", clock.Now); db.Add(r); repo = r.Id;
            db.Add(ProjectRepository.Link(company, project, repo));
            for (var i = 0; i < 4; i++)
            {
                db.Add(ProjectMembership.Assign(company, project, people[i].Id, i == 3 ? ProjectRole.Observer : i == 0 ? ProjectRole.Developer : ProjectRole.Lead));
                if (i < 3) db.Add(RepositoryAssignment.Assign(company, project, repo, people[i].Id));
            }
            db.Add(OrganizationManager.Assign(company, people[4].Id));
            await db.SaveChangesAsync();
        }
        return (company, project, repo, people);
    }

    [Fact]
    public async Task Verified_reports_enforce_pinned_policy_and_protect_observations()
    {
        var clock = new Clock(); await using var factory = new Factory(fixture.ConnectionString, clock);
        var (company, project, repo, people) = await ReportProject(factory, clock);
        var payload = Payload(company, project, repo);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var settings = ReviewRulesSettings.Empty with { Verification = new(["Teams"]) };
        db.Add(ProjectReviewRulesRevision.Create(company, project, 1, JsonSerializer.Serialize(settings), people[1].Id, clock.Now));
        await db.SaveChangesAsync();
        var service = scope.ServiceProvider.GetRequiredService<WorkReportService>();
        var questions = new[] { payload.Questions[0] with { AssistanceUsed = false, AnswerAware = false } };
        var result = VerificationResult.Calculate(1, [new("q1", Ai: true)], questions);
        var card = payload with { Assisted = false, SchemaVersion = 3, Mode = "Reviewed", Questions = questions, Verification = result,
            Review = new(Guid.NewGuid(), 1, payload.CompletedAt.AddSeconds(-1), 1, [], []) };
        await Assert.ThrowsAsync<ArgumentException>(() => service.Submit(people[0].Id, card with { Verification = result with { Adjusted = .125m } }, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.Submit(people[0].Id, card with { SchemaVersion = 2, Verification = null }, default));
        var receipt = await service.Submit(people[0].Id, card, default);
        Assert.Equal(receipt, await service.Submit(people[0].Id, card, default));
        var path = $"/api/v1/organizations/{company}/projects/{project}/reports/{card.Id}";
        using var lead = await Login(factory, people[1]);
        using var observer = await Login(factory, people[3]);
        var detail = await lead.GetFromJsonAsync<JsonElement>(path);
        Assert.True(detail.GetProperty("verification").GetProperty("observations")[0].GetProperty("ai").GetBoolean());
        Assert.False((await observer.GetFromJsonAsync<JsonElement>(path)).TryGetProperty("verification", out _));
        clock.Now = clock.Now.AddMonths(2);
        await service.Cleanup(default);
        Assert.False(await db.Set<WorkReportDetails>().AsNoTracking().AnyAsync(x => x.ReportId == card.Id));
    }

    [Fact]
    public async Task Projections_isolation_replay_expiry_cleanup_and_departed_author_use_real_postgres()
    {
        var clock = new Clock(); await using var factory = new Factory(fixture.ConnectionString, clock);
        var (company, project, repo, people) = await ReportProject(factory, clock);
        var payload = Payload(company, project, repo); WorkReportReceipt receipt;
        using var restrictedAgent = await Agent(factory, people[0], reports: false);
        Assert.Equal(HttpStatusCode.Forbidden, (await restrictedAgent.PostAsJsonAsync("/api/v1/agent/work/reports", payload)).StatusCode);
        using var agent = await Agent(factory, people[0], reports: true);
        var confirmation = payload.CompletedAt.AddSeconds(1);
        using var delivery = new HttpRequestMessage(HttpMethod.Post, "/api/v1/agent/work/reports") { Content = JsonContent.Create(payload) };
        delivery.Headers.Add("X-Sensei-Sending-Confirmed-At", confirmation.ToString("O"));
        var submitted = await agent.SendAsync(delivery);
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync());
        receipt = (await submitted.Content.ReadFromJsonAsync<WorkReportReceipt>())!;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<WorkReportService>();
            Assert.Equal(receipt, await service.Submit(people[0].Id, payload, default));
            var conflict = await Assert.ThrowsAsync<Sensei.BuildingBlocks.Api.ApiContractException>(() => service.Submit(people[0].Id, payload with { Presentation = new("Changed", "Another summary") }, default));
            Assert.NotNull(conflict);
        }
        var path = $"/api/v1/organizations/{company}/projects/{project}/reports/{payload.Id}";
        using var lead = await Login(factory, people[1]); using var secondLead = await Login(factory, people[2]); using var observer = await Login(factory, people[3]); using var outsider = await Login(factory, people[4]);
        var detailed = await lead.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(payload.Questions[0].Answer, detailed.GetProperty("questions")[0].GetProperty("answer").GetString());
        Assert.Equal(confirmation.UtcTicks / 10, detailed.GetProperty("sendingConfirmedAt").GetDateTimeOffset().UtcTicks / 10);
        Assert.Equal(payload.Id, (await secondLead.GetFromJsonAsync<JsonElement>(path)).GetProperty("id").GetGuid());
        Assert.Equal(repo, detailed.GetProperty("repositoryId").GetGuid());
        Assert.Equal(payload.Fingerprint, detailed.GetProperty("fingerprint").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await lead.GetAsync(path.Replace(company.ToString(), Guid.NewGuid().ToString()))).StatusCode);
        var safe = await observer.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(new[] { "id", "summary", "title" }, safe.EnumerateObject().Select(x => x.Name).Order().ToArray());
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(path)).StatusCode);
        Assert.False(detailed.TryGetProperty("experienceUpdates", out _)); Assert.DoesNotContain("codeReference", detailed.GetRawText());
        // Schema 2 retains only the submitted review projection; questionnaire content expires.
        var reviewedId = Guid.NewGuid();
        var reviewed = payload with { FileChanges = [new("src/worker.cs", 12, 2, "Checks for duplicate message IDs before processing.")], Id = reviewedId, CheckId = reviewedId, SchemaVersion = 2, Mode = "Reviewed",
            Review = new(Guid.NewGuid(), 3, payload.CompletedAt.AddSeconds(-1), 1, ["Partial context"],
                [new("f1", "src/worker.cs", 8, "Low", "Naming ambiguity", "Two names refer to the same operation.", "Explain or clarify naming.", "Medium", [], "Disputed", "The project convention uses these names.")]) };
        // Drive the real agent outbox against the OAuth-protected endpoint. A legacy
        // model-only login cannot deliver; renewed consent can replay the identical card.
        using var tmp = new TempReportStore();
        var store = new FileAgentStore(tmp.Root, new FixtureProtection());
        var sync = new SyncStore(store, tmp.Root, work: true);
        var session = new SubmissionService(sync, new AgentConnection(work: true));
        void Bind(HttpClient client) => sync.Connection(new("https://localhost/", people[0].Id, "Developer",
            client.DefaultRequestHeaders.Authorization!.Parameter!, "unused", DateTimeOffset.UtcNow.AddHours(1), false, true, company));
        using var transport = new DropFirstReceipt(factory.Server.CreateHandler());
        var queue = new WorkReportOutbox(store, session, transport);
        Bind(restrictedAgent);
        var approved = queue.Enqueue(tmp.Root, reviewed);
        var denied = await queue.Dispatch(reviewed.Id, default);
        Assert.Equal("Waiting", denied.State);
        Assert.Null(denied.Receipt);
        Assert.Equal("work_report_reauthorization_required", denied.Error);
        Bind(agent);
        var lost = await queue.Dispatch(reviewed.Id, default);
        Assert.Equal("Waiting", lost.State);
        Assert.Null(lost.Receipt);
        var restarted = new WorkReportOutbox(new FileAgentStore(tmp.Root, new FixtureProtection()), session, transport);
        var delivered = await restarted.Dispatch(reviewed.Id, default);
        Assert.Equal("Sent", delivered.State);
        Assert.Equal(approved.ConfirmedAt, delivered.ConfirmedAt);
        Assert.Equal(approved.Digest, delivered.Receipt!.Digest);
        Assert.Equal(delivered.Receipt, (await restarted.Dispatch(reviewed.Id, default)).Receipt);
        Assert.Equal(3, transport.Posts);
        var reviewedPath = $"/api/v1/organizations/{company}/projects/{project}/reports/{reviewedId}";
        var reviewDetail = await lead.GetFromJsonAsync<JsonElement>(reviewedPath);
        Assert.Equal("Checks for duplicate message IDs before processing.", reviewDetail.GetProperty("fileChanges")[0].GetProperty("summary").GetString());
        Assert.False((await observer.GetFromJsonAsync<JsonElement>(reviewedPath)).TryGetProperty("fileChanges", out _));
        Assert.Equal(3, reviewDetail.GetProperty("review").GetProperty("revision").GetInt32());
        Assert.Equal("Disputed", reviewDetail.GetProperty("review").GetProperty("findings")[0].GetProperty("resolution").GetString());
        Assert.False((await observer.GetFromJsonAsync<JsonElement>(reviewedPath)).TryGetProperty("review", out _));
        var hotfixId = Guid.NewGuid();
        var hotfix = payload with { Id = hotfixId, CheckId = hotfixId, SchemaVersion = 2, Mode = "HOTFIX", Model = "", Assisted = false,
            AnswerAware = false, CompletedAt = default, Questions = [], Review = null };
        clock.Now = clock.Now.AddMinutes(1);
        var hotfixResponse = await agent.PostAsJsonAsync("/api/v1/agent/work/reports", hotfix);
        Assert.True(hotfixResponse.IsSuccessStatusCode, await hotfixResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await agent.PostAsJsonAsync("/api/v1/agent/work/reports", hotfix)).StatusCode);
        var hotfixPath = $"/api/v1/organizations/{company}/projects/{project}/reports/{hotfixId}";
        var uncheckedDetail = await lead.GetFromJsonAsync<JsonElement>(hotfixPath);
        Assert.Equal("HOTFIX", uncheckedDetail.GetProperty("mode").GetString());
        Assert.Equal(JsonValueKind.Null, uncheckedDetail.GetProperty("completedAt").ValueKind);
        Assert.Empty(uncheckedDetail.GetProperty("questions").EnumerateArray());
        var uncheckedSafe = await observer.GetFromJsonAsync<JsonElement>(hotfixPath);
        Assert.Equal("HOTFIX", uncheckedSafe.GetProperty("mode").GetString()); Assert.False(uncheckedSafe.TryGetProperty("review", out _));
        Assert.False(uncheckedSafe.TryGetProperty("questions", out _));
        Assert.Equal(new[] { "id", "mode", "summary", "title" }, uncheckedSafe.EnumerateObject().Select(x => x.Name).Order().ToArray());
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(reviewedPath)).StatusCode); // Management alone grants no details.
        // Newest timestamp first; the older two submissions share a clock tick and are ordered by UUID.
        var listUrl = $"/api/v1/organizations/{company}/projects/{project}/reports";
        var ids = new List<Guid>();
        string? next = null;
        do
        {
            var slice = await observer.GetFromJsonAsync<JsonElement>(listUrl + "?limit=1" + (next is null ? "" : "&cursor=" + next));
            ids.Add(Assert.Single(slice.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
            next = slice.TryGetProperty("nextCursor", out var token) ? token.GetString() : null;
            if (ids.Count == 1)
            {
                Assert.NotNull(next);
                Assert.Equal(HttpStatusCode.BadRequest, (await lead.GetAsync(listUrl + "?cursor=" + next)).StatusCode);
            }
            Assert.InRange(ids.Count, 1, 3);
        } while (next is not null);
        Assert.Equal(new[] { hotfixId }.Concat(new[] { payload.Id, reviewedId }.Order()).ToArray(), ids.ToArray());
        // A v1 cursor with a real visible ID but a nonmatching timestamp is still invalid.
        var stale = Sensei.BuildingBlocks.Api.HttpContract.Page(new[] { hotfixId, reviewedId }, 1, null,
            $"work-reports:{company}:{project}:{people[3].Id}:Observer", _ => receipt.SubmittedAt.ToString("O"), id => id).NextCursor;
        var staleResult = await observer.GetAsync(listUrl + "?cursor=" + stale);
        Assert.Equal(HttpStatusCode.BadRequest, staleResult.StatusCode);
        Assert.Equal("invalid_cursor", (await staleResult.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var list = await observer.GetFromJsonAsync<JsonElement>($"/api/v1/organizations/{company}/projects/{project}/reports");
        var uncheckedListRow = list.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == hotfixId);
        Assert.Equal("HOTFIX", uncheckedListRow.GetProperty("mode").GetString());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var invalid = reviewed with { Review = reviewed.Review! with { Findings = [reviewed.Review.Findings[0] with { Resolution = "Fixed" }] } };
            await Assert.ThrowsAsync<ArgumentException>(() => scope.ServiceProvider.GetRequiredService<WorkReportService>().Submit(people[0].Id, invalid, default));
        }
        using var manager = await Login(factory, people[4]);
        var csrf = await manager.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        manager.DefaultRequestHeaders.Remove("X-CSRF-Token"); manager.DefaultRequestHeaders.Add("X-CSRF-Token", csrf.GetProperty("token").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"/api/v1/organizations/{company}/employees/{people[0].Id}/offboard", null)).StatusCode);
        Assert.False((await lead.GetFromJsonAsync<JsonElement>(path)).GetProperty("authorActive").GetBoolean());
        clock.Now = receipt.DetailsExpireAt.AddTicks(-1);
        using var futureLead = await Login(factory, people[1]);
        Assert.Equal(payload.Questions[0].Answer, (await futureLead.GetFromJsonAsync<JsonElement>(path)).GetProperty("questions")[0].GetProperty("answer").GetString());
        clock.Now = receipt.DetailsExpireAt;
        var expired = await futureLead.GetFromJsonAsync<JsonElement>(path);
        Assert.True(expired.GetProperty("detailsExpired").GetBoolean()); Assert.Equal(JsonValueKind.Null, expired.GetProperty("questions").ValueKind);
        Assert.Equal(payload.Presentation.Summary, expired.GetProperty("summary").GetString());
        var retained = await futureLead.GetFromJsonAsync<JsonElement>(reviewedPath);
        Assert.Equal(JsonValueKind.Null, retained.GetProperty("fileChanges").ValueKind);
        Assert.Equal(JsonValueKind.Null, retained.GetProperty("questions").ValueKind);
        Assert.Equal(reviewed.Review!.Findings[0].Explanation, retained.GetProperty("review").GetProperty("findings")[0].GetProperty("explanation").GetString());
        Assert.Equal("HOTFIX", (await futureLead.GetFromJsonAsync<JsonElement>(hotfixPath)).GetProperty("mode").GetString());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<WorkReportService>(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            clock.Now = clock.Now.AddMinutes(1); // The last report was submitted one minute later.
            Assert.Equal(3, await service.Cleanup(default)); Assert.Equal(0, await service.Cleanup(default));
            Assert.True(await db.Set<WorkReport>().AnyAsync(x => x.Id == payload.Id));
            Assert.False(await db.Set<WorkReportDetails>().AnyAsync(x => x.ReportId == payload.Id));
            var row = await db.Set<WorkReport>().SingleAsync(x => x.Id == reviewedId);
            Assert.Equal(ReportCardContract.Digest(reviewed), row.Digest);
            Assert.DoesNotContain(payload.Questions[0].Answer, row.Review!);
            Assert.DoesNotContain(payload.Questions[0].Criterion, row.Review!);
            Assert.DoesNotContain(payload.Questions[0].Feedback, row.Review!);
            Assert.Equal(3, JsonSerializer.Deserialize<FinalReportReview>(row.Review!, ReportCardContract.Json)!.Revision);
            db.Remove(await db.Set<RepositoryAssignment>().SingleAsync(x => x.ProjectId == project && x.OwnerId == people[1].Id)); await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await futureLead.GetAsync(path)).StatusCode);
    }
}
