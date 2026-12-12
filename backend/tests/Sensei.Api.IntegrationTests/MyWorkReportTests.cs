using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Reports;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class WorkReportIntegrationTests
{
    [Fact]
    public async Task My_work_reports_are_minimal_paginated_and_owner_scoped_with_current_access()
    {
        var clock = new Clock();
        await using var factory = new Factory(fixture.ConnectionString, clock);
        Guid company, project, repository;
        var owners = new List<UserAccount>();
        var ownNewest = Guid.NewGuid();
        var ownOlder = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
            var org = Organization.Create("My reports fixture", clock.Now);
            db.Add(org); await db.SaveChangesAsync(); company = org.Id;
            for (var i = 0; i < 3; i++)
            {
                var email = $"my-reports-{Guid.NewGuid():N}@example.test";
                var account = i == 2 ? UserAccount.Create(email, "Personal fixture", "en", "en", "UTC", clock.Now)
                    : UserAccount.CreateWork(company, email, "Work fixture", "en", "en", "UTC", clock.Now);
                db.Add(account);
                Assert.True((await users.CreateAsync(new LoginAccount { Id = account.Id, Email = email, UserName = email }, Password)).Succeeded);
                owners.Add(account);
            }
            var p = ProductProject.Create(company, "Demo project", "", clock.Now);
            var r = RegisteredRepository.Register(company, "Visible repository", "https://gitlab.com/fixture/reports.git", clock.Now);
            var noAccess = RegisteredRepository.Register(company, "Hidden repository", "https://gitlab.com/fixture/hidden.git", clock.Now);
            project = p.Id; repository = r.Id;
            db.AddRange(p, r, noAccess, OrganizationManager.Assign(company, owners[0].Id),
                ProjectRepository.Link(company, project, repository), ProjectRepository.Link(company, project, noAccess.Id));
            for (var i = 0; i < 2; i++)
                db.AddRange(ProjectMembership.Assign(company, project, owners[i].Id, i == 0 ? ProjectRole.Lead : ProjectRole.Developer),
                    RepositoryAssignment.Assign(company, project, repository, owners[i].Id));
            WorkReport Row(Guid id, Guid repo, int i, string title, int order, string? context = null) => new()
            {
                Id = id, OrganizationId = company, ProjectId = project, RepositoryId = repo, AuthorId = owners[i].Id,
                Title = title, Summary = "Must not appear in projection", Mode = "HOTFIX", ExternalContext = context,
                SubmittedAt = clock.Now.AddMinutes(order), DetailsExpireAt = clock.Now.AddDays(1),
            };
            db.AddRange(Row(ownNewest, repository, 0, "Own newest", 1), Row(ownOlder, repository, 0, "Own older", 0),
                Row(Guid.NewGuid(), repository, 0, "Hidden context title", 3, "unreadable-protected-context"),
                Row(Guid.NewGuid(), noAccess.Id, 0, "Hidden repository title", 4), Row(Guid.NewGuid(), repository, 1, "Other author title", 2));
            await db.SaveChangesAsync();
        }

        const string endpoint = "/api/v1/work/me/reports?limit=1";
        using var owner = await Login(factory, owners[0]);
        using var other = await Login(factory, owners[1]);
        using var personal = await Login(factory, owners[2]);
        using var response = await owner.GetAsync(endpoint);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl!.NoStore);
        var first = await response.Content.ReadFromJsonAsync<JsonElement>();
        var item = Assert.Single(first.GetProperty("items").EnumerateArray());
        Assert.Equal(new[] { "id", "mode", "projectId", "projectName", "repositoryName", "submittedAt", "title" },
            item.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal(ownNewest, item.GetProperty("id").GetGuid());
        Assert.Equal(project, item.GetProperty("projectId").GetGuid());
        Assert.Equal("Demo project", item.GetProperty("projectName").GetString());
        Assert.Equal("Visible repository", item.GetProperty("repositoryName").GetString());
        Assert.Equal("HOTFIX", item.GetProperty("mode").GetString());
        var url = endpoint + "&cursor=" + Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await personal.GetAsync(endpoint)).StatusCode);
        var next = await owner.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(ownOlder, Assert.Single(next.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, next.GetProperty("nextCursor").ValueKind);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var roles = db.Set<ProjectMembership>().Where(x => x.OrganizationId == company && x.ProjectId == project && x.OwnerId == owners[0].Id);
            await roles.ExecuteDeleteAsync();
        }
        // Even the organization manager cannot retain an author's access after the direct role is removed.
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync(url)).StatusCode);
        var afterRevocation = await owner.GetFromJsonAsync<JsonElement>(endpoint);
        Assert.Empty(afterRevocation.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, afterRevocation.GetProperty("nextCursor").ValueKind);
    }
}

