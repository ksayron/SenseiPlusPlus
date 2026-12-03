using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Persistence;

internal sealed class EvidenceRelationsConfiguration : IEntityTypeConfiguration<EvidenceObservation>
{
    public void Configure(EntityTypeBuilder<EvidenceObservation> builder)
    {
        builder.HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(observation => observation.OwnerId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_observations_owner");
        builder.HasOne<Concept>()
            .WithMany()
            .HasForeignKey(observation => observation.ConceptId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_observations_concept");
    }
}
