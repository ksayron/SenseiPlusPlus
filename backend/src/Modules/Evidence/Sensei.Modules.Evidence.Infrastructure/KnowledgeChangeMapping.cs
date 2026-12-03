using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Evidence.Domain;

namespace Sensei.Modules.Evidence.Infrastructure;

internal sealed class KnowledgeChangeMapping : IEntityTypeConfiguration<KnowledgeChange>
{
    public void Configure(EntityTypeBuilder<KnowledgeChange> b)
    {
        KnowledgeMapping.Map(b, "knowledge_changes");
        b.HasIndex(x => new { x.OwnerId, x.ReceivedAt });
        b.HasIndex(x => new { x.OwnerId, x.AttemptId });
    }
}
