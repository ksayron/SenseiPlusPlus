namespace Sensei.Modules.Interviews.Domain;

public enum InterviewMode { Text, Voice, Human }
public enum InterviewTarget { Role, Topics, Vacancy }
public enum InterviewStatus { Active, Paused, ReviewPending, ReviewFailed, Completed, Cancelled }
public enum InterviewSpeaker { Candidate, Interviewer, Assistant, Help, Observation }

public sealed class InterviewSession
{
    private InterviewSession() { }
    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public bool OwnerIsInterviewer { get; private set; }
    public InterviewMode Mode { get; private set; }
    public InterviewTarget TargetKind { get; private set; }
    public string Target { get; private set; } = "";
    public string Level { get; private set; } = "";
    public string Language { get; private set; } = "en";
    public string PlanVersion { get; private set; } = "csharp-interview-v1";
    public InterviewStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public int Version { get; private set; }
    public bool FollowupRound { get; private set; }
    public bool AllowFollowups { get; private set; }
    public Guid? ActiveQuestionId { get; private set; }
    public string? Failure { get; private set; }
    public List<InterviewQuestion> Questions { get; private set; } = [];
    public List<InterviewTurn> Turns { get; private set; } = [];
    public List<InterviewFeedback> Feedback { get; private set; } = [];
    public List<InterviewGuestGrant> Guests { get; private set; } = [];
    public List<InterviewCommandReceipt> Receipts { get; private set; } = [];

    public static InterviewSession Create(Guid ownerId, InterviewMode mode, InterviewTarget kind, string target, string level, string language, DateTimeOffset now, bool ownerIsInterviewer = false)
    {
        if (ownerId == Guid.Empty || mode is not (InterviewMode.Voice or InterviewMode.Human) || !Enum.IsDefined(kind)) throw new ArgumentException("Invalid interview owner or mode.");
        if (language is not ("en" or "ru")) throw new ArgumentException("Choose English or Russian.");
        if (string.IsNullOrWhiteSpace(target) || target.Length > 12000) throw new ArgumentException("An interview target of at most 12000 characters is required.");
        if (level is not ("junior" or "middle" or "senior")) throw new ArgumentException("Choose an experience level.");
        if (ownerIsInterviewer && mode != InterviewMode.Human) throw new ArgumentException("Work interviews require the video format.");
        return new() { Id = Guid.NewGuid(), OwnerId = ownerId, OwnerIsInterviewer = ownerIsInterviewer, Mode = mode, TargetKind = kind, Target = target.Trim(), Level = level, Language = language, Status = InterviewStatus.Active, CreatedAt = now, Version = 1 };
    }
    public bool IsInterviewer(bool guest) => OwnerIsInterviewer != guest;
    public void CheckVersion(int expected) { if (Version != expected) throw new InterviewVersionException(); }
    public void Touch() => Version++;
    public void RequireActive() { if (Status != InterviewStatus.Active) throw new InvalidOperationException("The interview is not active."); }
    public void SetQuestion(Guid questionId) { RequireActive(); if (!Questions.Any(q => q.Id == questionId)) throw new ArgumentException("Unknown question."); ActiveQuestionId = questionId; Touch(); }
    public void EndQuestions() { RequireActive(); ActiveQuestionId = null; Touch(); }
    public void Pause() { RequireActive(); Status = InterviewStatus.Paused; Touch(); }
    public void Resume() { if (Status != InterviewStatus.Paused) throw new InvalidOperationException("The interview is not paused."); Status = InterviewStatus.Active; Touch(); }
    public void RequestReview(bool allowFollowups)
    {
        if (Status is not (InterviewStatus.Active or InterviewStatus.ReviewFailed)) throw new InvalidOperationException("The interview cannot be submitted now.");
        if (Questions.Any(q => string.IsNullOrWhiteSpace(q.Answer))) throw new InvalidOperationException("Answer or explicitly skip every question before submitting.");
        AllowFollowups = allowFollowups && !FollowupRound; Status = InterviewStatus.ReviewPending; Failure = null; Touch();
    }
    public void FinishFollowups() { FollowupRound = true; AllowFollowups = false; Status = InterviewStatus.Active; ActiveQuestionId = Questions.FirstOrDefault(q => string.IsNullOrWhiteSpace(q.Answer))?.Id; Touch(); }
    public void Complete(DateTimeOffset now) { Status = InterviewStatus.Completed; CompletedAt = now; CloseGuests(); Touch(); }
    public void FailReview() { Status = InterviewStatus.ReviewFailed; Failure = "model_unavailable"; Touch(); }
    public void LiveFailed() { Failure = "model_unavailable"; Touch(); }
    public void ClearFailure() => Failure = null;
    public void Cancel(DateTimeOffset now)
    {
        if (Status is InterviewStatus.Completed or InterviewStatus.Cancelled) throw new InvalidOperationException("The interview has already ended.");
        Status = InterviewStatus.Cancelled; CompletedAt = now; CloseGuests(); Touch();
    }
    public bool GuestAccessAllowed => Mode == InterviewMode.Human && Status is InterviewStatus.Active or InterviewStatus.Paused;
    public void CloseGuests() { foreach (var guest in Guests) guest.Revoke(); }
    public void AddQuestion(InterviewQuestion question) { if (question.SessionId != Id || Questions.Count >= 16) throw new InvalidOperationException("Interview question limit reached."); Questions.Add(question); ActiveQuestionId ??= question.Id; }
}

public sealed class InterviewVersionException : Exception;

public sealed class InterviewQuestion
{
    private InterviewQuestion() { }
    public Guid Id { get; private set; }
    public Guid SessionId { get; private set; }
    public Guid? ParentId { get; private set; }
    public int Position { get; private set; }
    public string Topic { get; private set; } = "";
    public string Prompt { get; private set; } = "";
    public string Rubric { get; private set; } = "";
    public string Explanation { get; private set; } = "";
    public string Answer { get; private set; } = "";
    public bool Assisted { get; private set; }
    public bool AssessmentPending { get; private set; }
    public static InterviewQuestion Create(Guid session, int position, string topic, string prompt, string rubric, string explanation, Guid? parent = null) => new() { Id = Guid.NewGuid(), SessionId = session, Position = position, Topic = topic, Prompt = prompt, Rubric = rubric, Explanation = explanation, ParentId = parent };
    public void Draft(string answer) { if (answer.Length > 8000) throw new ArgumentException("Answer exceeds 8000 characters."); Answer = answer; }
    public void Append(string answer) => Draft(string.IsNullOrEmpty(Answer) ? answer : Answer + "\n" + answer);
    public void MarkAssisted() => Assisted = true;
    public void RequestAssessment() => AssessmentPending = true;
    public void AssessmentFinished() => AssessmentPending = false;
}

public sealed class InterviewTurn
{
    private InterviewTurn() { }
    public Guid Id { get; private set; }
    public Guid SessionId { get; private set; }
    public Guid? QuestionId { get; private set; }
    public Guid OperationId { get; private set; }
    public InterviewSpeaker Speaker { get; private set; }
    public string Text { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public static InterviewTurn Create(Guid session, Guid? question, Guid operation, InterviewSpeaker speaker, string text, DateTimeOffset now)
    {
        if (operation == Guid.Empty || string.IsNullOrWhiteSpace(text) || text.Length > 8000) throw new ArgumentException("A bounded turn and operation ID are required.");
        return new() { Id = Guid.NewGuid(), SessionId = session, QuestionId = question, OperationId = operation, Speaker = speaker, Text = text, CreatedAt = now };
    }
}

public sealed class InterviewFeedback
{
    private InterviewFeedback() { }
    public Guid Id { get; private set; }
    public Guid SessionId { get; private set; }
    public Guid QuestionId { get; private set; }
    public int? Score { get; private set; }
    public string Summary { get; private set; } = "";
    public string Evidence { get; private set; } = "";
    public string NextStep { get; private set; } = "";
    public string Followup { get; private set; } = "";
    public string Model { get; private set; } = "";
    public static InterviewFeedback Create(Guid session, Guid question, int? score, string summary, string evidence, string nextStep, string followup, string model) => new() { Id = Guid.NewGuid(), SessionId = session, QuestionId = question, Score = score, Summary = summary, Evidence = evidence, NextStep = nextStep, Followup = followup, Model = model };
}

public sealed class InterviewGuestGrant
{
    private InterviewGuestGrant() { }
    public Guid Id { get; private set; }
    public Guid SessionId { get; private set; }
    public string InvitationHash { get; private set; } = "";
    public string? SessionHash { get; private set; }
    public DateTimeOffset InvitationExpiresAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public bool Revoked { get; private set; }
    public static InterviewGuestGrant Create(Guid session, string hash, DateTimeOffset now) => new() { Id = Guid.NewGuid(), SessionId = session, InvitationHash = hash, InvitationExpiresAt = now.AddMinutes(15), ExpiresAt = now.AddHours(2) };
    public bool CanJoin(DateTimeOffset now) => !Revoked && SessionHash is null && now < InvitationExpiresAt && now < ExpiresAt;
    public void Join(string hash, DateTimeOffset now) { if (!CanJoin(now)) throw new InvalidOperationException("The invitation has expired or was already used."); SessionHash = hash; }
    public bool Valid(DateTimeOffset now) => !Revoked && SessionHash is not null && now < ExpiresAt;
    public void Revoke() => Revoked = true;
}

public sealed class InterviewCommandReceipt
{
    private InterviewCommandReceipt() { }
    public Guid Id { get; private set; }
    public Guid SessionId { get; private set; }
    public Guid OperationId { get; private set; }
    public string Fingerprint { get; private set; } = "";
    public string AudioDigest { get; private set; } = "";
    public Guid? QuestionId { get; private set; }
    public bool Guest { get; private set; }
    public string Action { get; private set; } = "";
    public static InterviewCommandReceipt Create(Guid session, Guid operation, string fingerprint, string audioDigest, Guid? question, bool guest, string action) => new() { Id = Guid.NewGuid(), SessionId = session, OperationId = operation, Fingerprint = fingerprint, AudioDigest = audioDigest, QuestionId = question, Guest = guest, Action = action };
}
