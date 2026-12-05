using Sensei.BuildingBlocks.Api;
using Sensei.Host.Authentication;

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
    }
}
