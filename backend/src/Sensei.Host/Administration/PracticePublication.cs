using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Sensei.Host.Administration;

// Published content remains available while editors prepare the next draft.
// Each learner run snapshots its own full immutable definition.
internal sealed class PracticePublication
{
    public Guid Id { get; set; }
    public string DraftJson { get; set; } = "";
    public string? PublishedJson { get; set; }
    public int Revision { get; set; }
    public int Version { get; set; }
    public bool HasDraft { get; set; }
}

internal sealed class PracticePublicationMapping : IEntityTypeConfiguration<PracticePublication>
{
    public void Configure(EntityTypeBuilder<PracticePublication> b)
    {
        b.ToTable("practice_publications", "learning");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.DraftJson).HasColumnType("jsonb");
        b.Property(x => x.PublishedJson).HasColumnType("jsonb");
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}
