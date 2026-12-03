using System.Text.Json;

namespace Sensei.Modules.Evidence.Domain;

public sealed record KnowledgeImpact(Guid ConceptId, double? Before, double? After, double? Score, bool Applied, Guid? ObservationId);

/// <summary>A committed practice result and all the concepts it actually assessed.</summary>
public sealed class KnowledgeChange
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid AttemptId { get; init; }
    public Guid SessionId { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }
    public string ImpactsJson { get; init; } = "[]";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}
