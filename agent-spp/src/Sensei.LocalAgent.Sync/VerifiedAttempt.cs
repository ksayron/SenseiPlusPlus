using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed record VerifiedAttempt(int Attempt, Observation[] Observations, int Round = 1,
    bool Locked = false, string? Active = null, Guid? Segment = null, long Sequence = 0)
{
    public Observation For(CodeQuizQuestion q) => Observations.Single(x => x.QuestionId == q.Id);
    public string ChildKind(CodeQuizQuestion q) => For(q).Flagged || q.AssistanceUsed == true ? "Fresh" : "Clarification";
    public bool Eligible(CodeQuizQuestion q) => For(q) is { Flagged: false, Interrupted: false, Kind: not "Clarification" }
        && q.AssistanceUsed == false && q.AnswerAware == false;
}

public sealed partial class CodeQuizService
{
    public static VerificationResult Result(CodeQuizSession s)
    {
        var v = s.Verification ?? throw new AgentException("verification_required");
        return VerificationResult.Calculate(v.Attempt, v.Observations, s.Questions.Select(q => new FinalReportQuestion(q.Id,
            CodeQuizContract.Concepts(q), q.Prompt, q.Answer, q.Score, q.Feedback, q.Rubric, q.FollowsUpQuestionId,
            q.AssistanceUsed, q.AnswerAware)).ToArray());
    }

    public CodeQuizSession SaveVerification(CodeQuizSession s, VerifiedAttempt next, CodeQuizQuestion[] questions)
    {
        if (s.Verification is not { Locked: false } || s.CompletedAt is not null) throw new AgentException("verification_required");
        var updated = s with { Verification = next, Revision = s.Revision + 1, Questions = questions,
            Assisted = questions.Any(q => q.AssistanceUsed == true) };
        Save(updated, s.Revision);
        return updated;
    }
}
