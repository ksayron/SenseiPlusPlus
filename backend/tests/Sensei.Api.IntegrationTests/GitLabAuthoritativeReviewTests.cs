using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.GitLab;
using Sensei.Host.ModelConnections;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class GitLabIntegrationTests
{
    [Fact]
    public async Task GitLab_authoritative_review_routes_follow_employee_access_without_duplicate_grants()
    {
        await using var h=new Harness(fixture.ConnectionString); await h.Seed();
        using var manager=await h.Login(0); using var employee=await h.Login(1);
        using var observer=await h.Login(2);
        await h.Configure(manager);
        Assert.Contains("connected",await h.Connect(manager,0,101));
        Assert.Contains("connected",await h.Connect(employee,1,102));
        Assert.Contains("connected",await h.Connect(observer,2,103));

        var project=ProductProject.Create(h.Company,"Scoped review fixture","",h.Clock.Now);
        var legacy=RegisteredRepository.Register(h.Company,"Legacy repository","https://github.com/example/legacy.git",h.Clock.Now);
        await using(var scope=h.Factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            db.AddRange(project,legacy); await db.SaveChangesAsync();
            db.AddRange(ProjectRepository.Link(h.Company,project.Id,legacy.Id),
                ProjectMembership.Assign(h.Company,project.Id,h.Users[1].Id,ProjectRole.Developer),
                ProjectMembership.Assign(h.Company,project.Id,h.Users[2].Id,ProjectRole.Observer),
                new CompanyModelConnection{OrganizationId=h.Company,Endpoint="https://model.example.test",Model="synthetic-review-model"});
            await db.SaveChangesAsync();
        }
        await Good(await manager.PostAsJsonAsync(h.Base+"/repository-import",new GitLabImportInput([new(4321,project.Id)])));
        Assert.DoesNotContain(await h.Rows<RepositoryAssignment>(),x=>x.ProjectId==project.Id);
        using var dev=await WorkReportIntegrationTests.Agent(h.Factory,h.Users[1],true,"GitLab-Test-Password1!");
        using var watcher=await WorkReportIntegrationTests.Agent(h.Factory,h.Users[2],true,"GitLab-Test-Password1!");
        using var outsider=await WorkReportIntegrationTests.Agent(h.Factory,h.Users[0],true,"GitLab-Test-Password1!");
        var path=$"/api/v1/agent/work/organizations/{h.Company}/projects/{project.Id}/repositories";
        const string choices="/api/v1/agent/work/repositories", send="/api/v1/agent/work/reports";
        var metadata=$"{path}/{h.Repository}/model-connection";
        async Task CheckHidden(HttpResponseMessage r)
        {
            Assert.Contains(r.StatusCode,new[]{HttpStatusCode.Forbidden,HttpStatusCode.NotFound});
            var body=await r.Content.ReadAsStringAsync();
            Assert.DoesNotContain("synthetic-review-model",body);
            Assert.DoesNotContain("gavriki/sensei-integration-demo",body);
        }
        var available=(await dev.GetFromJsonAsync<WorkRepositoryChoice[]>(choices))!;
        Assert.Equal(h.Repository,Assert.Single(available).RepositoryId);
        var model=await dev.GetFromJsonAsync<WorkModelMetadata>(metadata);
        Assert.Equal("synthetic-review-model",model!.Model);
        await CheckHidden(await dev.GetAsync($"{path}/{legacy.Id}/model-connection"));
        var reviewed=WorkReportIntegrationTests.Payload(h.Company,project.Id,h.Repository);
        var hotId=Guid.NewGuid();
        var hotfix=reviewed with {Id=hotId,CheckId=hotId,SchemaVersion=2,Mode="HOTFIX",Model="",Assisted=false,AnswerAware=false,CompletedAt=default,Questions=[],Review=null};
        await Good(await dev.PostAsJsonAsync(send,reviewed)); await Good(await dev.PostAsJsonAsync(send,hotfix));
        foreach(var noRole in new[]{watcher,outsider})
        {
            Assert.Empty((await noRole.GetFromJsonAsync<WorkRepositoryChoice[]>(choices))!);
            await CheckHidden(await noRole.GetAsync(metadata));
            await CheckHidden(await noRole.PostAsJsonAsync(send,hotfix));
        }

        // Sync a revoked GitLab membership while the same five-minute agent bearer is still valid.
        h.Remote.Member=false;
        var before=h.Remote.GraphCalls;
        Assert.Equal(Sensei.Modules.Organizations.Application.ExternalRepositoryDecision.Denied,await h.Permission(true));
        Assert.Empty((await dev.GetFromJsonAsync<WorkRepositoryChoice[]>(choices))!);
        Assert.True(h.Remote.GraphCalls>before);
        await CheckHidden(await dev.GetAsync(metadata));
        await CheckHidden(await dev.PostAsJsonAsync(send,reviewed));
        await CheckHidden(await dev.PostAsJsonAsync(send,hotfix));
    }
}
