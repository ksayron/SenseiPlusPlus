using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sensei.BuildingBlocks.Application;

namespace Sensei.BuildingBlocks.Api;

/// <summary>Legacy content routes share the same catalogue lock and transactional audit as the admin app.</summary>
public sealed class StaffContentMutationFilter(ITransactionRunner tx, IStaffAudit audit) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) => new(tx.RunAsync(async () =>
    {
        var c = context.HttpContext;
        await tx.LockAsync("learning:curated-catalogue", c.RequestAborted);
        var result = await next(context);
        if (result is IStatusCodeHttpResult { StatusCode: >= 400 }) return result;
        var value = (result as IValueHttpResult)?.Value;
        var id = value?.GetType().GetProperty("Id")?.GetValue(value) as Guid?;
        if (id is null && Guid.TryParse(c.Request.RouteValues["id"]?.ToString(), out var routeId)) id = routeId;
        if (id is { } target)
        {
            var name = c.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? "ContentChanged";
            var title = value?.GetType().GetProperty("Name")?.GetValue(value)?.ToString() ?? target.ToString();
            await audit.Record(name, name.Contains("Relation", StringComparison.Ordinal) ? "Relation" : "Topic", target, title, "", c.RequestAborted);
        }
        return result;
    }, context.HttpContext.RequestAborted));
}
