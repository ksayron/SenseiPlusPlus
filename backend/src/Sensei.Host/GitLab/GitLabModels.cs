using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.GitLab;

public sealed class GitLabConfiguration
{
    public Guid InstanceId { get; set; }
    public Guid OrganizationId { get; set; }
    public string Instance { get; set; } = "https://gitlab.com";
    public bool Enabled { get; set; }
    public string ClientId { get; set; } = "";
    public string ProtectedSecret { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class GitLabConnection
{
    public Guid InstanceId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid OwnerId { get; set; }
    public string Instance { get; set; } = "https://gitlab.com";
    public long? ProviderUserId { get; set; }
    public string Username { get; set; } = "";
    public string State { get; set; } = "Disconnected";
    public bool CorporateEmailMatched { get; set; }
    public string ProtectedTokens { get; set; } = "";
    public DateTimeOffset? TokenExpiresAt { get; set; }
    public DateTimeOffset? ConnectedAt { get; set; }
    public string LastError { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class GitLabFlow
{
    public Guid InstanceId { get; set; }
    public string Id { get; set; } = "";
    public Guid OrganizationId { get; set; }
    public Guid OwnerId { get; set; }
    public int ConnectionVersion { get; set; }
    public int ConfigurationVersion { get; set; }
    public string SecurityStamp { get; set; } = "";
    public string BindingHash { get; set; } = "";
    public string ProtectedVerifier { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
}

public sealed class GitLabRepositoryIdentity
{
    public Guid InstanceId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid RepositoryId { get; set; }
    public long ProviderProjectId { get; set; }
}

public sealed class GitLabGroupMapping
{
    public Guid OrganizationId { get; set; }
    public Guid InstanceId { get; set; }
    public long ProviderGroupId { get; set; }
    public string GroupPath { get; set; } = "";
    public string Origin { get; set; } = "";
    public Guid ProjectId { get; set; }
}

internal sealed class GitLabGroupMappingConfiguration : IEntityTypeConfiguration<GitLabGroupMapping>
{
    public void Configure(EntityTypeBuilder<GitLabGroupMapping> b)
    {
        b.ToTable("gitlab_group_mappings", "organizations");
        b.HasKey(x => new { x.OrganizationId, x.InstanceId, x.GroupPath });
        b.HasIndex(x => new { x.OrganizationId, x.InstanceId, x.ProviderGroupId }).IsUnique();
        b.Property(x => x.GroupPath).HasMaxLength(1024);
        b.Property(x => x.Origin).HasMaxLength(256);
        b.HasOne<GitLabConfiguration>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.InstanceId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ProductProject>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.ProjectId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GitLabPermission
{
    public Guid InstanceId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid RepositoryId { get; set; }
    public int ConnectionVersion { get; set; }
    public int ConfigurationVersion { get; set; }
    public string Decision { get; set; } = "Unknown";
    public string Error { get; set; } = "";
    public DateTimeOffset? CheckedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public int Version { get; set; }
}

internal sealed class GitLabConfigurationMapping : IEntityTypeConfiguration<GitLabConfiguration>
{
    public void Configure(EntityTypeBuilder<GitLabConfiguration> b)
    {
        b.ToTable("gitlab_configuration", "organizations"); b.HasKey(x => new { x.OrganizationId, x.InstanceId });
        b.Property(x => x.Instance).HasMaxLength(256);
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.ClientId).HasMaxLength(256); b.Property(x => x.Version).IsConcurrencyToken();
    }
}
internal sealed class GitLabConnectionMapping : IEntityTypeConfiguration<GitLabConnection>
{
    public void Configure(EntityTypeBuilder<GitLabConnection> b)
    {
        b.ToTable("gitlab_connections", "organizations"); b.HasKey(x => new { x.OrganizationId, x.OwnerId, x.InstanceId });
        b.HasIndex(x => new { x.OrganizationId, x.InstanceId, x.ProviderUserId }).IsUnique();
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.Instance).HasMaxLength(256); b.Property(x => x.Username).HasMaxLength(256);
        b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.LastError).HasMaxLength(64);
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}
internal sealed class GitLabFlowMapping : IEntityTypeConfiguration<GitLabFlow>
{
    public void Configure(EntityTypeBuilder<GitLabFlow> b)
    {
        b.ToTable("gitlab_flows", "organizations"); b.HasKey(x => x.Id); b.Property(x => x.Id).HasMaxLength(64);
        b.HasIndex(x => x.ExpiresAt); b.Property(x => x.SecurityStamp).HasMaxLength(256); b.Property(x => x.BindingHash).HasMaxLength(64);
        b.HasOne<GitLabConnection>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.OwnerId, x.InstanceId }).OnDelete(DeleteBehavior.Cascade);
    }
}
internal sealed class GitLabRepositoryIdentityMapping : IEntityTypeConfiguration<GitLabRepositoryIdentity>
{
    public void Configure(EntityTypeBuilder<GitLabRepositoryIdentity> b)
    {
        b.ToTable("gitlab_repository_identities", "organizations"); b.HasKey(x => new { x.OrganizationId, x.RepositoryId });
        b.HasOne<RegisteredRepository>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.RepositoryId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}
internal sealed class GitLabPermissionMapping : IEntityTypeConfiguration<GitLabPermission>
{
    public void Configure(EntityTypeBuilder<GitLabPermission> b)
    {
        b.ToTable("gitlab_permissions", "organizations"); b.HasKey(x => new { x.OrganizationId, x.OwnerId, x.RepositoryId });
        b.HasOne<GitLabConnection>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.OwnerId, x.InstanceId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<RegisteredRepository>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.RepositoryId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.Error).HasMaxLength(64);
    }
}
