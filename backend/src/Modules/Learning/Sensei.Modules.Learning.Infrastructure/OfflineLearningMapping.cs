using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Infrastructure;

internal sealed class OfflineDeviceMapping : IEntityTypeConfiguration<OfflineDevice>
{
    public void Configure(EntityTypeBuilder<OfflineDevice> b) { RuntimeMapping.Configure(b, "offline_devices"); b.HasIndex(x => new { x.OwnerId, x.Id }).IsUnique(); }
}
internal sealed class OfflinePackGrantMapping : IEntityTypeConfiguration<OfflinePackGrant>
{
    public void Configure(EntityTypeBuilder<OfflinePackGrant> b) { RuntimeMapping.Configure(b, "offline_pack_grants"); b.HasIndex(x => new { x.OwnerId, x.Digest }).IsUnique(); }
}
internal sealed class SyncOperationReceiptMapping : IEntityTypeConfiguration<SyncOperationReceipt>
{
    public void Configure(EntityTypeBuilder<SyncOperationReceipt> b) { RuntimeMapping.Configure(b, "sync_receipts"); b.HasIndex(x => new { x.OwnerId, x.OperationId }).IsUnique(); }
}
internal sealed class SyncHeadMapping : IEntityTypeConfiguration<SyncHead>
{
    public void Configure(EntityTypeBuilder<SyncHead> b) { RuntimeMapping.Configure(b, "sync_heads"); }
}
internal sealed class SyncChangeMapping : IEntityTypeConfiguration<SyncChange>
{
    public void Configure(EntityTypeBuilder<SyncChange> b) { RuntimeMapping.Configure(b, "sync_changes"); b.HasIndex(x => new { x.OwnerId, x.Sequence }).IsUnique(); }
}
internal sealed class LearningPreferenceMapping : IEntityTypeConfiguration<LearningPreference>
{
    public void Configure(EntityTypeBuilder<LearningPreference> b) { RuntimeMapping.Configure(b, "preferences"); b.HasIndex(x => new { x.OwnerId, x.ConceptId }).IsUnique(); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict); }
}
