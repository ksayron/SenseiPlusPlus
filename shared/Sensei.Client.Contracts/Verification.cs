namespace Sensei.Client.Contracts;

// Only reviewed identities with a corresponding detector can be allowed.
public sealed record VerificationPolicy(string[] Exceptions, int Version = 1)
{
    public static readonly string[] Supported = ["Teams", "Slack", "Zoom", "https://teams.microsoft.com",
        "https://teams.cloud.microsoft", "https://app.slack.com", "https://meet.google.com"];
    public void Validate()
    {
        if (Version != 1 || Exceptions is null || Exceptions.Distinct().Count() != Exceptions.Length ||
            Exceptions.Any(x => !Supported.Contains(x))) throw new ArgumentException("invalid_verification_policy");
    }
}

public sealed record Observation(string QuestionId, bool Ai = false, bool Switch = false, int Pastes = 0,
    int Characters = 0, int Copies = 0, bool Interrupted = false, string? Kind = null)
{
    public bool Flagged => Ai || Switch || Pastes > 0;
}

public sealed record VerifiedCredit(string Id, decimal? Raw, decimal? Adjusted, bool Flagged, decimal? Recovery);
public sealed record VerificationResult(int Attempt, Observation[] Observations, VerifiedCredit[] Credits,
    decimal? Raw, decimal? Adjusted, bool Deductions, int Version = 1)
{
    // Release gate. No client setting or report payload may activate an unqualified sensor.
    public static bool Qualified => false;

    public static VerificationResult Calculate(int attempt, Observation[] observations, FinalReportQuestion[] questions)
        => Compute(attempt, observations, questions, Qualified);

    public static VerificationResult Compute(int attempt, Observation[] observations, FinalReportQuestion[] questions, bool deductions)
    {
        static void Require(bool ok) { if (!ok) throw new ArgumentException("invalid_verification"); }
        Require(attempt >= 1 && observations is { Length: > 0 and <= 10 } && observations.Length == questions.Length &&
            observations.All(x => x is not null && x.Pastes is >= 0 and <= 100000 && x.Copies is >= 0 and <= 100000 &&
                x.Characters >= 0 && (x.Pastes > 0 || x.Characters == 0)) &&
            observations.Select(x => x.QuestionId).SequenceEqual(questions.Select(q => q.Id)) &&
            questions.All(q => q.AssistanceUsed.HasValue && q.AnswerAware == false &&
                (q.Score == null || q.Score is >= 0 and <= 1)));
        var roots = questions.Where(q => q.FollowsUpQuestionId is null).ToArray();
        var children = questions.Where(q => q.FollowsUpQuestionId is not null).ToArray();
        Require(roots.Length is >= 1 and <= 7 && children.Length <= 3 &&
            children.Select(q => q.FollowsUpQuestionId).Distinct().Count() == children.Length &&
            children.All(c => roots.Any(r => r.Id == c.FollowsUpQuestionId && r.ConceptIds.SequenceEqual(c.ConceptIds))));
        var byId = observations.ToDictionary(x => x.QuestionId);
        var credits = roots.Select(q =>
        {
            var signal = byId[q.Id];
            Require(signal.Kind is null);
            var child = children.SingleOrDefault(c => c.FollowsUpQuestionId == q.Id);
            var flagged = signal.Flagged;
            decimal? recovery = null;
            if (child is not null)
            {
                var follow = byId[child.Id];
                var fresh = signal.Flagged || q.AssistanceUsed == true;
                Require(follow.Kind == (fresh ? "Fresh" : "Clarification") && (fresh || q.Score is > 0 and < 1));
                flagged |= follow.Flagged;
                if (fresh && !follow.Flagged && !follow.Interrupted && child.AssistanceUsed == false)
                    recovery = (decimal?)child.Score;
            }
            var raw = (decimal?)q.Score;
            var adjusted = deductions && flagged ? raw * (0.25m + 0.50m * (recovery ?? 0)) : raw;
            return new VerifiedCredit(q.Id, raw, adjusted, flagged, recovery);
        }).ToArray();
        return new(attempt, observations, credits, credits.Average(x => x.Raw), credits.Average(x => x.Adjusted), deductions);
    }

    public void Validate(FinalReportQuestion[] questions)
    {
        var expected = Calculate(Attempt, Observations, questions);
        if (Version != 1 || Deductions != Qualified || Raw != expected.Raw || Adjusted != expected.Adjusted ||
            Credits is null || !Credits.SequenceEqual(expected.Credits)) throw new ArgumentException("invalid_verification");
    }
}
