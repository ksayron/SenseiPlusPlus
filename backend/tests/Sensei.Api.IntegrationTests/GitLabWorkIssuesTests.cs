using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.GitLab;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class GitLabIntegrationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Work_issues_use_current_actor_provider_access_and_project_scope(bool group)
    {
        await using var h = new Harness(fixture.ConnectionString);
        await h.Seed();
        using var manager = await h.Login(0);
        using var employee = await h.Login(1);
        using var disconnected = await h.Login(2);
        await h.Configure(manager);
        Assert.Contains("connected", await h.Connect(manager, 0));
        Assert.Contains("connected", await h.Connect(employee, 1, 102));

        var project = ProductProject.Create(h.Company, "Visible project", "", h.Clock.Now);
        await using (var scope = h.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            db.Add(project);
            await db.SaveChangesAsync();
        }
        var mapping = group ? new GitLabImportInput(GroupMappings: [new("gavriki", project.Id)])
            : new GitLabImportInput([new(4321, project.Id)]);
        await Good(await manager.PostAsJsonAsync(h.Base + "/repository-import", mapping));
        (int Catalog, int Graph, int Membership, int Issues) Calls() =>
            (h.Remote.CatalogCalls, h.Remote.GraphCalls, h.Remote.MemberCalls, h.Remote.IssueCalls);
        h.Remote.CatalogCalls = h.Remote.GraphCalls = h.Remote.MemberCalls = h.Remote.IssueCalls = 0;
        var discovered = await employee.GetFromJsonAsync<GitLabProjectDiscovery>(h.Base + "/project-discovery");
        var repo = Assert.Single(Assert.Single(discovered!.Projects).Repositories);
        var url = h.Base + $"/projects/{project.Id}/issues?instance={repo.InstanceId}&repository={repo.Id}&mine=true&page=1";
        Assert.Equal((1, 1, 1, 0), Calls());
        var scopeUrl = h.Base + $"/project-discovery?project={project.Id}";
        var overview = await employee.GetFromJsonAsync<GitLabProjectDiscovery>(scopeUrl);
        Assert.Null(overview!.InitialIssues);
        Assert.Equal((2, 2, 2, 0), Calls());
        var initialUrl = scopeUrl + "&firstIssues=true";
        var initial = await employee.GetFromJsonAsync<GitLabProjectDiscovery>(initialUrl);
        Assert.Equal("Watchlist", Assert.Single(initial!.InitialIssues!).Title);
        Assert.Equal((3, 3, 3, 1), Calls());
        var foreign = await employee.GetFromJsonAsync<GitLabProjectDiscovery>(h.Base + $"/project-discovery?project={Guid.NewGuid()}&firstIssues=true");
        Assert.Empty(foreign!.Projects);
        Assert.Null(foreign.InitialIssues);
        Assert.Equal((3, 3, 3, 1), Calls());
        var hidden = await disconnected.GetFromJsonAsync<GitLabProjectDiscovery>(initialUrl);
        Assert.False(hidden!.Connected);
        Assert.Null(hidden.InitialIssues);
        Assert.Equal((3, 3, 3, 1), Calls());
        using var response = await employee.GetAsync(url);
        await Good(response);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var payload = await response.Content.ReadAsStringAsync();
        foreach (var excluded in new[] { "Wrong project", "Private description", "Closed issue", "not-in-projection", "wrong-host", "access-" })
            Assert.DoesNotContain(excluded, payload);
        var item = Assert.Single((await response.Content.ReadFromJsonAsync<GitLabWorkIssue[]>())!);
        Assert.Equal("employee102", Assert.Single(item.Assignees));
        Assert.Equal("https://gitlab.com/gavriki/sensei-integration-demo/-/issues/4", item.Url);
        Assert.Equal("Watchlist", item.Title);
        Assert.Equal(2, (await employee.GetFromJsonAsync<GitLabWorkIssue[]>(url.Replace("mine=true", "mine=false")))!.Length);
        Assert.Empty((await employee.GetFromJsonAsync<GitLabWorkIssue[]>(url.Replace("page=1", "page=2")))!);
        Assert.Equal((6, 6, 6, 4), Calls());
        Assert.Equal(HttpStatusCode.BadRequest, (await employee.GetAsync(url.Replace("page=1", "page=0"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await disconnected.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(url.Replace(project.Id.ToString(), Guid.NewGuid().ToString()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(url.Replace(repo.InstanceId.ToString(), Guid.NewGuid().ToString()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(url.Replace("repository=4321", "repository=51"))).StatusCode);
        h.Remote.Member = false;
        var denied = await employee.GetFromJsonAsync<GitLabProjectDiscovery>(initialUrl);
        Assert.Empty(denied!.Projects);
        Assert.Null(denied.InitialIssues);
        Assert.Equal(4, h.Remote.IssueCalls);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(url)).StatusCode);
        h.Remote.Member = true;
        h.Remote.Download = false;
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(url)).StatusCode);
        h.Remote.Download = true;
        h.Remote.ProjectId++;
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(url)).StatusCode);
        h.Remote.Outage = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await employee.GetAsync(url)).StatusCode);
        Assert.DoesNotContain(await h.Rows<RepositoryAssignment>(), x => x.OrganizationId == h.Company);
        Assert.DoesNotContain(await h.Rows<ProjectMembership>(), x => x.OrganizationId == h.Company);
    }
}
