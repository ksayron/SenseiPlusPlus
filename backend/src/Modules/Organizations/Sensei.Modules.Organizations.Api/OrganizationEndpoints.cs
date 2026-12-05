using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;
using Sensei.Client.Contracts;

namespace Sensei.Modules.Organizations.Api;

public sealed record OrganizationInput(string Name);
public sealed record ProjectInput(string Name, string Summary);
public sealed record MembershipInput(ProjectRole Role);
public sealed record RepositoryInput(string Name, string Remote);
public sealed record OrganizationResource(Guid Id, string Name, bool IsManager, string VersionToken);
public sealed record ProjectResource(Guid Id, string Name, string Summary, ProjectRole? Role, string VersionToken);
public sealed record RepositoryResource(Guid Id, string Name, string Remote, string VersionToken, DateTimeOffset? PermissionExpiresAt);
public sealed record ReviewRulesResource(ProjectReviewRules Rules, string VersionToken);

public static class OrganizationEndpoints
{
    private static OrganizationResource Map(OrganizationView x) => new(x.Id, x.Name, x.IsManager, HttpContract.VersionToken(x.Version));
    private static ProjectResource Map(ProjectView x) => new(x.Id, x.Name, x.Summary, x.Role, HttpContract.VersionToken(x.Version));
    private static RepositoryResource Map(RepositoryView x) => new(x.Id, x.Name, x.Remote, HttpContract.VersionToken(x.Version), x.PermissionExpiresAt);
    private static IResult ProjectResult(HttpContext c, ProjectView value) => HttpContract.OkVersioned(c.Response, Map(value), value.Version);

    public static IEndpointRouteBuilder MapOrganizationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var g = endpoints.MapGroup("/api/v1/organizations").RequireAuthorization().WithTags("Organizations").WithMetadata(new WorkAccountEndpoint())
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404);
        g.MapGet("/current", async (HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.Current(c.OwnerId(), ct); return HttpContract.OkVersioned(c.Response, Map(value), value.Version); }).WithName("GetCurrentOrganization").Produces<OrganizationResource>();
        g.MapGet("/{organization:guid}", async (Guid organization, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.Current(c.OwnerId(), ct); if (value.Id != organization) throw new ResourceNotFoundException(); return HttpContract.OkVersioned(c.Response, Map(value), value.Version); }).WithName("GetOrganization").Produces<OrganizationResource>();
        g.MapPut("/{organization:guid}", async (Guid organization, OrganizationInput body, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.Rename(c.OwnerId(), organization, body.Name, HttpContract.RequireVersion(c.Request), ct); return HttpContract.OkVersioned(c.Response, Map(value), value.Version); }).WithName("UpdateOrganization").Produces<OrganizationResource>();
        g.MapGet("/{organization:guid}/employees", async (Guid organization, Guid? project, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await s.Employees(c.OwnerId(), organization, project, ct), limit, cursor, $"employees:{c.OwnerId()}:{organization}:{project}", x => x.Id.ToString(), x => x.Id))).WithName("ListOrganizationEmployees").Produces<PageEnvelope<EmployeeView>>();
        var projects = g.MapGroup("/{organization:guid}/projects");
        projects.MapGet("/{project:guid}/review-rules", async (Guid organization, Guid project, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.ReviewRules(c.OwnerId(), organization, project, ct); return HttpContract.OkVersioned(c.Response, new ReviewRulesResource(value.Rules, HttpContract.VersionToken(value.Version)), value.Version); })
            .WithName("GetProjectReviewRules").Produces<ReviewRulesResource>();
        projects.MapPut("/{project:guid}/review-rules", async (Guid organization, Guid project, ReviewRulesSettings body, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.SaveReviewRules(c.OwnerId(), organization, project, body, HttpContract.RequireVersion(c.Request), ct); return HttpContract.OkVersioned(c.Response, new ReviewRulesResource(value.Rules, HttpContract.VersionToken(value.Version)), value.Version); })
            .WithName("SaveProjectReviewRules").Produces<ReviewRulesResource>();
        projects.MapGet("/{project:guid}/review-rules/history", async (Guid organization, Guid project, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await s.ReviewRulesHistory(c.OwnerId(), organization, project, ct), limit, cursor, $"review-rules:{c.OwnerId()}:{organization}:{project}", x => x.Revision.ToString("D10"), x => Guid.Parse($"00000000-0000-0000-0000-{x.Revision:D12}"))))
            .WithName("ListProjectReviewRulesHistory").Produces<PageEnvelope<ProjectReviewRules>>();
        projects.MapGet("/", async (Guid organization, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            Results.Ok(HttpContract.Page((await s.Projects(c.OwnerId(), organization, ct)).Select(Map).ToArray(), limit, cursor, $"projects:{c.OwnerId()}:{organization}", x => x.Id.ToString(), x => x.Id))).WithName("ListOrganizationProjects").Produces<PageEnvelope<ProjectResource>>();
        projects.MapPost("/", async (Guid organization, ProjectInput body, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.CreateProject(c.OwnerId(), organization, body.Name, body.Summary, ct); return HttpContract.CreatedVersioned(c.Response, $"/api/v1/organizations/{organization}/projects/{value.Id}", Map(value), value.Version); }).WithName("CreateOrganizationProject").Produces<ProjectResource>(201);
        projects.MapGet("/{project:guid}", async (Guid organization, Guid project, HttpContext c, IOrganizationService s, CancellationToken ct) => ProjectResult(c, await s.Project(c.OwnerId(), organization, project, ct))).WithName("GetOrganizationProject").Produces<ProjectResource>();
        projects.MapPut("/{project:guid}", async (Guid organization, Guid project, ProjectInput body, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            ProjectResult(c, await s.UpdateProject(c.OwnerId(), organization, project, body.Name, body.Summary, HttpContract.RequireVersion(c.Request), ct))).WithName("UpdateOrganizationProject").Produces<ProjectResource>();
        projects.MapGet("/{project:guid}/members", async (Guid organization, Guid project, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await s.Members(c.OwnerId(), organization, project, ct), limit, cursor, $"project-members:{c.OwnerId()}:{organization}:{project}", x => x.Id.ToString(), x => x.Id))).WithName("ListProjectMembers").Produces<PageEnvelope<MembershipView>>();
        projects.MapPut("/{project:guid}/members/{owner:guid}", async (Guid organization, Guid project, Guid owner, MembershipInput body, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            ProjectResult(c, await s.AssignMember(c.OwnerId(), organization, project, owner, body.Role, HttpContract.RequireVersion(c.Request), ct))).WithName("AssignProjectMember").Produces<ProjectResource>();
        projects.MapDelete("/{project:guid}/members/{owner:guid}", async (Guid organization, Guid project, Guid owner, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            ProjectResult(c, await s.RemoveMember(c.OwnerId(), organization, project, owner, HttpContract.RequireVersion(c.Request), ct))).WithName("RemoveProjectMember").Produces<ProjectResource>();
        projects.MapGet("/{project:guid}/repository-links", async (Guid organization, Guid project, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await s.RepositoryLinks(c.OwnerId(), organization, project, ct), limit, cursor, $"repository-links:{c.OwnerId()}:{organization}:{project}", x => x.Id.ToString(), x => x.Id))).WithName("ListProjectRepositoryLinks").Produces<PageEnvelope<RepositoryLinkView>>();
        projects.MapPut("/{project:guid}/repository-links/{repository:guid}", async (Guid organization, Guid project, Guid repository, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            ProjectResult(c, await s.LinkRepository(c.OwnerId(), organization, project, repository, true, HttpContract.RequireVersion(c.Request), ct))).WithName("LinkProjectRepository").Produces<ProjectResource>();
        projects.MapGet("/{project:guid}/repository-options", async (Guid organization, Guid project, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await s.RepositoryOptions(c.OwnerId(), organization, project, ct), limit, cursor, $"repository-options:{c.OwnerId()}:{organization}:{project}", x => x.Id.ToString(), x => x.Id))).WithName("ListProjectRepositoryOptions").Produces<PageEnvelope<RepositoryLinkView>>();
        projects.MapGet("/{project:guid}/repositories/{repository:guid}/access", async (Guid organization, Guid project, Guid repository, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(HttpContract.Page(await s.RepositoryAccess(c.OwnerId(), organization, project, repository, ct), limit, cursor,
                $"repository-access:{c.OwnerId()}:{organization}:{project}:{repository}", x => x.Id.ToString(), x => x.Id));
        }).WithName("ListProjectRepositoryAccess").Produces<PageEnvelope<RepositoryAccessView>>();
        projects.MapDelete("/{project:guid}/repository-links/{repository:guid}", async (Guid organization, Guid project, Guid repository, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            ProjectResult(c, await s.LinkRepository(c.OwnerId(), organization, project, repository, false, HttpContract.RequireVersion(c.Request), ct))).WithName("UnlinkProjectRepository").Produces<ProjectResource>();
        projects.MapPut("/{project:guid}/repositories/{repository:guid}/members/{owner:guid}", async (Guid organization, Guid project, Guid repository, Guid owner, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            ProjectResult(c, await s.AssignRepository(c.OwnerId(), organization, project, repository, owner, true, HttpContract.RequireVersion(c.Request), ct))).WithName("AssignProjectRepository").Produces<ProjectResource>();
        projects.MapDelete("/{project:guid}/repositories/{repository:guid}/members/{owner:guid}", async (Guid organization, Guid project, Guid repository, Guid owner, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            ProjectResult(c, await s.AssignRepository(c.OwnerId(), organization, project, repository, owner, false, HttpContract.RequireVersion(c.Request), ct))).WithName("RevokeProjectRepository").Produces<ProjectResource>();
        projects.MapGet("/{project:guid}/repositories", async (Guid organization, Guid project, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            Results.Ok(HttpContract.Page((await s.Repositories(c.OwnerId(), organization, project, ct)).Select(Map).ToArray(), limit, cursor, $"project-repositories:{c.OwnerId()}:{organization}:{project}", x => x.Id.ToString(), x => x.Id))).WithName("ListAccessibleProjectRepositories").Produces<PageEnvelope<RepositoryResource>>();
        projects.MapGet("/{project:guid}/repositories/{repository:guid}", async (Guid organization, Guid project, Guid repository, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.Repository(c.OwnerId(), organization, project, repository, ct); return HttpContract.OkVersioned(c.Response, Map(value), value.Version); }).WithName("GetAccessibleProjectRepository").Produces<RepositoryResource>();
        var repos = g.MapGroup("/{organization:guid}/repositories");
        repos.MapGet("/", async (Guid organization, int? limit, string? cursor, HttpContext c, IOrganizationService s, CancellationToken ct) =>
            Results.Ok(HttpContract.Page((await s.RegisteredRepositories(c.OwnerId(), organization, ct)).Select(Map).ToArray(), limit, cursor, $"registered-repositories:{c.OwnerId()}:{organization}", x => x.Id.ToString(), x => x.Id))).WithName("ListRegisteredRepositories").Produces<PageEnvelope<RepositoryResource>>();
        repos.MapPost("/", async (Guid organization, RepositoryInput body, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.RegisterRepository(c.OwnerId(), organization, body.Name, body.Remote, ct); return HttpContract.CreatedVersioned(c.Response, $"/api/v1/organizations/{organization}/repositories/{value.Id}", Map(value), value.Version); }).WithName("RegisterOrganizationRepository").Produces<RepositoryResource>(201);
        repos.MapGet("/{repository:guid}", async (Guid organization, Guid repository, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.GetRegisteredRepository(c.OwnerId(), organization, repository, ct); return HttpContract.OkVersioned(c.Response, Map(value), value.Version); }).WithName("GetRegisteredRepository").Produces<RepositoryResource>();
        repos.MapPut("/{repository:guid}", async (Guid organization, Guid repository, OrganizationInput body, HttpContext c, IOrganizationService s, CancellationToken ct) =>
        { var value = await s.RenameRepository(c.OwnerId(), organization, repository, body.Name, HttpContract.RequireVersion(c.Request), ct); return HttpContract.OkVersioned(c.Response, Map(value), value.Version); }).WithName("RenameOrganizationRepository").Produces<RepositoryResource>();
        return endpoints;
    }
}
