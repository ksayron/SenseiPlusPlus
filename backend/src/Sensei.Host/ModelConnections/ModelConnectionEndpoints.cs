using Sensei.BuildingBlocks.Api;
using Sensei.Host.Authentication;
using Sensei.Client.Contracts;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Learning.Domain;
using Microsoft.EntityFrameworkCore;

namespace Sensei.Host.ModelConnections;

public static class ModelConnectionEndpoints
{
    public static IServiceCollection AddCompanyModelConnections(this IServiceCollection services)
    {
        services.AddSingleton<ModelCredentialProtection>();
        services.AddScoped<CompanyModelService>();
        return services;
    }
    public static void MapCompanyModelConnections(this WebApplication app)
    {
        var work = app.MapGroup("/api/v1/agent/work").RequireAuthorization(AgentOAuth.WorkModelPolicy)
            .WithMetadata(new AgentBearerEndpoint(), new WorkAccountEndpoint());
        work.MapGet("/repositories", async (HttpContext c, IOrganizationService organizations, CancellationToken ct) =>
        {
            var company = await organizations.Current(c.OwnerId(), ct);
            var result = new List<WorkRepositoryChoice>();
            foreach (var project in await organizations.Projects(c.OwnerId(), company.Id, ct))
                foreach (var repository in await organizations.Repositories(c.OwnerId(), company.Id, project.Id, ct))
                    result.Add(new(company.Id, project.Id, project.Name, repository.Id, repository.Name, repository.Remote));
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(result);
        }).WithName("ListWorkAgentRepositories");
        var group = app.MapGroup("/api/v1/organizations/{company:guid}/model-connection")
            .RequireAuthorization().WithMetadata(new WorkAccountEndpoint()).WithTags("Company model connection");
        group.MapGet("", async (Guid company, HttpContext c, CompanyModelService service, CancellationToken ct) =>
        {
            var value = await service.Read(c.OwnerId(), company, ct);
            c.Response.Headers.CacheControl = "no-store";
            c.Response.Headers.ETag = '"' + value.VersionToken + '"';
            return Results.Ok(value);
        }).WithName("GetCompanyModelConnection").Produces<ModelConnectionView>();
        group.MapPut("", async (Guid company, ModelConnectionInput input, HttpContext c, CompanyModelService service, CancellationToken ct) =>
        {
            var value = await service.Configure(c.OwnerId(), company, input, HttpContract.RequireVersion(c.Request), ct);
            c.Response.Headers.CacheControl = "no-store";
            c.Response.Headers.ETag = '"' + value.VersionToken + '"';
            return Results.Ok(value);
        }).RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("ConfigureCompanyModelConnection").Produces<ModelConnectionView>();
        group.MapGet("/codex-cli", async (Guid company, HttpContext c, CompanyModelService service, CancellationToken ct) =>
        {
            var policy = await service.ReadCliPolicy(c.OwnerId(), company, ct);
            c.Response.Headers.CacheControl = "no-store";
            c.Response.Headers.ETag = '"' + policy.VersionToken + '"';
            return Results.Ok(policy);
        }).WithName("GetCompanyCodexPolicy").Produces<CodexPolicyView>();
        group.MapPut("/codex-cli", async (Guid company, CodexPolicyInput input, HttpContext c, CompanyModelService service, CancellationToken ct) =>
        {
            var policy = await service.ConfigureCliPolicy(c.OwnerId(), company, input, HttpContract.RequireVersion(c.Request), ct);
            c.Response.Headers.CacheControl = "no-store";
            c.Response.Headers.ETag = '"' + policy.VersionToken + '"';
            return Results.Ok(policy);
        }).RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("ConfigureCompanyCodexPolicy").Produces<CodexPolicyView>();
        var native = app.MapGroup("/api/v1/agent/work/organizations/{company:guid}/projects/{project:guid}/repositories/{repository:guid}")
            .RequireAuthorization(AgentOAuth.WorkModelPolicy).WithMetadata(new AgentBearerEndpoint(), new WorkAccountEndpoint()).WithTags("Work model access");
        native.MapGet("/model-connection", async (Guid company, Guid project, Guid repository, HttpContext c, CompanyModelService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.Metadata(c.OwnerId(), company, project, repository, ct));
        }).WithName("GetWorkModelConnection").Produces<WorkModelMetadata>();
        native.MapGet("/quiz-context", async (Guid company, Guid project, Guid repository, HttpContext c, CompanyModelService service,
            IOrganizationService organizations, IExternalRepositoryPermissions permissions, SenseiDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var models = await service.QuizModels(c.OwnerId(), company, project, repository, ct);
            var repo = await organizations.Repository(c.OwnerId(), company, project, repository, ct);
            var projectView = await organizations.Project(c.OwnerId(), company, project, ct);
            var rules = await organizations.ReviewRules(c.OwnerId(), company, project, ct);
            var permission = await permissions.InspectAsync(company, c.OwnerId(), repository, ct);
            if (permission.Decision != ExternalRepositoryDecision.Allowed || permission.ExpiresAt is not { } expiry || expiry <= clock.GetUtcNow())
                throw new AccessDeniedException();
            var concepts = await db.Set<Concept>().AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name)
                .Select(x => new AgentConcept(x.Id, x.Name)).Take(1000).ToArrayAsync(ct);
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new WorkQuizContext(new(company, project, projectView.Name, repository, repo.Name, repo.Remote), rules.Rules, concepts, models.Gateway, expiry, models.Cli));
        }).WithName("GetWorkAgentQuizContext");
        native.MapPost("/codex-cli-grant", async (Guid company, Guid project, Guid repository, WorkModelRequest request, HttpContext c, CompanyModelService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.GrantCodex(c.OwnerId(), company, project, repository, request, ct));
        }).RequireRateLimiting("WorkModels").WithName("IssueWorkCodexGrant").Produces<WorkCliGrant>();
        native.MapPost("/model-credential", async (Guid company, Guid project, Guid repository, WorkModelRequest request, HttpContext c, CompanyModelService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.Issue(c.OwnerId(), company, project, repository, request, ct));
        }).RequireRateLimiting("WorkModels").WithName("IssueWorkModelCredential").Produces<WorkModelCredential>();
    }
}
