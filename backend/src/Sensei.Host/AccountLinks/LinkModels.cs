using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.AccountLinks;

public sealed class PersonalWorkLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PersonalId { get; set; }
    public Guid WorkId { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public int Version { get; set; } = 1;
}
public sealed class AccountLinkChallenge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InitiatorId { get; set; }
    public Guid? CandidateId { get; set; }
    public string InitiatorStamp { get; set; } = "";
    public string CandidateStamp { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public bool Consumed { get; set; }
    public int Version { get; set; } = 1;
}
// A permanent employment transition, independent of reversible security restrictions.
public sealed class WorkOffboarding
{
    public Guid OwnerId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid PerformedBy { get; set; }
    public DateTimeOffset EndedAt { get; set; }
}
public sealed class KnowledgeTransferPolicy
{
    public Guid OrganizationId { get; set; }
    public bool Enabled { get; set; }
    public int Version { get; set; } = 1;
}
public sealed class KnowledgeReviewAuthorization
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReviewId { get; set; }
    public string ConceptIdsJson { get; set; } = "[]";
    public string ModelRecipient { get; set; } = "";
    public string PollHash { get; set; } = "";
    public string State { get; set; } = "Pending";
    public Guid? PersonalId { get; set; }
    public Guid? WorkId { get; set; }
    public Guid? LinkId { get; set; }
    public string PersonalStamp { get; set; } = "";
    public string WorkStamp { get; set; } = "";
    public string CapabilityHash { get; set; } = "";
    public string ProtectedCapability { get; set; } = "";
    public string SnapshotJson { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
}
public sealed class RetainedWorkKnowledge
{
    public Guid PersonalId { get; set; }
    public Guid ConceptId { get; set; }
    public double? Value { get; set; }
    public long Version { get; set; }
    public Guid? ReportId { get; set; }
}
public sealed class PrivateKnowledgeReport
{
    public Guid Id { get; set; }
    public Guid PersonalId { get; set; }
    public Guid AuthorizationId { get; set; }
    public Guid FamilyId { get; set; }
    public Guid? ReplacesId { get; set; }
    public string Payload { get; set; } = "";
    public string Digest { get; set; } = "";
    public string State { get; set; } = "Pending";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
    public long Sequence { get; set; }
    // Immutable approval for this exact staged report; independent of the short-lived device grant.
    public string PreparationJson { get; set; } = "";
}

internal sealed class PersonalWorkLinkMapping : IEntityTypeConfiguration<PersonalWorkLink>
{
    public void Configure(EntityTypeBuilder<PersonalWorkLink> b)
    {
        b.ToTable("personal_work_links", "identity"); b.HasKey(x => x.Id);
        b.HasIndex(x => x.PersonalId).IsUnique().HasFilter("\"Active\" = TRUE");
        b.HasIndex(x => x.WorkId).IsUnique().HasFilter("\"Active\" = TRUE");
        b.Property(x => x.Version).IsConcurrencyToken();
        // Work identity is deliberately not a history FK. Its deletion ends the active link via a database trigger.
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.PersonalId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class AccountLinkChallengeMapping : IEntityTypeConfiguration<AccountLinkChallenge>
{
    public void Configure(EntityTypeBuilder<AccountLinkChallenge> b)
    {
        b.ToTable("account_link_challenges", "identity"); b.HasKey(x => x.Id);
        b.HasIndex(x => x.CodeHash).IsUnique(); b.Property(x => x.CodeHash).HasMaxLength(64);
        b.Property(x => x.InitiatorStamp).HasMaxLength(256); b.Property(x => x.CandidateStamp).HasMaxLength(256);
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}
internal sealed class WorkOffboardingMapping : IEntityTypeConfiguration<WorkOffboarding>
{
    public void Configure(EntityTypeBuilder<WorkOffboarding> b) { b.ToTable("work_offboarding", "identity"); b.HasKey(x => x.OwnerId); }
}
internal sealed class KnowledgeTransferPolicyMapping : IEntityTypeConfiguration<KnowledgeTransferPolicy>
{
    public void Configure(EntityTypeBuilder<KnowledgeTransferPolicy> b)
    {
        b.ToTable("knowledge_transfer_policies", "organizations"); b.HasKey(x => x.OrganizationId);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class KnowledgeReviewAuthorizationMapping : IEntityTypeConfiguration<KnowledgeReviewAuthorization>
{
    public void Configure(EntityTypeBuilder<KnowledgeReviewAuthorization> b)
    {
        b.ToTable("knowledge_review_authorizations", "identity"); b.HasKey(x => x.Id);
        b.Property(x => x.ConceptIdsJson).HasColumnType("jsonb");
        b.Property(x => x.ModelRecipient).HasMaxLength(200); b.Property(x => x.PollHash).HasMaxLength(64);
        b.Property(x => x.CapabilityHash).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(24);
        b.Property(x => x.PersonalStamp).HasMaxLength(256); b.Property(x => x.WorkStamp).HasMaxLength(256);
        b.HasIndex(x => x.CapabilityHash).HasFilter("\"CapabilityHash\" <> ''").IsUnique();
        b.HasIndex(x => x.PersonalId);
    }
}
internal sealed class RetainedWorkKnowledgeMapping : IEntityTypeConfiguration<RetainedWorkKnowledge>
{
    public void Configure(EntityTypeBuilder<RetainedWorkKnowledge> b)
    {
        b.ToTable("retained_work_knowledge", "evidence", t => t.HasCheckConstraint("ck_retained_work_value", "\"Value\" IS NULL OR (\"Value\" >= 0 AND \"Value\" <= 1)"));
        b.HasKey(x => new { x.PersonalId, x.ConceptId }); b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.PersonalId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class PrivateKnowledgeReportMapping : IEntityTypeConfiguration<PrivateKnowledgeReport>
{
    public void Configure(EntityTypeBuilder<PrivateKnowledgeReport> b)
    {
        b.ToTable("private_knowledge_reports", "evidence"); b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.PersonalId, x.Sequence }); b.Property(x => x.Digest).HasMaxLength(64);
        b.Property(x => x.State).HasMaxLength(24);
        b.HasIndex(x => new { x.PersonalId, x.FamilyId }).IsUnique().HasFilter("\"State\" = 'Applied'");
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.PersonalId).OnDelete(DeleteBehavior.Restrict);
    }
}
