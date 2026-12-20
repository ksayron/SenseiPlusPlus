using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.ModelConnections;

// A missing row denies local processing, independently of any gateway credentials.
public sealed class CompanyCliPolicy
{
    public Guid OrganizationId { get; set; }
    public bool AllowCodexCli { get; set; }
    public int Version { get; set; } = 1;
}

internal sealed class CompanyCliPolicyMapping : IEntityTypeConfiguration<CompanyCliPolicy>
{
    public void Configure(EntityTypeBuilder<CompanyCliPolicy> b)
    {
        b.ToTable("cli_policies", "organizations");
        b.HasKey(x => x.OrganizationId);
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}

public sealed record CodexPolicyView(bool Enabled, string VersionToken);
public sealed record CodexPolicyInput(bool Enabled);
