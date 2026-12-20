using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

public sealed partial class AgentOperations
{
    private readonly SemaphoreSlim exchangeLock = new(1, 1);
    private ForegroundMonitor? monitor;
    private Guid? activeSegment;
    private long lastSequence;
    internal Func<string>? SampleForTests { get; init; }
    internal void StopObservation()
    {
        workOperations?.StopObservation();
        monitor?.Dispose();
        activeSegment = null;
    }
    private sealed record ExchangeRequest(Guid Id, Guid Segment, long Sequence, string Action, string? Question = null,
        string? Answer = null, bool? Assisted = null, bool Ai = false, bool Switched = false, bool Gap = false,
        int Pastes = 0, int Characters = 0, int Copies = 0, int? Navigate = null);

    // This exchange has no replayable operation receipt containing a live prompt.
    private async Task<object> Exchange(ExchangeRequest r, CancellationToken ct)
    {
        await exchangeLock.WaitAsync(ct);
        try
        {
            var s = Session(r.Id);
            if (r.Segment == Guid.Empty || s.CompletedAt != null || s.Verification is not { Locked: false } v ||
                s.Work?.Rules.Rules.Settings.Verification is not { } policy || s.ReviewRunId is not { } review)
                throw new AgentException("verification_required");
            var batch = s.Questions.Where(q => q.Feedback.Length == 0).ToArray();
            var observations = v.Observations.ToArray();
            var questions = s.Questions.ToArray();
            if (r.Action == "start")
            {
                if (monitor?.Alive == true || r.Sequence != 0 || r.Segment == v.Segment) throw new AgentException("operation_in_progress");
                await Reviews.RequireReady(review, ct);
                if (v.Round == 1 && v.Segment == null) await quizzes.WorkAdapter.RequirePolicy(s.Work, ct);
                if (v.Active is { } lost)
                {
                    var i = Array.FindIndex(observations, x => x.QuestionId == lost);
                    observations[i] = observations[i] with { Interrupted = true };
                }
                var first = batch.FirstOrDefault(q => string.IsNullOrWhiteSpace(q.Answer) || q.AssistanceUsed == null) ?? batch[0];
                v = v with { Active = first.Id, Segment = r.Segment, Sequence = 0, Observations = observations };
                monitor?.Dispose();
                var lease = store.VerificationLock(review);
                try
                {
                    ct.ThrowIfCancellationRequested();
                    s = quizzes.SaveVerification(s, v, questions);
                    activeSegment = r.Segment;
                    lastSequence = 0;
                    monitor = new ForegroundMonitor(policy.Exceptions, lease, SampleForTests);
                }
                catch { lease.Dispose(); throw; }
            }
            else
            {
                if (r.Action is not ("pulse" or "stop" or "lock" or "navigate") || r.Segment != activeSegment ||
                    v.Segment != r.Segment || monitor is null || v.Active != r.Question || r.Question is null ||
                    r.Sequence <= Math.Max(v.Sequence, lastSequence) || r.Answer is null || r.Answer.Length > 6000 ||
                    r.Pastes is < 0 or > 100000 || r.Characters < 0 || r.Copies is < 0 or > 100000)
                    throw new AgentException("code_check_revision_changed");
                var i = Array.FindIndex(questions, q => q.Id == r.Question && q.Feedback.Length == 0);
                if (i < 0) throw new AgentException("invalid_request");
                lastSequence = r.Sequence;
                var old = observations[i];
                if (!monitor.Alive)
                {
                    // A delayed tab can outlive the lease. Recheck the persisted revision
                    // before restoring capture and retain the gap on the visible question.
                    monitor.Dispose();
                    monitor = new ForegroundMonitor(policy.Exceptions, store.VerificationLock(review), SampleForTests);
                    r = r with { Gap = true };
                }
                var signal = monitor.Drain(old);
                observations[i] = signal with { Ai = signal.Ai || r.Ai, Switch = signal.Switch || r.Switched,
                    Interrupted = signal.Interrupted || r.Gap || r.Action == "stop" || !monitor.Alive, Pastes = Math.Max(old.Pastes, r.Pastes),
                    Characters = Math.Max(old.Characters, r.Characters), Copies = Math.Max(old.Copies, r.Copies) };
                questions[i] = questions[i] with { Answer = r.Answer, AssistanceUsed = r.Assisted, AnswerAware = false };
                var end = r.Action is "stop" or "lock";
                if (r.Action == "lock" && questions.Any(q => string.IsNullOrWhiteSpace(q.Answer) || q.AssistanceUsed is null))
                    throw new AgentException("answer_every_question_first");
                var target = r.Action == "navigate" ? batch.ElementAtOrDefault(r.Navigate ?? -1)?.Id
                    ?? throw new AgentException("invalid_request") : r.Question;
                if (end || target != r.Question || old != observations[i] || questions[i] != s.Questions[i])
                {
                    v = v with { Active = end ? null : target, Sequence = r.Sequence, Locked = r.Action == "lock", Observations = observations };
                    s = quizzes.SaveVerification(s, v, questions);
                }
                if (end)
                {
                    monitor.Dispose(); monitor = null; activeSegment = null;
                    return CodeQuizService.View(s);
                }
            }
            var current = s.Questions.Single(x => x.Id == v.Active);
            return new { current.Id, current.Prompt, current.Answer, current.AssistanceUsed, current.CodeReference,
                observation = v.For(current), index = Array.FindIndex(batch, x => x.Id == current.Id),
                answered = s.Questions.Where(q => q.Feedback.Length == 0).Select(q => !string.IsNullOrWhiteSpace(q.Answer) && q.AssistanceUsed.HasValue).ToArray() };
        }
        finally { exchangeLock.Release(); }
    }
}
