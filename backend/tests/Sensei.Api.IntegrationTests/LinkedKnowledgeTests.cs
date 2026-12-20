using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.AccountLinks;
using Sensei.Host.ModelConnections;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class AccountLinkIntegrationTests
{
    [Fact]
    public async Task Linked_transfer_requires_live_context_hides_baseline_and_accepts_only_one_private_report()
    {
        await using var h = new Harness(fixture.ConnectionString);
        await h.Init();
        await using var scope = h.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var actor = await db.Set<UserAccount>().SingleAsync(x => x.Id == h.Work);
        var now = DateTimeOffset.UtcNow;
        var project = ProductProject.Create(h.Company, "Synthetic project", "", now);
        var repo = RegisteredRepository.Register(h.Company, "Synthetic repo", "https://gitlab.com/example/repository.git", now);
        db.AddRange(project, repo, ProjectRepository.Link(h.Company, project.Id, repo.Id),
            ProjectMembership.Assign(h.Company, project.Id, h.Work, ProjectRole.Developer),
            RepositoryAssignment.Assign(h.Company, project.Id, repo.Id, h.Work),
            new CompanyCliPolicy { OrganizationId = h.Company, AllowCodexCli = true, Version = 1 },
            new RetainedWorkKnowledge { PersonalId = h.Personal, ConceptId = h.Concept, Value = .3, Version = 3 });
        await db.SaveChangesAsync();
        using var agent = await WorkReportIntegrationTests.Agent(h.Factory, actor, true, Password);
        using var restricted = await WorkReportIntegrationTests.Agent(h.Factory, actor, false, Password);
        const string path = "/api/v1/agent/work-knowledge/linked";
        var input = new LinkedKnowledgeRequest(Guid.NewGuid(), [h.Concept], "cli://codex", h.Work, h.Company,
            project.Id, repo.Id, "codex_cli", 1);
        Assert.False((await h.WorkClient.PostAsJsonAsync(path, input)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await restricted.PostAsJsonAsync(path, input)).StatusCode);
        Assert.Contains("account_link_required", await (await agent.PostAsJsonAsync(path, input)).Content.ReadAsStringAsync());
        await h.Link();
        Assert.Contains("knowledge_transfer_disabled", await (await agent.PostAsJsonAsync(path, input)).Content.ReadAsStringAsync());
        await h.Enable();
        foreach (var bad in new[] { input with { WorkOwnerId = h.Manager }, input with { OrganizationId = Guid.NewGuid() },
            input with { ModelRecipient = "cli://other" }, input with { RecipientRevision = 2 }, input with { RepositoryId = Guid.NewGuid() } })
            Assert.False((await agent.PostAsJsonAsync(path, bad)).IsSuccessStatusCode);
        var access = await Read<LinkedKnowledgeAccess>(await agent.PostAsJsonAsync(path, input));
        Assert.Equal(access.Id, (await Read<LinkedKnowledgeAccess>(await agent.PostAsJsonAsync(path, input))).Id);
        var token = access.Capability;
        var snapshot = await h.Snapshot(token);
        Assert.Equal(new WorkKnowledgeValue(h.Concept, null, 0), Assert.Single(snapshot.Concepts));
        Assert.Equal(snapshot.Id, (await h.Snapshot(token, true)).Id);
        var report = Report(snapshot, .8, snapshot.ReviewId) with {
            SchemaVersion = 2, Model = "Codex CLI", AssessmentPolicy = "work-knowledge-agent-v2",
            Presentation = new("CustomerLedgerV3", "Filter first."),
            Concepts = [new(h.Concept, 0, null, .8, "Changed", "IndexByTenant", "None", false,
                [new("UnderstandingAssessed", "Correct", "None", false)])] };
        foreach (var bad in new[] { "https://private.example.test/internal", "Answer: raw answer", "return items.Filter();", "Synthetic repo", "Link integration" })
            Assert.False((await h.Stage(token, report with { Concepts = [report.Concepts[0] with { Feedback = bad }] })).IsSuccessStatusCode);
        Assert.False((await h.Stage(token, report with { FamilyId = Guid.NewGuid() })).IsSuccessStatusCode);
        var receipt = await Read<WorkKnowledgeReceipt>(await h.Stage(token, report));
        Assert.Equal(WorkKnowledgeContract.Digest(report), receipt.Digest);
        Assert.Equal(receipt, await Read<WorkKnowledgeReceipt>(await h.Stage(token, report)));
        Assert.False((await h.Stage(token, report with { Revision = 2 })).IsSuccessStatusCode);
        Assert.False((await h.Stage(token, report with { Id = Guid.NewGuid() })).IsSuccessStatusCode);
        Assert.Equal(.3, await h.Value());
        var pending = Assert.Single((await Get(h.PersonalClient, "/api/v1/work-knowledge/reports")).GetProperty("items").EnumerateArray());
        foreach (var secret in new[] { "CustomerLedgerV3", "Filter first.", "IndexByTenant", "private.example.test" })
            Assert.DoesNotContain(secret, pending.GetRawText());
        var actual = report with {
            Presentation = new("Knowledge assessment", "Concepts assessed during a code review."),
            Concepts = [report.Concepts[0] with { BaseVersion = 3, PreviousValue = .3, Feedback = "Independent assessment." }] };
        Assert.NotEqual(receipt.Digest, pending.GetProperty("digest").GetString());
        Assert.Equal(WorkKnowledgeContract.Digest(actual), pending.GetProperty("digest").GetString());
        await Ok(await Confirm(h, actual, pending));
        Assert.Equal(.8, await h.Value());
        Assert.Equal("Applied", (await Read<WorkKnowledgeReceipt>(await h.Stage(token, report))).State);
        var authorization = await db.Set<KnowledgeReviewAuthorization>().SingleAsync(x => x.Id == access.Id);
        authorization.ExpiresAt = now.AddHours(-1);
        await db.SaveChangesAsync();
        var renewal = await Read<LinkedKnowledgeAccess>(await agent.PostAsJsonAsync(path, input with { PriorAuthorizationId = access.Id }));
        Assert.NotEqual(token, renewal.Capability);
        Assert.Equal(snapshot.Id, (await h.Snapshot(renewal.Capability)).Id);
        Assert.False((await h.Stage(token, report)).IsSuccessStatusCode);
        token = renewal.Capability;
        Assert.Equal("Applied", (await Read<WorkKnowledgeReceipt>(await h.Stage(token, report))).State);
        var policy = await db.Set<KnowledgeTransferPolicy>().SingleAsync(x => x.OrganizationId == h.Company);
        policy.Enabled = false;
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Stage(token, report)).StatusCode);
    }
}
