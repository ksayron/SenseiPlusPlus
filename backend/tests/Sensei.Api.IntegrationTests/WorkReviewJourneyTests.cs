using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.ModelConnections;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;
using Sensei.LocalAgent.Tests;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class AccountLinkIntegrationTests
{
    // Route every application request through TestServer; only the external model is scripted.
    private sealed class ReviewGateway(HttpMessageHandler server, Guid concept) : DelegatingHandler(server)
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.Host != "model.test")
            {
                var res = await base.SendAsync(request, ct);
                if (!res.IsSuccessStatusCode && !(res.StatusCode == HttpStatusCode.Forbidden && request.RequestUri.AbsolutePath == "/api/v1/agent/work-knowledge/linked"))
                    Assert.Fail($"{request.RequestUri.AbsolutePath}: {res.StatusCode} {await res.Content.ReadAsStringAsync(ct)}");
                return res;
            }
            Calls++;
            var messages = (await request.Content!.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("messages");
            var instruction = messages[0].GetProperty("content").GetString()!;
            using var data = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
            object result;
            if (instruction.StartsWith("Review the supplied"))
                result = new { findings = Array.Empty<object>(), limitations = new[] { "Synthetic change only." }, contextRequests = Array.Empty<object>() };
            else if (instruction.StartsWith("Prepare two"))
                result = new { work = new ReportPresentation("Test filter", "Applied filtering before pagination."), personal = new ReportPresentation("Filtering", "Applied filtering before pagination.") };
            else if (instruction.StartsWith("You are finishing"))
                result = new { concepts = new[] { new { conceptId = concept, newValue = .7, state = "Changed", feedback = "Correct filtering order with limited evidence." } } };
            else if (instruction.StartsWith("Assess"))
                result = new { results = data.RootElement.GetProperty("questions").EnumerateArray().Select(q => new { id = q.GetProperty("id").GetString(), score = .75, feedback = "Correct filter reasoning." }) };
            else
            {
                var line = data.RootElement.GetProperty("stagedLines").EnumerateArray().First(x => x.GetProperty("text").GetString()!.StartsWith("+return")).GetProperty("id").GetInt32();
                result = new { title = "Filtering order", questions = Enumerable.Range(1,4).Select(i => new { id = i.ToString(), conceptId = concept, prompt = $"Explain filtering case {i}", codeLine = line, rubric = "It filters before pagination." }) };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { message = new { content = JsonSerializer.Serialize(result) }, finish_reason = "stop" } } }) };
        }
    }

    [Fact]
    public async Task Work_review_reaches_linked_Personal_but_changes_values_only_after_apply()
    {
        await using var h = new Harness(fixture.ConnectionString);
        await h.Init(); await h.Link(); await h.Enable();
        await using var scope = h.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var now = DateTimeOffset.UtcNow;
        var developer = await db.Set<UserAccount>().SingleAsync(x => x.Id == h.Work);
        var project = ProductProject.Create(h.Company, "Synthetic project", "", now);
        var repo = RegisteredRepository.Register(h.Company, "Synthetic repo", "https://gitlab.com/example/repository.git", now);
        db.AddRange(project, repo, ProjectRepository.Link(h.Company, project.Id, repo.Id),
            ProjectMembership.Assign(h.Company, project.Id, h.Work, ProjectRole.Developer),
            ProjectMembership.Assign(h.Company, project.Id, h.Manager, ProjectRole.Lead),
            RepositoryAssignment.Assign(h.Company, project.Id, repo.Id, h.Work),
            RepositoryAssignment.Assign(h.Company, project.Id, repo.Id, h.Manager),
            new CompanyModelConnection { OrganizationId = h.Company, Endpoint = "https://model.test/v1/chat/completions", Model = "fixture", Enabled = true, RecipientRevision = 1, CredentialRevision = 1, ProtectedKey = scope.ServiceProvider.GetRequiredService<ModelCredentialProtection>().Protect(h.Company, "work-model-secret-fixture") });
        await db.SaveChangesAsync();
        using var agent = await WorkReportIntegrationTests.Agent(h.Factory, developer, true, Password);
        using var f = new AgentFixture();
        f.Run("remote","add","origin","https://gitlab.com/example/repository.git");
        f.Write("Filter.cs","return items.Where(x => x.Active).Take(20);\n"); f.Run("add","Filter.cs");
        var store = new SyncStore(f.Store, f.StateRoot, true);
        store.Connection(new("https://localhost/", h.Work, "Work developer", agent.DefaultRequestHeaders.Authorization!.Parameter!, "unused", now.AddMinutes(10), false, true, h.Company));
        var account = new SubmissionService(store, new AgentConnection(work:true));
        using var gateway = new ReviewGateway(h.Factory.Server.CreateHandler(), h.Concept);
        var service = new CodeQuizService(f.Store, account, work: new(f.Store, account, new(gateway)));
        var preview = await service.Preview(f.RepositoryRoot, default);
        var reviews = new CodeReviewService(f.Store, account, service);
        var run = await reviews.Start(preview.Root, preview.Fingerprint, new(project.Id, repo.Id, 1), preview.Review, default);
        run = await reviews.Run(run.Id, run.Revision, false, default, prepareQuestions:true);
        Assert.True(run.Stage == "Done", $"{run.Stage}: {run.Error}");
        var quiz = await reviews.Questions(run.Id, default);
        Assert.Equal(4, quiz.Questions.Length);
        quiz = service.Answers(quiz, quiz.Revision, quiz.Questions.ToDictionary(q => q.Id, _ => "Filter before taking the first page to avoid missing active items."), false);
        quiz = await service.Grade(quiz, default);
        Assert.All(quiz.Questions, q => Assert.Equal(.75, q.Score));
        var reports = new CodeReportService(f.Store, account, service, gateway);
        await reports.Generate(quiz, default);
        var payload = JsonSerializer.SerializeToElement(await reports.Preview(quiz, "Work", default), ReportCardContract.Json);
        await reports.Send(quiz, "Work", payload.GetProperty("digest").GetString()!, default);
        var card = await Get(h.ManagerClient, $"/api/v1/organizations/{h.Company}/projects/{project.Id}/reports/{quiz.Id}");
        Assert.Equal(4, card.GetProperty("questions").GetArrayLength());
        const string history = "/api/v1/work-knowledge/reports";
        Assert.Equal(0, (await Get(h.PersonalClient, history)).GetProperty("items").GetArrayLength());
        Assert.Null(await h.Value());
        var fullWork = store.ReadConnection()!;
        using var modelOnly = await WorkReportIntegrationTests.Agent(h.Factory, developer, false, Password);
        store.Connection(fullWork with { AccessToken = modelOnly.DefaultRequestHeaders.Authorization!.Parameter! });
        Assert.Equal("work_report_sign_in_again_required", (await Assert.ThrowsAsync<AgentException>(
            () => reports.PrepareLinkedKnowledge(quiz, 1, default))).Code);
        store.Connection(fullWork);
        await reports.PrepareLinkedKnowledge(quiz, 1, default);
        Assert.Equal(0, (await Get(h.PersonalClient, history)).GetProperty("items").GetArrayLength());
        var view = JsonSerializer.SerializeToElement(reports.View(quiz), ReportCardContract.Json);
        var report = view.GetProperty("privateReport").Deserialize<WorkKnowledgeReport>(WorkKnowledgeContract.Json)!;
        var digest = view.GetProperty("privateDigest").GetString()!;
        await reports.SendLinkedKnowledge(quiz, 1, digest, default);
        await reports.SendLinkedKnowledge(quiz, 1, digest, default);
        var staged = await Get(h.PersonalClient, history);
        var pending = Assert.Single(staged.GetProperty("items").EnumerateArray());
        Assert.Equal(report.Id, pending.GetProperty("id").GetGuid());
        var stagedReport = pending.GetProperty("report").Deserialize<WorkKnowledgeReport>(WorkKnowledgeContract.Json)!;
        Assert.DoesNotContain("Applied filtering before pagination.", pending.GetRawText());
        Assert.DoesNotContain("Correct filtering order with limited evidence.", pending.GetRawText());
        var initialProfile = await Get(h.PersonalClient, "/api/v1/profile");
        var initialValues = await Get(h.PersonalClient, "/api/v1/work-knowledge/values");
        Assert.Null(await h.Value());
        Assert.Equal(0, (await Get(h.OtherClient, history)).GetProperty("items").GetArrayLength());
        var receipt = await Json(await Confirm(h, stagedReport, pending));
        await Ok(await Confirm(h, stagedReport, pending));
        Assert.Equal(.7, await h.Value());
        Assert.Equal(1, (await Get(h.PersonalClient, history)).GetProperty("items").GetArrayLength());
        var applied = await Get(h.PersonalClient, history);
        var profile = await Get(h.PersonalClient, "/api/v1/profile");
        var values = await Get(h.PersonalClient, "/api/v1/work-knowledge/values");
        if (Environment.GetEnvironmentVariable("SENSEI_SYNTHETIC_JOURNEY_EXPORT") is { } export)
            await File.WriteAllTextAsync(export, JsonSerializer.Serialize(new { staged, initialProfile, initialValues, receipt, applied, profile, values, card }));
        Assert.Equal(5, gateway.Calls);
    }
}

