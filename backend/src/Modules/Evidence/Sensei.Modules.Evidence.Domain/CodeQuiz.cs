namespace Sensei.Modules.Evidence.Domain;

public sealed class CodeQuizAssessment
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public string StageFingerprint { get; init; } = "";
    public string Title { get; init; } = "";
    public string Model { get; init; } = "";
    public string PayloadJson { get; init; } = "";
    public string Digest { get; init; } = "";
    public string ImpactJson { get; set; } = "[]";
    public DateTimeOffset ReceivedAt { get; init; }
}

public sealed class CodeQuizConceptContribution
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public Guid AssessmentId { get; init; }
    public Guid ConceptId { get; init; }
    public Guid ObservationId { get; init; }
    public string StageFingerprint { get; init; } = "";
    public double Score { get; init; }
    public bool Assisted { get; init; }
    public bool AnswerAware { get; init; }
    public bool IsCurrent { get; set; } = true;
    public string PolicyVersion { get; init; } = "knowledge-code-v1";
    public DateTimeOffset ReceivedAt { get; init; }
}
