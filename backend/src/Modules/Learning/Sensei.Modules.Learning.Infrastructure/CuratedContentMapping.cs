using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Infrastructure;

internal sealed class LearningPackMapping : IEntityTypeConfiguration<LearningPackVersion>
{
    public void Configure(EntityTypeBuilder<LearningPackVersion> b)
    {
        RuntimeMapping.Configure(b, "pack_versions");
        b.HasIndex(x => new { x.Key, x.Revision }).IsUnique();
        b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("pack_versions", "learning", t =>
        {
            t.HasCheckConstraint("ck_pack_revision", "revision > 0 AND version > 0 AND content_digest ~ '^[0-9A-F]{64}$'");
            t.HasCheckConstraint("ck_pack_publication", "(state = 'Draft' AND reviewer IS NULL AND review_notes IS NULL AND reviewed_digest IS NULL AND reviewed_at IS NULL AND published_at IS NULL) OR (state IN ('Reviewed','Published') AND reviewer IS NOT NULL AND review_notes IS NOT NULL AND reviewed_digest IS NOT NULL AND reviewed_at IS NOT NULL AND length(trim(reviewer)) > 0 AND length(trim(review_notes)) > 0 AND reviewed_digest = content_digest AND reviewed_at >= created_at AND ((state = 'Reviewed' AND published_at IS NULL) OR (state = 'Published' AND published_at IS NOT NULL AND published_at >= reviewed_at)))");
        });
    }
}
internal sealed class ReferenceVersionMapping : IEntityTypeConfiguration<ReferenceVersion>
{
    public void Configure(EntityTypeBuilder<ReferenceVersion> b)
    {
        RuntimeMapping.Configure(b, "reference_versions");
        b.HasAlternateKey(x => new { x.PackVersionId, x.Id });
        b.HasIndex(x => new { x.PackVersionId, x.Key }).IsUnique();
        b.HasOne<LearningPackVersion>().WithMany().HasForeignKey(x => x.PackVersionId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class RubricVersionMapping : IEntityTypeConfiguration<RubricVersion>
{
    public void Configure(EntityTypeBuilder<RubricVersion> b)
    {
        RuntimeMapping.Configure(b, "rubric_versions");
        b.HasAlternateKey(x => new { x.PackVersionId, x.Id });
        b.HasOne<LearningPackVersion>().WithMany().HasForeignKey(x => x.PackVersionId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class RubricReferenceMapping : IEntityTypeConfiguration<RubricReference>
{
    public void Configure(EntityTypeBuilder<RubricReference> b)
    {
        RuntimeMapping.Configure(b, "rubric_references");
        b.HasIndex(x => new { x.RubricVersionId, x.ReferenceVersionId }).IsUnique();
        b.HasOne<RubricVersion>().WithMany().HasForeignKey(x => new { x.PackVersionId, x.RubricVersionId }).HasPrincipalKey(x => new { x.PackVersionId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ReferenceVersion>().WithMany().HasForeignKey(x => new { x.PackVersionId, x.ReferenceVersionId }).HasPrincipalKey(x => new { x.PackVersionId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class ScenarioVersionMapping : IEntityTypeConfiguration<ScenarioVersion>
{
    public void Configure(EntityTypeBuilder<ScenarioVersion> b)
    {
        RuntimeMapping.Configure(b, "scenario_versions");
        b.HasAlternateKey(x => new { x.ExerciseVersionId, x.Id, x.RubricVersionId });
        b.HasIndex(x => x.ExerciseVersionId).IsUnique();
        b.HasIndex(x => new { x.PackVersionId, x.Position }).IsUnique();
        b.HasOne<ExerciseVersion>().WithMany().HasForeignKey(x => x.ExerciseVersionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RubricVersion>().WithMany().HasForeignKey(x => new { x.PackVersionId, x.RubricVersionId }).HasPrincipalKey(x => new { x.PackVersionId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

// Keep the original runtime maps small; these configure additive provenance relationships.
internal sealed class CuratedMaterialMapping : IEntityTypeConfiguration<MaterialLocalization>
{
    public void Configure(EntityTypeBuilder<MaterialLocalization> b) => b.HasOne<LearningPackVersion>().WithMany().HasForeignKey(x => x.PackVersionId).OnDelete(DeleteBehavior.Restrict);
}
internal sealed class CuratedExerciseMapping : IEntityTypeConfiguration<ExerciseVersion>
{
    public void Configure(EntityTypeBuilder<ExerciseVersion> b) => b.HasOne<LearningPackVersion>().WithMany().HasForeignKey(x => x.PackVersionId).OnDelete(DeleteBehavior.Restrict);
}
internal sealed class CuratedAttemptMapping : IEntityTypeConfiguration<LearningAttempt>
{
    public void Configure(EntityTypeBuilder<LearningAttempt> b)
    {
        b.HasOne<ScenarioVersion>().WithMany().HasForeignKey(x => new { x.ExerciseVersionId, x.ScenarioVersionId, x.RubricVersionId })
            .HasPrincipalKey(x => new { x.ExerciseVersionId, x.Id, x.RubricVersionId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("attempts", "learning", t => t.HasCheckConstraint("ck_attempt_rubric_pin", "(scenario_version_id IS NULL) = (rubric_version_id IS NULL)"));
    }
}
