using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Organizations.Domain;
using Sensei.Modules.Identity.Domain;

namespace Sensei.Host.Onboarding;

public sealed class CompanyRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Company { get; set; } = "";
    public string Email { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Details { get; set; } = "";
    public string State { get; set; } = "Pending";
    public string Review { get; set; } = "";
    public Guid? OrganizationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int Version { get; set; } = 1;
}

public sealed class WorkInvitation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public bool Manager { get; set; }
    public Guid? OwnerId { get; set; }
    public string State { get; set; } = "Pending";
    public string TokenHash { get; set; } = "";
    public string DeliveryState { get; set; } = "Pending";
    public string ProtectedLink { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public int Version { get; set; } = 1;
}

// Keep private workspace IDs stable, including composite FKs and offline ownership.
// Only corporate credentials move to a fresh Work identity. This row never grants
// company staff access to the private workspace.
public sealed class PersonalWorkspaceMove
{
    public Guid WorkOwnerId { get; set; }
    public Guid PrivateOwnerId { get; set; }
    public string State { get; set; } = "Pending";
    public string PersonalEmail { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTimeOffset? ExpiresAt { get; set; }
    public string ProtectedLink { get; set; } = "";
    public string DeliveryState { get; set; } = "Pending";
}

public sealed class CompanyDomain
{
    public string Domain { get; set; } = "";
    public Guid OrganizationId { get; set; }
    public string Evidence { get; set; } = "";
    public Guid ApprovedBy { get; set; }
    public DateTimeOffset ApprovedAt { get; set; }
    public bool Active { get; set; } = true;
}

internal sealed class CompanyRequestMapping : IEntityTypeConfiguration<CompanyRequest>
{
    public void Configure(EntityTypeBuilder<CompanyRequest> b)
    {
        b.ToTable("company_requests", "onboarding"); b.HasKey(x => x.Id);
        b.Property(x => x.Company).HasMaxLength(200); b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.Contact).HasMaxLength(200); b.Property(x => x.Details).HasMaxLength(2000);
        b.Property(x => x.Review).HasMaxLength(2000); b.Property(x => x.State).HasMaxLength(24);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.Email, x.Company }).IsUnique().HasFilter("\"State\" = 'Pending'");
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class WorkInvitationMapping : IEntityTypeConfiguration<WorkInvitation>
{
    public void Configure(EntityTypeBuilder<WorkInvitation> b)
    {
        b.ToTable("work_invitations", "onboarding"); b.HasKey(x => x.Id);
        b.Property(x => x.Email).HasMaxLength(256); b.Property(x => x.DisplayName).HasMaxLength(200);
        b.Property(x => x.TokenHash).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(24);
        b.Property(x => x.DeliveryState).HasMaxLength(24); b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.OrganizationId, x.Email }).IsUnique().HasFilter("\"State\" = 'Pending'");
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class PersonalWorkspaceMoveMapping : IEntityTypeConfiguration<PersonalWorkspaceMove>
{
    public void Configure(EntityTypeBuilder<PersonalWorkspaceMove> b)
    {
        b.ToTable("personal_workspace_moves", "onboarding"); b.HasKey(x => x.WorkOwnerId);
        b.HasIndex(x => x.PrivateOwnerId).IsUnique();
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.PrivateOwnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.WorkOwnerId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.PersonalEmail).HasMaxLength(256); b.Property(x => x.TokenHash).HasMaxLength(64);
    }
}
internal sealed class CompanyDomainMapping : IEntityTypeConfiguration<CompanyDomain>
{
    public void Configure(EntityTypeBuilder<CompanyDomain> b)
    {
        b.ToTable("company_domains", "onboarding"); b.HasKey(x => x.Domain);
        b.Property(x => x.Domain).HasMaxLength(253); b.Property(x => x.Evidence).HasMaxLength(2000);
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}
