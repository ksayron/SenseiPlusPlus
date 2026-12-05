namespace Sensei.Modules.Organizations.Domain;

// Append-only history. A new revision is inserted; old rule text is never updated.
public sealed class ProjectReviewRulesRevision
{
    public Guid OrganizationId { get; private set; }
    public Guid ProjectId { get; private set; }
    public int Revision { get; private set; }
    public string SettingsJson { get; private set; } = "";
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    private ProjectReviewRulesRevision() { }
    public static ProjectReviewRulesRevision Create(Guid organization, Guid project, int revision, string json, Guid actor, DateTimeOffset now)
    {
        if (revision < 1 || string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Invalid review rules revision.");
        return new() { OrganizationId = organization, ProjectId = project, Revision = revision, SettingsJson = json, CreatedBy = actor, CreatedAt = now };
    }
}
