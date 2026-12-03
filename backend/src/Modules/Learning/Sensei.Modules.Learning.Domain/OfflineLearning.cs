namespace Sensei.Modules.Learning.Domain;

public sealed class OfflineDevice
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public DateTimeOffset RegisteredAt { get; init; }
}
public sealed class OfflinePackGrant
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public string Digest { get; init; } = "";
    public string ContentJson { get; init; } = "{}";
    // Null denotes a legacy grant whose original issuance time was not recorded.
    public DateTimeOffset? IssuedAt { get; init; }
}
public sealed class SyncOperationReceipt
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public Guid OperationId { get; init; }
    public string Digest { get; init; } = "";
    public string ResultJson { get; init; } = "{}";
}
public sealed class SyncHead
{
    public Guid Id { get; init; }
    public long Sequence { get; set; }
    public string Digest { get; set; } = "";
    public string SnapshotJson { get; set; } = "{}";
}
public sealed class SyncChange
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public long Sequence { get; init; }
    public string Digest { get; init; } = "";
    public string SnapshotJson { get; init; } = "{}";
}
public sealed class LearningPreference
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public Guid ConceptId { get; init; }
    public bool Interested { get; set; }
    public string? SelfAssessment { get; set; }
    public int AssessmentVersion { get; set; }
    public int InterestVersion { get; set; }
}

public sealed record ReviewObservation(Guid SessionId, int? Score, bool Assisted, bool AnswerAware, DateTimeOffset ReceivedAt);
public sealed record ReviewDue(Guid ConceptId, int Stage, DateTimeOffset DueAt, string PolicyVersion);
public sealed record OfflineAssetSource(string Url, string ContentType, string Base64);
public sealed class OfflinePolicy
{
    public int[] ReviewIntervals { get; }
    public OfflineAssetSource[] Assets { get; }
    public string Version => "review-v1:" + string.Join('-', ReviewIntervals);
    public OfflinePolicy(int[]? intervals = null, OfflineAssetSource[]? assets = null)
    {
        Assets = assets ?? [];
        ReviewIntervals = intervals ?? [1, 3, 7, 14, 30];
        if (ReviewIntervals.Length == 0 || ReviewIntervals.Length > 20 || ReviewIntervals.Any(x => x < 1 || x > 3650) || !ReviewIntervals.SequenceEqual(ReviewIntervals.Distinct().Order()))
            throw new ArgumentException("Review intervals must be increasing positive day counts.");
    }
    public ReviewDue? Schedule(Guid concept, IEnumerable<ReviewObservation> observations)
    {
        var stage = -1;
        DateTimeOffset? due = null;
        // Receipt time is authoritative. Multiple answers in one session never advance twice.
        foreach (var observation in observations.Where(x => x.Score is not null && !x.AnswerAware).OrderBy(x => x.ReceivedAt).ThenBy(x => x.SessionId).GroupBy(x => x.SessionId).Select(x => x.First()))
        {
            if (observation.Score is null || observation.AnswerAware) continue;
            if (observation.Score == 0) stage = 0;
            else if (!observation.Assisted && (due is null || observation.ReceivedAt >= due)) stage = Math.Min(stage + 1, ReviewIntervals.Length - 1);
            if (stage >= 0) due = observation.ReceivedAt.AddDays(ReviewIntervals[stage]);
        }
        return due is { } value ? new(concept, stage, value, Version) : null;
    }
}
