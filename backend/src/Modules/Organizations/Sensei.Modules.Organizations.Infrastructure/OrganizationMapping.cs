using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Sensei.Modules.Organizations.Domain;
using Sensei.Modules.Organizations.Application;

namespace Sensei.Modules.Organizations.Infrastructure;

public static class OrganizationInfrastructure
{
    public static IServiceCollection AddOrganizationsModule(this IServiceCollection services) => services
        .AddScoped<IOrganizationService, OrganizationService>()
        .AddSingleton<IExternalRepositoryPermissions, UnavailableRepositoryPermissions>();
}
internal sealed class UnavailableRepositoryPermissions : IExternalRepositoryPermissions
{
    public Task<ExternalRepositoryDecision> ReadAsync(Guid organization, Guid owner, Guid repository, CancellationToken ct)
        => Task.FromResult(ExternalRepositoryDecision.Unknown);
    public Task<ExternalRepositoryPermission> InspectAsync(Guid organization, Guid owner, Guid repository, CancellationToken ct)
        => Task.FromResult(new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, "GitLab.com", "provider_not_configured"));
}
internal static class OrganizationMapping
{
    public static void Base<T>(EntityTypeBuilder<T> b, string table) where T : class
    {
        b.ToTable(table, "organizations");
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(System.Text.RegularExpressions.Regex.Replace(p.Name, "(?<!^)([A-Z])", "_$1").ToLowerInvariant());
    }
}
internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever(); b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Version).IsConcurrencyToken(); OrganizationMapping.Base(b, "companies");
        b.ToTable("companies", "organizations", t => { t.HasCheckConstraint("ck_company_id", "id <> '00000000-0000-0000-0000-000000000000'::uuid"); t.HasCheckConstraint("ck_company_version", "version >= 1"); });
    }
}
internal sealed class ManagerConfiguration : IEntityTypeConfiguration<OrganizationManager>
{
    public void Configure(EntityTypeBuilder<OrganizationManager> b)
    {
        b.HasKey(x => x.OrganizationId); b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        OrganizationMapping.Base(b, "managers");
    }
}
internal sealed class ProjectConfiguration : IEntityTypeConfiguration<ProductProject>
{
    public void Configure(EntityTypeBuilder<ProductProject> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever(); b.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Summary).HasMaxLength(2000); b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        OrganizationMapping.Base(b, "projects");
        b.ToTable("projects", "organizations", t => t.HasCheckConstraint("ck_project_version", "version >= 1"));
    }
}
internal sealed class ReviewRulesRevisionConfiguration : IEntityTypeConfiguration<ProjectReviewRulesRevision>
{
    public void Configure(EntityTypeBuilder<ProjectReviewRulesRevision> b)
    {
        b.HasKey(x => new { x.ProjectId, x.Revision });
        b.Property(x => x.SettingsJson).HasColumnType("jsonb");
        b.HasOne<ProductProject>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProjectId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        OrganizationMapping.Base(b, "review_rules_revisions");
        b.ToTable("review_rules_revisions", "organizations", t => t.HasCheckConstraint("ck_review_rules_revision", "revision >= 1"));
    }
}
internal sealed class MembershipConfiguration : IEntityTypeConfiguration<ProjectMembership>
{
    public void Configure(EntityTypeBuilder<ProjectMembership> b)
    {
        b.HasKey(x => new { x.ProjectId, x.OwnerId }); b.HasAlternateKey(x => new { x.OrganizationId, x.ProjectId, x.OwnerId });
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
        b.HasOne<ProductProject>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProjectId }).HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        OrganizationMapping.Base(b, "project_members");
        b.ToTable("project_members", "organizations", t => t.HasCheckConstraint("ck_project_role", "role IN ('Lead', 'Developer', 'Observer')"));
    }
}
internal sealed class RepositoryConfiguration : IEntityTypeConfiguration<RegisteredRepository>
{
    public void Configure(EntityTypeBuilder<RegisteredRepository> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever(); b.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Remote).HasMaxLength(2048); b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.OrganizationId, x.Remote }).IsUnique();
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        OrganizationMapping.Base(b, "repositories");
    }
}
internal sealed class ProjectRepositoryConfiguration : IEntityTypeConfiguration<ProjectRepository>
{
    public void Configure(EntityTypeBuilder<ProjectRepository> b)
    {
        b.HasKey(x => new { x.ProjectId, x.RepositoryId }); b.HasAlternateKey(x => new { x.OrganizationId, x.ProjectId, x.RepositoryId });
        b.HasOne<ProductProject>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProjectId }).HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RegisteredRepository>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.RepositoryId }).HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        OrganizationMapping.Base(b, "project_repositories");
    }
}
internal sealed class RepositoryAssignmentConfiguration : IEntityTypeConfiguration<RepositoryAssignment>
{
    public void Configure(EntityTypeBuilder<RepositoryAssignment> b)
    {
        b.HasKey(x => new { x.ProjectId, x.RepositoryId, x.OwnerId });
        b.HasOne<ProjectRepository>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProjectId, x.RepositoryId }).HasPrincipalKey(x => new { x.OrganizationId, x.ProjectId, x.RepositoryId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ProjectMembership>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProjectId, x.OwnerId }).HasPrincipalKey(x => new { x.OrganizationId, x.ProjectId, x.OwnerId }).OnDelete(DeleteBehavior.Cascade);
        OrganizationMapping.Base(b, "repository_assignments");
    }
}
