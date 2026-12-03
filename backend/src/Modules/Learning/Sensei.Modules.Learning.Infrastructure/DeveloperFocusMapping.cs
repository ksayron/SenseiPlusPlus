using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Learning.Domain;
namespace Sensei.Modules.Learning.Infrastructure;

internal sealed class DeveloperFocusMapping : IEntityTypeConfiguration<DeveloperFocus>
{
    public void Configure(EntityTypeBuilder<DeveloperFocus> b)
    {
        b.ToTable("developer_focus", "learning"); b.HasKey(x => x.Id);
        b.HasIndex(x => x.OwnerId).IsUnique();
        b.Property(x => x.Specialization).HasMaxLength(160);
        b.Property(x => x.Stack).HasMaxLength(500);
        b.Property(x => x.Avatar).HasMaxLength(20).HasDefaultValue("robot");
    }
}
