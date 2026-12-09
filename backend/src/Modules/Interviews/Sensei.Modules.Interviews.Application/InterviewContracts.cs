using Sensei.Modules.Interviews.Domain;

namespace Sensei.Modules.Interviews.Application;

public sealed record InterviewSetup(InterviewMode Mode, InterviewTarget TargetKind, string Target, string Level, string Language);
public sealed record InterviewAction(Guid OperationId, Guid? QuestionId = null, string Text = "", string SourceDigest = "");
public sealed record QuestionView(Guid Id, Guid? ParentId, int Position, string Topic, string Prompt, string Answer, bool Assisted, bool AssessmentPending, string? Rubric, string? Explanation);
public sealed record TurnView(Guid Id, Guid? QuestionId, InterviewSpeaker Speaker, string Text, DateTimeOffset CreatedAt);
public sealed record FeedbackView(Guid QuestionId, int? Score, string Summary, string Evidence, string NextStep, string? Followup, string Model);
public sealed record InterviewView(Guid Id, InterviewMode Mode, InterviewTarget TargetKind, string Target, string Level, string Language, string PlanVersion, InterviewStatus Status, DateTimeOffset CreatedAt, int Version, Guid? ActiveQuestionId, bool FollowupRound, string? Failure, string Coverage, IReadOnlyList<QuestionView> Questions, IReadOnlyList<TurnView> Turns, IReadOnlyList<FeedbackView> Feedback, bool OwnerIsInterviewer = false);
public sealed record InterviewSummary(Guid Id, InterviewMode Mode, string Target, string Language, InterviewStatus Status, DateTimeOffset CreatedAt, int Version);
public sealed record GuestInvitation(Guid SessionId, string Invitation, DateTimeOffset ExpiresAt);
public sealed record GuestSession(Guid SessionId, string Token, DateTimeOffset ExpiresAt);
public sealed record QuestionAssessment(int? Score, string Summary, string Evidence, string NextStep, string Followup, string Model);
public sealed record RuntimeAvailability(bool LanguageModel, bool Transcription, bool Speech, string Profile, string Detail);
public sealed record SpeechAudio(byte[] Bytes, string ContentType);
public sealed record InterviewLearningLink(string Topic, string Title, string Url);
public interface IInterviewLearningResources { Task<IReadOnlyList<InterviewLearningLink>> FindAsync(IReadOnlyList<string> topics, CancellationToken ct); }

public interface IInterviewStore
{
    Task<InterviewSession?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<InterviewSummary>> ListAsync(Guid owner, CancellationToken ct);
    Task AddAsync(InterviewSession session, CancellationToken ct);
    Task DeleteAsync(InterviewSession session, CancellationToken ct);
    Task<InterviewSession?> NextWorkAsync(CancellationToken ct);
    Task<bool> IsCurrentAsync(Guid id, int version, CancellationToken ct);
    Task CommitAsync(CancellationToken ct);
}
public interface IInterviewIntelligence
{
    Task<QuestionAssessment> AssessAsync(string language, string level, InterviewQuestion question, CancellationToken ct);
}
public interface ISpeechTranscriber { Task<string> TranscribeAsync(ReadOnlyMemory<byte> wav, string language, CancellationToken ct); }
public interface ISpeechSynthesizer { Task<SpeechAudio> SynthesizeAsync(string text, string language, CancellationToken ct); }
public interface IInterviewRuntimeHealth { Task<RuntimeAvailability> CheckAsync(CancellationToken ct); }
public interface IInterviewEvents { Task ChangedAsync(Guid session, CancellationToken ct); }
public interface IInterviewAccountAccess
{
    Task<bool> CanConductAsync(Guid owner, CancellationToken ct);
    Task<bool> OwnerIsInterviewerAsync(Guid owner, CancellationToken ct);
}
public sealed class InterviewModelUnavailableException : Exception;

public static class InterviewViews
{
    public static InterviewView Map(InterviewSession s, bool guest = false)
    {
        var interviewer = s.IsInterviewer(guest);
        var reveal = interviewer || !s.OwnerIsInterviewer && s.Status == InterviewStatus.Completed;
        return new(s.Id, s.Mode, s.TargetKind, s.Target, s.Level, s.Language, s.PlanVersion, s.Status, s.CreatedAt, s.Version, s.ActiveQuestionId, s.FollowupRound, s.Failure,
            s.Language == "ru" ? "Проверенный набор C#/.NET. Темы выбираются по указанной цели; другие стеки пока не поддерживаются." : "Reviewed C#/.NET question pack. Topics follow your target; other stacks are not yet supported.",
            s.Questions.OrderBy(q => q.Position).Select(q => new QuestionView(q.Id, q.ParentId, q.Position, q.Topic, q.Prompt, q.Answer, q.Assisted, q.AssessmentPending, reveal ? q.Rubric : null, reveal ? q.Explanation : null)).ToArray(),
            s.Turns.Where(t => reveal || t.Speaker != InterviewSpeaker.Observation).OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).Select(t => new TurnView(t.Id, t.QuestionId, t.Speaker, t.Text, t.CreatedAt)).ToArray(),
            reveal ? s.Feedback.Select(f => new FeedbackView(f.QuestionId, f.Score, f.Summary, f.Evidence, f.NextStep, interviewer ? f.Followup : null, f.Model)).ToArray() : [], s.OwnerIsInterviewer);
    }
}
