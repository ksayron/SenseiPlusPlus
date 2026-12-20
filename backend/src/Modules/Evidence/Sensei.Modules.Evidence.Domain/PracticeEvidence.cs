namespace Sensei.Modules.Evidence.Domain;

public sealed class PracticeEvidence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public Guid ConceptId { get; set; }
    public Guid RunId { get; set; }
    public string Family { get; set; } = "";
    public string DefinitionHash { get; set; } = "";
    public string Policy { get; set; } = "transfer-v2";
    public double Score { get; set; }
    public double Weight { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}

public static class PracticeEstimatePolicy
{
    public static double? Estimate(IEnumerable<PracticeEvidence> evidence) => Summarize(evidence).Estimate;

    public static PracticeEvidence[] Counted(IEnumerable<PracticeEvidence> evidence) =>
        evidence.GroupBy(x => x.Family).Select(g => g.OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).First())
            .OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).Take(20).ToArray();

    public static double? EstimateCounted(PracticeEvidence[] latest) =>
        latest.Length == 0 ? null : latest.Sum(x => x.Score * x.Weight) / latest.Sum(x => x.Weight);

    public static (double? Estimate, int Count) Summarize(IEnumerable<PracticeEvidence> evidence)
    {
        var latest = Counted(evidence);
        return (EstimateCounted(latest), latest.Length);
    }
}
