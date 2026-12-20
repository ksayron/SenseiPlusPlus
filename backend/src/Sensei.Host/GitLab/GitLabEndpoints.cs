using Sensei.BuildingBlocks.Api;
using Sensei.Host.Authentication;
using Sensei.Modules.Organizations.Application;

namespace Sensei.Host.GitLab;

public static class GitLabEndpoints
{
    public static IServiceCollection AddGitLabIntegration(this IServiceCollection services)
    {
        services.AddHttpClient<GitLabApi>(client => { client.Timeout = TimeSpan.FromSeconds(10); client.MaxResponseContentBufferSize = 1024 * 1024; })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<GitLabService>();
        services.AddScoped<Sensei.Host.ExternalContext.IExternalContextProvider, GitLabContextProvider>();
        services.AddSingleton<IExternalRepositoryPermissions, GitLabRepositoryPermissions>();
        return services;
    }
    public static void MapGitLabIntegration(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/organizations/{company:guid}/gitlab").RequireAuthorization().WithMetadata(new WorkAccountEndpoint()).WithTags("GitLab Work integration");
        g.MapGet("/instances", async (Guid company, HttpContext c, GitLabService s, CancellationToken ct) => Results.Ok(await s.Instances(c.OwnerId(), company, ct))).WithName("ListGitLabInstances");
        g.MapGet("/configuration", async (Guid company, Guid? instance, HttpContext c, GitLabService s, CancellationToken ct) =>
        {
            var value = await s.Configuration(c.OwnerId(), company, ct, instance ?? Guid.Empty);
            c.Response.Headers.ETag = '"' + value.VersionToken + '"'; return Results.Ok(value);
        }).WithName("GetGitLabConfiguration").Produces<GitLabConfigurationView>();
        g.MapPut("/configuration", async (Guid company, Guid? instance, GitLabConfigInput input, HttpContext c, GitLabService s, CancellationToken ct) =>
        {
            var version = await s.Configure(c.OwnerId(), company, input, HttpContract.RequireVersion(c.Request), ct, instance ?? Guid.Empty);
            return HttpContract.OkVersioned(c.Response, new { VersionToken = HttpContract.VersionToken(version) }, version);
        }).RequireAuthorization("WorkFactorWhenEnrolled").WithName("ConfigureGitLab");
        g.MapGet("/connection", async (Guid company, Guid? instance, HttpContext c, GitLabService s, CancellationToken ct) => Results.Ok(await s.Status(c.OwnerId(), company, ct, instance ?? Guid.Empty))).WithName("GetGitLabConnection").Produces<GitLabConnectionView>();
        g.MapPost("/start", async (Guid company, Guid? instance, HttpContext c, GitLabService s, CancellationToken ct) =>
        {
            var flow = await s.Start(c.OwnerId(), company, ct, instance ?? Guid.Empty);
            c.Response.Cookies.Append("sensei.gitlab." + flow.Id, flow.Binding, new CookieOptions { HttpOnly = true, Secure = s.Callback(company)!.StartsWith("https://", StringComparison.Ordinal), SameSite = SameSiteMode.Lax,
                Path = $"/api/v1/organizations/{company}/gitlab/callback", MaxAge = TimeSpan.FromMinutes(10), IsEssential = true });
            return Results.Ok(new { flow.Redirect });
        }).RequireAuthorization(AuthenticationSetup.RecentPolicy).RequireRateLimiting("LocalAuthentication").WithName("StartGitLabConnection");
        g.MapGet("/callback", async (Guid company, HttpContext c, GitLabService s, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store"; c.Response.Headers["Referrer-Policy"] = "no-referrer";
            var state = c.Request.Query["state"].ToString();
            var binding = state.Length == 43 ? c.Request.Cookies["sensei.gitlab." + state] : null;
            var result = await s.Complete(c.OwnerId(), company, state, binding, c.Request.Query["code"].ToString(), c.Request.Query["error"].ToString(), ct);
            if (state.Length == 43) c.Response.Cookies.Delete("sensei.gitlab." + state, new CookieOptions { Path = $"/api/v1/organizations/{company}/gitlab/callback" });
            return Results.Redirect("/settings?gitlab=" + Uri.EscapeDataString(result) + "&gitlabInstance=" + await s.CallbackInstance(c.OwnerId(), company, state, ct));
        }).RequireRateLimiting("LocalAuthentication").WithName("CompleteGitLabConnection");
        g.MapDelete("/connection", async (Guid company, Guid? instance, HttpContext c, GitLabService s, CancellationToken ct) => Results.Ok(new { ProviderRevocationConfirmed = await s.Disconnect(c.OwnerId(), company, ct, instance ?? Guid.Empty) }))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("DisconnectGitLab");
        g.MapPost("/sync", async (Guid company, HttpContext c, GitLabService s, CancellationToken ct) => Results.Ok(await s.Synchronize(c.OwnerId(), company, ct)))
            .RequireRateLimiting("LocalAuthentication").WithName("SynchronizeGitLabPermissions").Produces<GitLabPermissionView[]>();
        g.MapGet("/project-discovery", async (Guid company, Guid? project, bool? firstIssues, HttpContext c, GitLabService s, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await s.DiscoverProjects(c.OwnerId(), company, ct, project, firstIssues == true));
        }).RequireRateLimiting("LocalAuthentication").WithName("DiscoverGitLabProjects").Produces<GitLabProjectDiscovery>();
        g.MapGet("/projects/{project:guid}/issues", async (Guid company, Guid project, Guid instance, long repository, bool mine, int page,
            HttpContext c, GitLabService s, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await s.WorkIssues(c.OwnerId(), company, project, instance, repository, mine, page, ct));
        }).RequireRateLimiting("LocalAuthentication").WithName("ListGitLabWorkIssues").Produces<GitLabWorkIssue[]>();
        g.MapGet("/repository-import", async (Guid company, Guid? instance, HttpContext c, GitLabService s, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await s.DiscoverRepositories(c.OwnerId(), company, instance ?? Guid.Empty, ct));
        }).RequireRateLimiting("LocalAuthentication").WithName("DiscoverGitLabRepositories").Produces<GitLabImportCatalog>();
        g.MapPost("/repository-import", async (Guid company, Guid? instance, GitLabImportInput input, HttpContext c, GitLabService s, CancellationToken ct) =>
            Results.Ok(await s.ImportRepositories(c.OwnerId(), company, instance ?? Guid.Empty, input, ct)))
            .RequireRateLimiting("LocalAuthentication").WithName("ImportGitLabRepositories").Produces<GitLabImportResult>();
        g.MapGet("/pending", async (Guid company, Guid? instance, HttpContext c, GitLabService s, CancellationToken ct) => Results.Ok(await s.Pending(c.OwnerId(), company, ct, instance ?? Guid.Empty))).WithName("ListPendingGitLabMappings").Produces<GitLabPendingView[]>();
        g.MapPost("/pending/{owner:guid}", async (Guid company, Guid? instance, Guid owner, GitLabReviewInput input, HttpContext c, GitLabService s, CancellationToken ct) =>
        { await s.Review(c.OwnerId(), company, owner, input, ct, instance ?? Guid.Empty); return Results.NoContent(); }).RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("ReviewGitLabMapping");
    }
}
