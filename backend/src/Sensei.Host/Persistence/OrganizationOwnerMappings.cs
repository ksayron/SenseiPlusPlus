using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.Persistence;

internal sealed class UserOrganizationMapping : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> b)
    {
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        // PostgreSQL permits nullable columns in a referenced unique index. The migration adds
        // composite owner/company FKs without making Personal users' company column an EF key.
        b.HasIndex(x => new { x.Id, x.OrganizationId }).IsUnique().HasDatabaseName("ux_users_id_organization");
    }
}
internal sealed class OrganizationManagerOwnerMapping : IEntityTypeConfiguration<OrganizationManager>
{
    public void Configure(EntityTypeBuilder<OrganizationManager> b) => b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
}
internal sealed class ProjectMemberOwnerMapping : IEntityTypeConfiguration<ProjectMembership>
{
    public void Configure(EntityTypeBuilder<ProjectMembership> b) => b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
}
