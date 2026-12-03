using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.BuildingBlocks.Api;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Integrations;

internal sealed class MaterialReadingOwnerMapping : IEntityTypeConfiguration<MaterialReading>
{
    public void Configure(EntityTypeBuilder<MaterialReading> b) => b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
}

public static class ReadingEndpoints
{
    public sealed record MaterialConceptRequest(Guid[] ConceptIds);
    public sealed record MaterialTextRequest(ContentBlock[] Blocks);
    public static void MapReading(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/learning/reading-materials").RequireAuthorization().WithTags("Reading");
        group.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        group.MapGet("/", async (HttpContext c, LearningRuntime runtime, Guid? conceptId, CancellationToken ct) => Results.Ok(await runtime.ReadingMaterials(c.OwnerId(), ct, conceptId))).WithName("ListReadingMaterials");
        group.MapGet("/{id:guid}", async (Guid id, HttpContext c, LearningRuntime runtime, CancellationToken ct) => Results.Ok(await runtime.ReadingMaterial(c.OwnerId(), id, ct))).WithName("GetReadingMaterial");
        group.MapPut("/{id:guid}/state", async (Guid id, ReadingChange body, HttpContext c, LearningRuntime runtime, CancellationToken ct) => Results.Ok(await runtime.ChangeReading(c.OwnerId(), id, body, ct))).WithName("UpdateReadingState");
        group.MapPut("/{id:guid}/concepts", async (Guid id, MaterialConceptRequest body, LearningRuntime runtime, CancellationToken ct) => Results.Ok(await runtime.LinkMaterialConcepts(id, body.ConceptIds, ct)))
            .RequireAuthorization(StaffPolicies.Content).AddEndpointFilter<StaffContentMutationFilter>().WithName("LinkMaterialConcepts");
        group.MapPut("/{id:guid}/content", async (Guid id, MaterialTextRequest body, LearningRuntime runtime, CancellationToken ct) => Results.Ok(await runtime.UpdateMaterialText(id, body.Blocks, ct)))
            .RequireAuthorization(StaffPolicies.Content).AddEndpointFilter<StaffContentMutationFilter>().WithName("UpdateMaterialText");
    }
}
