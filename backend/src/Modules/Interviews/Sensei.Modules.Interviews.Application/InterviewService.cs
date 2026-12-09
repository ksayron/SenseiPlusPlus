using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Interviews.Domain;

namespace Sensei.Modules.Interviews.Application;

public sealed class InterviewWorkControl
{
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> active = new();
    public CancellationTokenSource Begin(Guid id, CancellationToken stopping) { Cancel(id); var cts = CancellationTokenSource.CreateLinkedTokenSource(stopping); active[id] = cts; return cts; }
    public void End(Guid id, CancellationTokenSource cts) { active.TryRemove(new KeyValuePair<Guid, CancellationTokenSource>(id, cts)); cts.Dispose(); }
    public void Cancel(Guid id) { if (active.TryGetValue(id, out var cts)) try { cts.Cancel(); } catch (ObjectDisposedException) { } }
}

public sealed class InterviewService(IInterviewStore store, TimeProvider clock, IInterviewEvents events, InterviewWorkControl work, IInterviewAccountAccess access)
{
    public async Task<InterviewView> CreateAsync(Guid owner, InterviewSetup setup, CancellationToken ct)
    {
        if ((await store.ListAsync(owner, ct)).Count(s => s.Status is InterviewStatus.Active or InterviewStatus.Paused or InterviewStatus.ReviewPending) >= 10) throw new InvalidOperationException("Finish or cancel an existing interview first.");
        var ownerIsInterviewer = await access.OwnerIsInterviewerAsync(owner, ct);
        var s = InterviewSession.Create(owner, setup.Mode, setup.TargetKind, setup.Target, setup.Level, setup.Language, clock.GetUtcNow(), ownerIsInterviewer);
        InterviewCatalog.Populate(s);
        if (s.Mode == InterviewMode.Voice) s.Turns.Add(InterviewTurn.Create(s.Id, s.ActiveQuestionId, Guid.NewGuid(), InterviewSpeaker.Assistant, s.Questions[0].Prompt, clock.GetUtcNow()));
        await store.AddAsync(s, ct); await store.CommitAsync(ct); return InterviewViews.Map(s);
    }
    public async Task<IReadOnlyList<InterviewSummary>> ListAsync(Guid owner, CancellationToken ct)
    { await access.OwnerIsInterviewerAsync(owner, ct); return await store.ListAsync(owner, ct); }
    public async Task<InterviewSession> OwnedAsync(Guid owner, Guid id, CancellationToken ct)
    {
        var s = await store.GetAsync(id, ct);
        if (s is null || s.OwnerId != owner) throw new ResourceNotFoundException();
        if (s.OwnerIsInterviewer != await access.OwnerIsInterviewerAsync(owner, ct)) throw new ResourceNotFoundException();
        return s;
    }
    public async Task<InterviewView> GetAsync(Guid owner, Guid id, CancellationToken ct) => InterviewViews.Map(await OwnedAsync(owner, id, ct));
    public async Task DeleteAsync(Guid owner, Guid id, int version, CancellationToken ct)
    {
        var s = await OwnedAsync(owner, id, ct); s.CheckVersion(version); work.Cancel(id); s.CloseGuests();
        await store.DeleteAsync(s, ct); await store.CommitAsync(ct); await events.ChangedAsync(id, ct);
    }
    public async Task<InterviewView> CommandAsync(Guid owner, Guid id, int version, string action, InterviewAction command, CancellationToken ct)
    {
        var s = await OwnedAsync(owner, id, ct);
        return await ApplyAsync(s, version, action, command, false, ct);
    }
    public async Task<InterviewView> GuestCommandAsync(Guid id, string token, int version, string action, InterviewAction command, CancellationToken ct)
    {
        var s = await GuestAsync(id, token, ct);
        if (s.OwnerIsInterviewer ? action is not ("turn" or "help") : action is not ("next" or "observation" or "turn")) throw new UnauthorizedAccessException("This action belongs to the other participant.");
        return await ApplyAsync(s, version, action, command, true, ct);
    }
    private async Task<InterviewView> ApplyAsync(InterviewSession s, int version, string action, InterviewAction c, bool guest, CancellationToken ct)
    {
        var interviewer = s.IsInterviewer(guest);
        if (s.OwnerIsInterviewer && !guest && action is not ("turn" or "next" or "observation" or "pause" or "resume" or "cancel" or "complete" or "retry" or "assess" or "skip"))
            throw new UnauthorizedAccessException("This action belongs to the candidate.");
        if (c.OperationId == Guid.Empty) throw new ArgumentException("An operation ID is required.");
        if (c.Text is null || c.SourceDigest is null) throw new ArgumentException("Command text and digest cannot be null.");
        var fingerprint = Hash(JsonSerializer.Serialize(new { action, c.QuestionId, c.Text, c.SourceDigest, guest }));
        var previous = s.Receipts.SingleOrDefault(t => t.OperationId == c.OperationId);
        if (previous is not null)
        {
            if (!Same(previous.Fingerprint, fingerprint)) throw new InvalidOperationException("Operation ID was reused with different content.");
            return InterviewViews.Map(s, guest);
        }
        s.CheckVersion(version);
        var q = c.QuestionId.HasValue ? s.Questions.SingleOrDefault(q => q.Id == c.QuestionId) ?? throw new ArgumentException("Unknown question.") : null;
        var now = clock.GetUtcNow();
        if (action is not ("resume" or "cancel" or "help" or "complete" or "submit" or "retry")) s.RequireActive();
        switch (action)
        {
            case "draft":
                if (q is null) throw new ArgumentException("Choose a question."); q.Draft(c.Text); s.Touch(); break;
            case "turn":
                if (q is null || s.ActiveQuestionId != q.Id) throw new InvalidOperationException("This answer belongs to an older question.");
                work.Cancel(s.Id);
                s.Turns.Add(InterviewTurn.Create(s.Id, q.Id, c.OperationId, interviewer ? InterviewSpeaker.Interviewer : InterviewSpeaker.Candidate, c.Text.Trim(), now));
                if (!interviewer) { q.Append(c.Text.Trim()); q.RequestAssessment(); s.ClearFailure(); }
                s.Touch(); break;
            case "skip":
                work.Cancel(s.Id);
                if (q is null) throw new ArgumentException("Choose a question."); q.Draft(s.Language == "ru" ? "[Пропущено]" : "[Skipped]"); if (s.Mode == InterviewMode.Voice) q.RequestAssessment(); else q.AssessmentFinished(); s.Touch(); break;
            case "assess":
                work.Cancel(s.Id);
                if (q is null || string.IsNullOrWhiteSpace(q.Answer)) throw new ArgumentException("Answer the question first."); q.RequestAssessment(); s.ClearFailure(); s.Touch(); break;
            case "next":
                if (q is null) throw new ArgumentException("Choose a question.");
                work.Cancel(s.Id); foreach (var question in s.Questions) question.AssessmentFinished(); s.SetQuestion(q.Id); break;
            case "pause":
                work.Cancel(s.Id); s.Pause(); s.Turns.Add(InterviewTurn.Create(s.Id, s.ActiveQuestionId, c.OperationId, interviewer ? InterviewSpeaker.Interviewer : InterviewSpeaker.Help, interviewer ? (s.Language == "ru" ? "Интервьюер приостановил собеседование." : "The interviewer paused the interview.") : (s.Language == "ru" ? "Запрошена пауза." : "Pause requested."), now)); break;
            case "resume": s.Resume(); break;
            case "cancel": work.Cancel(s.Id); s.Cancel(now); break;
            case "help":
                if (s.Status is not (InterviewStatus.Active or InterviewStatus.Paused) || q is null) throw new InvalidOperationException("Help is available during the interview.");
                q.MarkAssisted(); s.Turns.Add(InterviewTurn.Create(s.Id, q.Id, c.OperationId, InterviewSpeaker.Help, q.Explanation, now)); s.Touch(); break;
            case "observation":
                if (!interviewer) throw new UnauthorizedAccessException("Human observations belong to the interviewer.");
                s.Turns.Add(InterviewTurn.Create(s.Id, q?.Id, c.OperationId, InterviewSpeaker.Observation, c.Text.Trim(), now)); s.Touch(); break;
            case "submit":
            case "complete":
                work.Cancel(s.Id);
                if (s.Mode != InterviewMode.Text && c.Text == "skip-unanswered") foreach (var item in s.Questions.Where(q => string.IsNullOrWhiteSpace(q.Answer))) item.Draft(s.Language == "ru" ? "[Пропущено]" : "[Skipped]");
                s.RequestReview(action == "submit" && s.Mode == InterviewMode.Text); s.CloseGuests(); break;
            case "retry":
                if (s.Status != InterviewStatus.ReviewFailed) throw new InvalidOperationException("Only a failed review can be retried.");
                s.RequestReview(s.AllowFollowups); break;
            default: throw new ArgumentException("Unknown interview action.");
        }
        s.Receipts.Add(InterviewCommandReceipt.Create(s.Id, c.OperationId, fingerprint, c.SourceDigest, c.QuestionId, guest, action));
        await store.CommitAsync(ct); await events.ChangedAsync(s.Id, ct); return InterviewViews.Map(s, guest);
    }
    public async Task<GuestInvitation> InviteAsync(Guid owner, Guid id, int version, CancellationToken ct)
    {
        var s = await OwnedAsync(owner, id, ct); s.CheckVersion(version);
        if (!s.GuestAccessAllowed) throw new InvalidOperationException("Only an active human interview accepts guests.");
        s.CloseGuests(); var token = Token(); var grant = InterviewGuestGrant.Create(id, Hash(token), clock.GetUtcNow()); s.Guests.Add(grant); s.Touch();
        await store.CommitAsync(ct); await events.ChangedAsync(id, ct); return new(id, token, grant.InvitationExpiresAt);
    }
    public async Task RevokeAsync(Guid owner, Guid id, int version, CancellationToken ct)
    {
        var s = await OwnedAsync(owner, id, ct); s.CheckVersion(version); s.CloseGuests(); s.Touch(); await store.CommitAsync(ct); await events.ChangedAsync(id, ct);
    }
    public async Task<GuestSession> JoinAsync(Guid id, string invitation, CancellationToken ct)
    {
        var s = await store.GetAsync(id, ct);
        if (s is null || !s.GuestAccessAllowed || invitation is null || invitation.Length != 64) throw new UnauthorizedAccessException("Invitation unavailable.");
        await access.OwnerIsInterviewerAsync(s.OwnerId, ct);
        var grant = s.Guests.SingleOrDefault(g => Same(g.InvitationHash, Hash(invitation)) && g.CanJoin(clock.GetUtcNow()));
        if (grant is null) throw new UnauthorizedAccessException("Invitation unavailable.");
        var token = Token(); grant.Join(Hash(token), clock.GetUtcNow()); s.Touch(); await store.CommitAsync(ct); await events.ChangedAsync(id, ct); return new(id, token, grant.ExpiresAt);
    }
    public async Task<InterviewSession> GuestAsync(Guid id, string token, CancellationToken ct)
    {
        if (token.Length != 64) throw new UnauthorizedAccessException("Guest session unavailable.");
        var s = await store.GetAsync(id, ct);
        if (s is null || !s.GuestAccessAllowed || !s.Guests.Any(g => g.Valid(clock.GetUtcNow()) && Same(g.SessionHash!, Hash(token)))) throw new UnauthorizedAccessException("Guest session unavailable.");
        await access.OwnerIsInterviewerAsync(s.OwnerId, ct);
        return s;
    }
    public async Task<InterviewView> GuestViewAsync(Guid id, string token, CancellationToken ct) => InterviewViews.Map(await GuestAsync(id, token, ct), true);
    private static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static bool Same(string left, string right) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));
}

public sealed class InterviewProcessor(IInterviewStore store, IInterviewIntelligence model, IInterviewEvents events, InterviewWorkControl control, TimeProvider clock)
{
    public async Task ProcessOneAsync(CancellationToken stopping, Guid? sessionId = null)
    {
        var s = sessionId.HasValue ? await store.GetAsync(sessionId.Value, stopping) : await store.NextWorkAsync(stopping);
        if (s is null || s.Status != InterviewStatus.ReviewPending && !(s.Status == InterviewStatus.Active && s.Questions.Any(q => q.Id == s.ActiveQuestionId && q.AssessmentPending))) return;
        var version = s.Version; var review = s.Status == InterviewStatus.ReviewPending;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping); timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var work = control.Begin(s.Id, timeout.Token);
        try
        {
            var questions = review ? s.Questions.OrderBy(q => q.Position).ToArray() : s.Questions.Where(q => q.AssessmentPending && q.Id == s.ActiveQuestionId).ToArray();
            var results = new List<(InterviewQuestion Question, QuestionAssessment Assessment)>();
            foreach (var q in questions)
            {
                var assessment = q.Answer is "[Skipped]" or "[Пропущено]"
                    ? new QuestionAssessment(null, s.Language == "ru" ? "Вопрос пропущен." : "Question skipped.", "", q.Explanation, "", "not-assessed")
                    : await model.AssessAsync(s.Language, s.Level, q, work.Token);
                if (!await store.IsCurrentAsync(s.Id, version, stopping)) return;
                results.Add((q, assessment));
            }
            if (!await store.IsCurrentAsync(s.Id, version, stopping)) return;
            foreach (var (q, a) in results)
            {
                foreach (var old in s.Feedback.Where(f => f.QuestionId == q.Id).ToArray()) s.Feedback.Remove(old);
                s.Feedback.Add(InterviewFeedback.Create(s.Id, q.Id, a.Score, a.Summary, a.Evidence, a.NextStep, a.Followup, a.Model)); q.AssessmentFinished();
            }
            if (review)
            {
                if (s.AllowFollowups)
                    foreach (var (q, a) in results.Where(x => x.Question.ParentId is null && !string.IsNullOrWhiteSpace(x.Assessment.Followup)).Take(3))
                        s.AddQuestion(InterviewQuestion.Create(s.Id, s.Questions.Count, q.Topic, a.Followup, q.Rubric, q.Explanation, q.Id));
                if (s.Questions.Any(q => string.IsNullOrWhiteSpace(q.Answer))) s.FinishFollowups(); else s.Complete(clock.GetUtcNow());
            }
            else if (s.Mode == InterviewMode.Voice && results.Count > 0)
            {
                var (q, a) = results[0]; InterviewQuestion? next = null;
                if (q.ParentId is null && !string.IsNullOrWhiteSpace(a.Followup) && !s.Questions.Any(x => x.ParentId == q.Id))
                { next = InterviewQuestion.Create(s.Id, s.Questions.Count, q.Topic, a.Followup, q.Rubric, q.Explanation, q.Id); s.AddQuestion(next); }
                next ??= s.Questions.OrderBy(q => q.Position).FirstOrDefault(q => string.IsNullOrWhiteSpace(q.Answer));
                if (next is not null) { s.SetQuestion(next.Id); s.Turns.Add(InterviewTurn.Create(s.Id, next.Id, Guid.NewGuid(), InterviewSpeaker.Assistant, next.Prompt, clock.GetUtcNow())); }
                else s.EndQuestions();
            }
            else s.Touch();
            await store.CommitAsync(stopping); await events.ChangedAsync(s.Id, stopping);
        }
        catch (Exception error) when (error is InterviewModelUnavailableException or OperationCanceledException or InterviewVersionException or ConcurrencyConflictException)
        {
            if (!stopping.IsCancellationRequested && await store.IsCurrentAsync(s.Id, version, stopping))
            {
                if (review) s.FailReview();
                else { foreach (var q in s.Questions) q.AssessmentFinished(); s.LiveFailed(); }
                await store.CommitAsync(stopping); await events.ChangedAsync(s.Id, stopping);
            }
        }
        finally { control.End(s.Id, work); }
    }
}
