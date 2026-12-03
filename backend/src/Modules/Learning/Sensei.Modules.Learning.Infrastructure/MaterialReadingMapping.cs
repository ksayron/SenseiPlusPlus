using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Infrastructure;

internal sealed class MaterialConceptMapping : IEntityTypeConfiguration<MaterialConcept>
{
    public void Configure(EntityTypeBuilder<MaterialConcept> b)
    {
        RuntimeMapping.Configure(b, "material_concepts");
        b.HasIndex(x => new { x.MaterialId, x.ConceptId }).IsUnique();
        b.HasOne<LearningMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class MaterialReadingMapping : IEntityTypeConfiguration<MaterialReading>
{
    public void Configure(EntityTypeBuilder<MaterialReading> b)
    {
        RuntimeMapping.Configure(b, "material_reading");
        b.HasIndex(x => new { x.OwnerId, x.MaterialVersionId }).IsUnique();
        b.HasOne<MaterialLocalization>().WithMany().HasForeignKey(x => x.MaterialVersionId).OnDelete(DeleteBehavior.Restrict);
    }
}
