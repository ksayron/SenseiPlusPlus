using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;
namespace Sensei.Modules.Learning.Infrastructure;

public sealed class LearningStore(SenseiDbContext db) : ILearningStore
{
    public Task<T[]> Read<T>(Expression<Func<T, bool>> predicate, CancellationToken ct) where T : class => db.Set<T>().Where(predicate).ToArrayAsync(ct);
    public void Add<T>(T entity) where T : class => db.Add(entity);
    public void Remove<T>(T entity) where T : class => db.Remove(entity);
    public async Task<LearningCatalogueData> Catalogue(CancellationToken ct)
    {
        // Project small read models: never materialize publication definitions,
        // article bodies or exercise prompts for folder/card discovery.
        var packs = await db.Set<LearningPackVersion>().AsNoTracking()
            .Select(p => new CataloguePack(p.Id, p.Key, p.Revision, p.Locale, p.ConceptId, p.State, p.WithdrawnAt)).ToArrayAsync(ct);
        var current = packs.Where(p => p.State == PublicationState.Published && p.WithdrawnAt == null)
            .GroupBy(p => new { p.Key, p.Locale }).Select(g => g.OrderByDescending(p => p.Revision).First().Id).ToArray();
        var published = packs.Where(p => p.State == PublicationState.Published).Select(p => p.Id).ToArray();
        var concepts = await db.Set<Concept>().AsNoTracking().Where(c => c.IsActive).ToArrayAsync(ct);
        var materials = await db.Database.SqlQuery<CatalogueMaterial>($"""
            SELECT m.id AS "Id", m.material_id AS "MaterialId", m.concept_id AS "ConceptId",
                   m.pack_version_id AS "PackVersionId", m.locale AS "Locale",
                   jsonb_path_query_first(m.blocks_json, '$[*] ? (@.kind == "heading")')->>'text' AS "Title",
                   COALESCE(jsonb_path_query_first(m.blocks_json, '$[*] ? (@.kind == "paragraph")')->>'text', '') AS "Summary",
                   jsonb_array_length(m.blocks_json) AS "BlockCount"
            FROM learning.material_localizations AS m
            WHERE m.available AND (m.pack_version_id IS NULL OR m.pack_version_id = ANY ({current}))
            """).ToArrayAsync(ct);
        var links = await db.Set<MaterialConcept>().AsNoTracking().ToArrayAsync(ct);
        var relations = await db.Set<ConceptRelation>().AsNoTracking().ToArrayAsync(ct);
        var families = await db.Set<ExerciseVersion>().AsNoTracking()
            .Where(e => e.Available && (e.PackVersionId == null || published.Contains(e.PackVersionId.Value)))
            .Select(e => new CatalogueFamily(e.PrimaryConceptId, e.FamilyId)).Distinct().ToArrayAsync(ct);
        return new(concepts, packs, materials, links, relations, families);
    }
}
internal static class RuntimeMapping
{
    public static void Configure<T>(EntityTypeBuilder<T> b, string table) where T : class
    {
        b.ToTable(table, "learning");
        b.HasKey("Id");
        b.Property<Guid>("Id").ValueGeneratedNever();
        foreach (var property in typeof(T).GetProperties())
        {
            var p = b.Property(property.Name).HasColumnName(Regex.Replace(property.Name, "(?<!^)([A-Z])", "_$1").ToLowerInvariant());
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (type.IsEnum) p.HasConversion<string>();
            if (property.Name.EndsWith("Json")) p.HasColumnType("jsonb");
            if (property.Name == "Version") p.IsConcurrencyToken();
        }
    }
}
internal sealed class ConceptRelationMapping : IEntityTypeConfiguration<ConceptRelation> { public void Configure(EntityTypeBuilder<ConceptRelation> b) { RuntimeMapping.Configure(b, "concept_relations"); b.HasIndex(x => new { x.SourceId, x.TargetId, x.Kind }).IsUnique(); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.SourceId).OnDelete(DeleteBehavior.Restrict); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.TargetId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class LearningMaterialMapping : IEntityTypeConfiguration<LearningMaterial> { public void Configure(EntityTypeBuilder<LearningMaterial> b) { RuntimeMapping.Configure(b, "materials"); b.Property(x => x.Key).HasMaxLength(240); b.HasIndex(x => x.Key).IsUnique(); } }
internal sealed class MaterialLocalizationMapping : IEntityTypeConfiguration<MaterialLocalization> { public void Configure(EntityTypeBuilder<MaterialLocalization> b) { RuntimeMapping.Configure(b, "material_localizations"); b.Property(x => x.MaterialId).HasDefaultValueSql("gen_random_uuid()").ValueGeneratedOnAdd(); b.HasIndex(x => new { x.MaterialId, x.Locale }); b.HasOne<LearningMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class ExerciseFamilyMapping : IEntityTypeConfiguration<ExerciseFamily> { public void Configure(EntityTypeBuilder<ExerciseFamily> b) { RuntimeMapping.Configure(b, "exercise_families"); b.HasIndex(x => x.Key).IsUnique(); } }
internal sealed class ExerciseVersionMapping : IEntityTypeConfiguration<ExerciseVersion> { public void Configure(EntityTypeBuilder<ExerciseVersion> b) { RuntimeMapping.Configure(b, "exercise_versions"); b.HasIndex(x => new { x.ExerciseId, x.Revision }).IsUnique(); b.HasOne<ExerciseFamily>().WithMany().HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Restrict); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.PrimaryConceptId).OnDelete(DeleteBehavior.Restrict); b.HasOne<MaterialLocalization>().WithMany().HasForeignKey(x => x.MaterialVersionId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class ExerciseConceptMapping : IEntityTypeConfiguration<ExerciseConcept> { public void Configure(EntityTypeBuilder<ExerciseConcept> b) { RuntimeMapping.Configure(b, "exercise_concepts"); b.HasIndex(x => new { x.ExerciseVersionId, x.ConceptId }).IsUnique(); b.HasOne<ExerciseVersion>().WithMany().HasForeignKey(x => x.ExerciseVersionId).OnDelete(DeleteBehavior.Restrict); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class LearningSessionMapping : IEntityTypeConfiguration<LearningSession> { public void Configure(EntityTypeBuilder<LearningSession> b) { RuntimeMapping.Configure(b, "sessions"); b.HasAlternateKey(x => new { x.OwnerId, x.Id }); b.HasIndex(x => x.OwnerId); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict); b.HasOne<RoadmapStage>().WithMany().HasForeignKey(x => x.RoadmapStageId).OnDelete(DeleteBehavior.Restrict); b.HasOne<RoadmapEnrollment>().WithMany().HasForeignKey(x => new { x.OwnerId, x.EnrollmentId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class SessionItemMapping : IEntityTypeConfiguration<SessionItem> { public void Configure(EntityTypeBuilder<SessionItem> b) { RuntimeMapping.Configure(b, "session_items"); b.HasAlternateKey(x => new { x.OwnerId, x.SessionId, x.Id, x.ExerciseVersionId }); b.HasIndex(x => new { x.SessionId, x.Position }).IsUnique(); b.HasOne<LearningSession>().WithMany().HasForeignKey(x => new { x.OwnerId, x.SessionId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Restrict); b.HasOne<ExerciseVersion>().WithMany().HasForeignKey(x => x.ExerciseVersionId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class LearningAttemptMapping : IEntityTypeConfiguration<LearningAttempt> { public void Configure(EntityTypeBuilder<LearningAttempt> b) { RuntimeMapping.Configure(b, "attempts"); b.HasAlternateKey(x => new { x.OwnerId, x.Id }); b.HasOne<SessionItem>().WithMany().HasForeignKey(x => new { x.OwnerId, x.SessionId, x.ItemId, x.ExerciseVersionId }).HasPrincipalKey(x => new { x.OwnerId, x.SessionId, x.Id, x.ExerciseVersionId }).OnDelete(DeleteBehavior.Restrict); b.HasOne<LearningAttempt>().WithMany().HasForeignKey(x => new { x.OwnerId, x.PreviousAttemptId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class ExerciseResultMapping : IEntityTypeConfiguration<ExerciseResult> { public void Configure(EntityTypeBuilder<ExerciseResult> b) { RuntimeMapping.Configure(b, "results"); b.HasAlternateKey(x => new { x.OwnerId, x.Id }); b.HasIndex(x => x.AttemptId).IsUnique(); b.HasOne<LearningAttempt>().WithMany().HasForeignKey(x => new { x.OwnerId, x.AttemptId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class LearningEventMapping : IEntityTypeConfiguration<LearningEvent> { public void Configure(EntityTypeBuilder<LearningEvent> b) { RuntimeMapping.Configure(b, "events"); b.HasIndex(x => new { x.OwnerId, x.ReceivedAt, x.Id }); b.HasOne<LearningSession>().WithMany().HasForeignKey(x => new { x.OwnerId, x.SessionId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Restrict); b.HasOne<LearningAttempt>().WithMany().HasForeignKey(x => new { x.OwnerId, x.AttemptId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Restrict); b.HasOne<ExerciseVersion>().WithMany().HasForeignKey(x => x.ExerciseVersionId).OnDelete(DeleteBehavior.Restrict); b.HasOne<MaterialLocalization>().WithMany().HasForeignKey(x => x.MaterialVersionId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class OperationReceiptMapping : IEntityTypeConfiguration<OperationReceipt> { public void Configure(EntityTypeBuilder<OperationReceipt> b) { RuntimeMapping.Configure(b, "operation_receipts"); b.HasIndex(x => new { x.OwnerId, x.OperationId }).IsUnique(); } }
internal sealed class LearningGoalMapping : IEntityTypeConfiguration<LearningGoal> { public void Configure(EntityTypeBuilder<LearningGoal> b) { RuntimeMapping.Configure(b, "goals"); b.HasOne<RoadmapVersion>().WithMany().HasForeignKey(x => x.RoadmapVersionId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class GoalConceptMapping : IEntityTypeConfiguration<GoalConcept> { public void Configure(EntityTypeBuilder<GoalConcept> b) { RuntimeMapping.Configure(b, "goal_concepts"); b.HasIndex(x => new { x.GoalId, x.ConceptId }).IsUnique(); b.HasOne<LearningGoal>().WithMany().HasForeignKey(x => x.GoalId); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class RoadmapVersionMapping : IEntityTypeConfiguration<RoadmapVersion> { public void Configure(EntityTypeBuilder<RoadmapVersion> b) { RuntimeMapping.Configure(b, "roadmap_versions"); } }
internal sealed class RoadmapStageMapping : IEntityTypeConfiguration<RoadmapStage> { public void Configure(EntityTypeBuilder<RoadmapStage> b) { RuntimeMapping.Configure(b, "roadmap_stages"); b.HasIndex(x => new { x.RoadmapVersionId, x.Position }).IsUnique(); b.HasOne<RoadmapVersion>().WithMany().HasForeignKey(x => x.RoadmapVersionId).OnDelete(DeleteBehavior.Restrict); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class RoadmapEnrollmentMapping : IEntityTypeConfiguration<RoadmapEnrollment> { public void Configure(EntityTypeBuilder<RoadmapEnrollment> b) { RuntimeMapping.Configure(b, "roadmap_enrollments"); b.HasAlternateKey(x => new { x.OwnerId, x.Id }); b.HasIndex(x => new { x.OwnerId, x.RoadmapVersionId }).IsUnique(); b.HasOne<RoadmapVersion>().WithMany().HasForeignKey(x => x.RoadmapVersionId).OnDelete(DeleteBehavior.Restrict); b.HasOne<RoadmapStage>().WithMany().HasForeignKey(x => x.CurrentStageId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class StageTraversalMapping : IEntityTypeConfiguration<StageTraversal> { public void Configure(EntityTypeBuilder<StageTraversal> b) { RuntimeMapping.Configure(b, "stage_traversals"); b.HasIndex(x => new { x.EnrollmentId, x.StageId }).IsUnique(); b.HasOne<RoadmapEnrollment>().WithMany().HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict); b.HasOne<RoadmapStage>().WithMany().HasForeignKey(x => x.StageId).OnDelete(DeleteBehavior.Restrict); } }
