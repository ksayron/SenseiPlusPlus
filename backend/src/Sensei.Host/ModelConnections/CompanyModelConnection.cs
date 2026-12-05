using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.ModelConnections;

public sealed class CompanyModelConnection
{
    public Guid OrganizationId { get; set; }
    public string Endpoint { get; set; } = "";
    public string Model { get; set; } = "";
    public string ProtectedKey { get; set; } = "";
    public bool Enabled { get; set; }
    public int RecipientRevision { get; set; }
    public int CredentialRevision { get; set; }
    public int Version { get; set; } = 1;
}

internal sealed class CompanyModelConnectionMapping : IEntityTypeConfiguration<CompanyModelConnection>
{
    public void Configure(EntityTypeBuilder<CompanyModelConnection> b)
    {
        b.ToTable("model_connections", "organizations", table =>
        {
            table.HasCheckConstraint("ck_model_connection_revisions", "\"Version\" > 0 AND \"RecipientRevision\" >= 0 AND \"CredentialRevision\" >= 0");
            table.HasCheckConstraint("ck_model_connection_enabled", "NOT \"Enabled\" OR (length(\"Endpoint\") > 0 AND length(\"Model\") > 0 AND length(\"ProtectedKey\") > 0)");
        });
        b.HasKey(x => x.OrganizationId);
        b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.Endpoint).HasMaxLength(2048);
        b.Property(x => x.Model).HasMaxLength(160);
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}
