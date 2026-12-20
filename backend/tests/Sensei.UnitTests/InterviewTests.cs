using Sensei.Modules.Interviews.Domain;
using Sensei.Modules.Interviews.Application;
using Sensei.Modules.Interviews.Infrastructure;
using System.Buffers.Binary;
using Microsoft.Extensions.Configuration;

namespace Sensei.UnitTests;

public sealed class InterviewTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-28T12:00:00Z");
    private static InterviewSession Session(InterviewMode mode = InterviewMode.Human, string language = "en", string target = "C# .NET")
    { var s = InterviewSession.Create(Guid.NewGuid(), mode, InterviewTarget.Role, target, "junior", language, Now); InterviewCatalog.Populate(s); return s; }
    [Theory]
    [InlineData("en", "C# .NET")]
    [InlineData("ru", "C# .NET")]
    [InlineData("en", "SQL indexes and transactions")]
    [InlineData("ru", "асинхронность")]
    public void Catalog_is_grounded_and_localized(string language, string target)
    {
        var s = Session(language: language, target: target); Assert.InRange(s.Questions.Count, 1, 5);
        Assert.All(s.Questions, q => { Assert.NotEmpty(q.Rubric); Assert.NotEmpty(q.Explanation); });
        if (language == "ru") Assert.Contains(s.Questions, q => q.Prompt.Any(c => c is >= 'А' and <= 'я'));
    }
    [Theory]
    [InlineData(true, InterviewSpeaker.Interviewer)]
    [InlineData(false, InterviewSpeaker.Help)]
    public async Task Pause_is_candidate_support_only_when_requested_by_the_candidate(bool ownerIsInterviewer, InterviewSpeaker expected)
    {
        var s = InterviewSession.Create(Guid.NewGuid(), InterviewMode.Human, InterviewTarget.Role, "C# .NET", "junior", "en", Now, ownerIsInterviewer);
        InterviewCatalog.Populate(s);
        await Service(new Store(s), ownerIsInterviewer).CommandAsync(s.OwnerId, s.Id, s.Version, "pause", new InterviewAction(Guid.NewGuid()), default);
        Assert.Equal(expected, Assert.Single(s.Turns).Speaker);
    }

    [Fact] public void Archived_mode_cannot_be_created() => Assert.Throws<ArgumentException>(() => Session(InterviewMode.Text));
    [Fact] public void Unsupported_stack_is_rejected_before_start() => Assert.Throws<ArgumentException>(() => Session(target: "Rust embedded development"));
    [Theory][InlineData("de")][InlineData("")]
    public void Unsupported_speech_language_is_not_silently_substituted(string language) => Assert.Throws<ArgumentException>(() => Session(language: language));
    [Fact]
    public void Candidate_cannot_get_active_rubrics_ai_guidance_or_private_observations()
    {
        var s = Session(InterviewMode.Human); var q = s.Questions[0];
        s.Feedback.Add(InterviewFeedback.Create(s.Id, q.Id, 1, "private", "evidence", "study", "ask this", "fixture"));
        s.Turns.Add(InterviewTurn.Create(s.Id, q.Id, Guid.NewGuid(), InterviewSpeaker.Observation, "Private interviewer note", Now));
        var candidate = InterviewViews.Map(s); Assert.All(candidate.Questions, q => { Assert.Null(q.Rubric); Assert.Null(q.Explanation); }); Assert.Empty(candidate.Feedback); Assert.Empty(candidate.Turns);
        var guest = InterviewViews.Map(s, true); Assert.NotEmpty(guest.Feedback); Assert.Single(guest.Turns);
        s.Complete(Now); Assert.NotNull(InterviewViews.Map(s).Questions[0].Rubric);
    }
    [Fact]
    public void Pausing_and_stale_versions_protect_session_state()
    {
        var s = Session(); var original = s.Version; s.Pause(); Assert.Throws<InterviewVersionException>(() => s.CheckVersion(original));
        Assert.Throws<InvalidOperationException>(s.RequireActive); s.Resume(); s.RequireActive();
    }
    [Fact]
    public void Invitations_are_one_use_with_independent_joined_session_expiry()
    {
        var s = Session(InterviewMode.Human); var g = InterviewGuestGrant.Create(s.Id, "hash", Now);
        Assert.True(g.CanJoin(Now.AddMinutes(14))); Assert.False(g.CanJoin(Now.AddMinutes(16)));
        g.Join("session", Now.AddMinutes(1)); Assert.False(g.CanJoin(Now.AddMinutes(2))); Assert.True(g.Valid(Now.AddMinutes(90))); Assert.False(g.Valid(Now.AddHours(2)));
        g.Revoke(); Assert.False(g.Valid(Now.AddMinutes(3)));
    }
    [Fact]
    public void Completion_and_cancellation_revoke_guest_access()
    {
        var s = Session(InterviewMode.Human); var g = InterviewGuestGrant.Create(s.Id, "h", Now); g.Join("s", Now); s.Guests.Add(g); s.Complete(Now);
        Assert.False(g.Valid(Now)); Assert.False(s.GuestAccessAllowed);
        var cancelled = Session(InterviewMode.Human); cancelled.Cancel(Now); Assert.False(cancelled.GuestAccessAllowed);
    }
    [Fact] public void Final_review_requires_answers_or_explicit_skips() => Assert.Throws<InvalidOperationException>(() => Session().RequestReview(false));
    [Fact]
    public void Canonical_audio_only_accepts_bounded_mono_pcm()
    {
        var wav = Wav(); LocalInterviewRuntime.ValidateWave(wav);
        wav[22] = 2; Assert.Throws<ArgumentException>(() => LocalInterviewRuntime.ValidateWave(wav));
        Assert.Throws<ArgumentException>(() => LocalInterviewRuntime.ValidateWave(new byte[100]));
        Assert.Throws<ArgumentException>(() => LocalInterviewRuntime.ValidateWave(new byte[600000]));
    }
    [Fact]
    public async Task Commands_replay_without_duplicate_transcript_and_reject_different_content()
    {
        var s = Session(InterviewMode.Human); var store = new Store(s); var service = Service(store); var op = new InterviewAction(Guid.NewGuid(), s.ActiveQuestionId, "My answer"); var old = s.Version;
        await service.CommandAsync(s.OwnerId, s.Id, old, "turn", op, default);
        await service.CommandAsync(s.OwnerId, s.Id, old, "turn", op, default);
        Assert.Single(s.Turns); Assert.Single(s.Receipts);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CommandAsync(s.OwnerId, s.Id, old, "turn", op with { Text = "different" }, default));
    }
    [Fact]
    public async Task Submission_replay_is_idempotent_even_with_old_etag()
    {
        var s = Session(); foreach (var q in s.Questions) q.Draft("Answer."); var service = Service(new Store(s)); var op = new InterviewAction(Guid.NewGuid()); var v = s.Version;
        await service.CommandAsync(s.OwnerId, s.Id, v, "complete", op, default); await service.CommandAsync(s.OwnerId, s.Id, v, "complete", op, default);
        Assert.Equal(InterviewStatus.ReviewPending, s.Status); Assert.Single(s.Receipts);
    }
    [Fact]
    public async Task Delayed_model_output_cannot_overwrite_a_newer_question()
    {
        var s = Session(InterviewMode.Human); s.Questions[0].Draft("An answer"); s.Questions[0].RequestAssessment(); var store = new Store(s);
        var model = new Model(() => s.SetQuestion(s.Questions[1].Id));
        await new InterviewProcessor(store, model, new Events(), new(), new Clock()).ProcessOneAsync(default);
        Assert.Empty(s.Feedback);
    }
    [Fact]
    public async Task Final_review_has_bounded_followups_then_completes()
    {
        var s = Session(); foreach (var q in s.Questions) q.Draft("An answer"); s.RequestReview(true); var store = new Store(s);
        var processor = new InterviewProcessor(store, new Model(), new Events(), new(), new Clock()); await processor.ProcessOneAsync(default);
        Assert.True(s.FollowupRound); Assert.InRange(s.Questions.Count(q => q.ParentId.HasValue), 1, 3);
        foreach (var q in s.Questions) q.Draft("An answer"); s.RequestReview(true); await processor.ProcessOneAsync(default);
        Assert.Equal(InterviewStatus.Completed, s.Status); Assert.Equal(s.Questions.Count, s.Feedback.Count);
    }
    [Fact]
    public async Task Missing_model_is_reported_and_preserves_saved_answers()
    {
        var s = Session(); foreach (var q in s.Questions) q.Draft("An answer"); s.RequestReview(false);
        await new InterviewProcessor(new Store(s), new Model(fail: true), new Events(), new(), new Clock()).ProcessOneAsync(default);
        Assert.Equal(InterviewStatus.ReviewFailed, s.Status); Assert.All(s.Questions, q => Assert.Equal("An answer", q.Answer));
    }
    [Fact]
    public void Runtime_routes_cannot_be_silently_redirected_to_paid_or_public_services()
    {
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Interviews:LanguageModelUrl"] = "https://example.com/" }).Build();
        Assert.Throws<ArgumentException>(() => new LocalInterviewRuntime(configuration));
    }
    [Theory]
    [InlineData(1, 2, "Второй ответ сохраняется точно.")]
    [InlineData(99, null, "")]
    [InlineData(-1, null, "")]
    public void Model_selects_verbatim_evidence_and_cannot_invent_quotes(int index, int? expected, string evidence)
    {
        const string answer = "First answer.\nВторой ответ сохраняется точно.";
        using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { score = 2, summary = "Partial answer", evidenceIndex = index, nextStep = "Study cancellation", followup = "Who cancels it?" }));
        var result = LocalInterviewRuntime.ParseAssessment(json.RootElement, answer, "en", false, "fixture");
        Assert.Equal(expected, result.Score); Assert.Equal(evidence, result.Evidence);
        if (expected is null) Assert.Empty(result.Followup); else Assert.Contains(result.Evidence, answer, StringComparison.Ordinal);
    }
    [Fact]
    public void Excerpt_budget_does_not_silently_drop_the_end_of_a_long_answer()
    {
        var answer = string.Concat(Enumerable.Repeat("A sentence.\n", 80)) + "Important final qualification.";
        var excerpts = LocalInterviewRuntime.AnswerExcerpts(answer);
        Assert.InRange(excerpts.Length, 1, 32); Assert.All(excerpts, e => Assert.Contains(e, answer, StringComparison.Ordinal));
        Assert.Contains(excerpts, e => e.Contains("Important final qualification.", StringComparison.Ordinal));
    }
    private static byte[] Wav()
    {
        var b = new byte[364]; "RIFF"u8.CopyTo(b); "WAVEfmt "u8.CopyTo(b.AsSpan(8)); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), b.Length - 8); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), 16); BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(20), 1); BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(22), 1); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), 16000); BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(34), 16); "data"u8.CopyTo(b.AsSpan(36)); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(40), b.Length - 44); return b;
    }
    private static InterviewService Service(Store store, bool ownerIsInterviewer = false) => new(store, new Clock(), new Events(), new(), new AccountAccess(ownerIsInterviewer));
    private sealed class AccountAccess(bool ownerIsInterviewer) : IInterviewAccountAccess
    {
        public Task<bool> CanConductAsync(Guid owner, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> OwnerIsInterviewerAsync(Guid owner, CancellationToken ct) => Task.FromResult(ownerIsInterviewer);
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Events : IInterviewEvents { public Task ChangedAsync(Guid session, CancellationToken ct) => Task.CompletedTask; }
    private sealed class Model(Action? callback = null, bool fail = false) : IInterviewIntelligence
    {
        public Task<QuestionAssessment> AssessAsync(string language, string level, InterviewQuestion question, CancellationToken ct)
        { callback?.Invoke(); if (fail) throw new InterviewModelUnavailableException(); return Task.FromResult(new QuestionAssessment(1, "Partial", "answer", "Study cancellation", "How would you cancel it?", "fixture")); }
    }
    private sealed class Store(InterviewSession s) : IInterviewStore
    {
        public Task<InterviewSession?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult<InterviewSession?>(id == s.Id ? s : null);
        public Task<IReadOnlyList<InterviewSummary>> ListAsync(Guid owner, CancellationToken ct) => Task.FromResult<IReadOnlyList<InterviewSummary>>([]);
        public Task AddAsync(InterviewSession session, CancellationToken ct) => Task.CompletedTask;
        public Task DeleteAsync(InterviewSession session, CancellationToken ct) => Task.CompletedTask;
        public Task<InterviewSession?> NextWorkAsync(CancellationToken ct) => Task.FromResult<InterviewSession?>(s);
        public Task<bool> IsCurrentAsync(Guid id, int version, CancellationToken ct) => Task.FromResult(s.Id == id && s.Version == version);
        public Task CommitAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
