namespace Sensei.Modules.Learning.Domain;

public sealed class MaterialConcept
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid MaterialId { get; init; }
    public Guid ConceptId { get; init; }
}

public sealed class MaterialReading
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public Guid MaterialVersionId { get; init; }
    public DateTimeOffset? LastOpenedAt { get; set; }
    public bool IsRead { get; set; }
    public bool IsBookmarked { get; set; }
    public int BlockIndex { get; set; }
    public int Version { get; set; } = 1;
}
