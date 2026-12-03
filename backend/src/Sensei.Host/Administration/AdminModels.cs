using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Administration;

public enum StaffRole { Learner, Editor, Admin }

public sealed class AccountAccess
{
    public Guid OwnerId { get; set; }
    public StaffRole Role { get; set; }
    public bool Suspended { get; set; }
    public bool Banned { get; set; }
    public DateTimeOffset? BanUntil { get; set; }
    public string Reason { get; set; } = "";
    public int Version { get; set; } = 1;
    public bool IsBlocked(DateTimeOffset now) => Suspended || Banned && (BanUntil is null || BanUntil > now);
}

public sealed class AuthoringDraft
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Key { get; set; } = "";
    public int Revision { get; set; }
    public string Title { get; set; } = "";
    public string ConceptKey { get; set; } = "";
    public string Locale { get; set; } = "en";
    public string DefinitionJson { get; set; } = "{}";
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? PublishedPackId { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class AdminAuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ActorId { get; set; }
    public string Actor { get; set; } = "";
    public string Scope { get; set; } = "Content";
    public string Action { get; set; } = "";
    public string TargetType { get; set; } = "";
    public Guid TargetId { get; set; }
    public string Target { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTimeOffset RecordedAt { get; set; }
}

internal sealed class AccountAccessMapping : IEntityTypeConfiguration<AccountAccess>
{
    public void Configure(EntityTypeBuilder<AccountAccess> b)
    {
        b.ToTable("account_access", "administration"); b.HasKey(x => x.OwnerId);
        b.HasOne<UserAccount>().WithOne().HasForeignKey<AccountAccess>(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Reason).HasMaxLength(2000);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => x.Role);
    }
}
internal sealed class AuthoringDraftMapping : IEntityTypeConfiguration<AuthoringDraft>
{
    public void Configure(EntityTypeBuilder<AuthoringDraft> b)
    {
        b.ToTable("authoring_drafts", "administration"); b.HasKey(x => x.Id);
        b.Property(x => x.Key).HasMaxLength(101); b.Property(x => x.Title).HasMaxLength(240);
        b.Property(x => x.ConceptKey).HasMaxLength(160); b.Property(x => x.Locale).HasMaxLength(32);
        b.Property(x => x.DefinitionJson).HasColumnType("jsonb");
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.Key, x.Revision }).IsUnique();
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LearningPackVersion>().WithMany().HasForeignKey(x => x.PublishedPackId).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class AdminAuditMapping : IEntityTypeConfiguration<AdminAuditEntry>
{
    public void Configure(EntityTypeBuilder<AdminAuditEntry> b)
    {
        b.ToTable("audit_entries", "administration"); b.HasKey(x => x.Id);
        b.Property(x => x.Actor).HasMaxLength(240); b.Property(x => x.Action).HasMaxLength(80);
        b.Property(x => x.Scope).HasMaxLength(24); b.Property(x => x.TargetType).HasMaxLength(32);
        b.Property(x => x.Target).HasMaxLength(240); b.Property(x => x.Details).HasMaxLength(4000);
        b.HasIndex(x => new { x.Scope, x.RecordedAt }); b.HasIndex(x => x.TargetId);
    }
}
