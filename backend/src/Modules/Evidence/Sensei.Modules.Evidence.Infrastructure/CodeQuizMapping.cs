using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Evidence.Domain;

namespace Sensei.Modules.Evidence.Infrastructure;

internal sealed class CodeQuizAssessmentMapping : IEntityTypeConfiguration<CodeQuizAssessment>
{
    public void Configure(EntityTypeBuilder<CodeQuizAssessment> b)
    {
        KnowledgeMapping.Map(b, "code_quiz_assessments");
        b.HasAlternateKey(x => new { x.OwnerId, x.Id });
        b.Property(x => x.StageFingerprint).HasMaxLength(64);
        b.Property(x => x.Digest).HasMaxLength(64);
        b.HasIndex(x => new { x.OwnerId, x.ReceivedAt });
    }
}
internal sealed class CodeQuizContributionMapping : IEntityTypeConfiguration<CodeQuizConceptContribution>
{
    public void Configure(EntityTypeBuilder<CodeQuizConceptContribution> b)
    {
        KnowledgeMapping.Map(b, "code_quiz_contributions");
        b.Property(x => x.StageFingerprint).HasMaxLength(64);
        b.HasIndex(x => new { x.OwnerId, x.StageFingerprint, x.ConceptId }).IsUnique().HasFilter("is_current");
        b.Property(x => x.IsCurrent).HasDefaultValue(true);
        b.HasOne<CodeQuizAssessment>().WithMany().HasForeignKey(x => new { x.OwnerId, x.AssessmentId })
            .HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<EvidenceObservation>().WithMany().HasForeignKey(x => new { x.OwnerId, x.ConceptId, x.ObservationId })
            .HasPrincipalKey(x => new { x.OwnerId, x.ConceptId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("code_quiz_contributions", "evidence", t =>
            t.HasCheckConstraint("ck_code_quiz_score", "score >= 0 AND score <= 1"));
    }
}
