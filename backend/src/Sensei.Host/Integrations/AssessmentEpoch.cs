using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Sensei.Host.Integrations;

public sealed class AssessmentEpoch
{
    public int Id { get; set; } = 1;
    public Guid Token { get; set; }
    public DateTimeOffset ResetAt { get; set; }
}
internal sealed class AssessmentEpochMapping : IEntityTypeConfiguration<AssessmentEpoch>
{
    public void Configure(EntityTypeBuilder<AssessmentEpoch> b) { b.ToTable("assessment_epoch", "evidence"); b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever(); }
}
