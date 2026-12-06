using System.Net;
using System.Text;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;
namespace Sensei.LocalAgent.Tests;

public sealed class CodeQuizTests
{
    [Fact]
    public void Retirement_removes_only_matching_issuer_content_and_preserves_protected_settings()
    {
        using var f = new AgentFixture();
        var retired = Guid.NewGuid(); var current = Guid.NewGuid();
        CodeQuizSession Session(string issuer, Guid concept) => new(Guid.NewGuid(), f.RepositoryRoot, new string('a',64), issuer, Guid.NewGuid(), "Fixture", "fixture",
            Enumerable.Range(1,3).Select(i => new CodeQuizQuestion(i.ToString(), concept, "Fixture prompt", "Fixture reference", "Fixture rubric", "Fixture answer", .5, "Fixture feedback")).ToArray(), false, DateTimeOffset.UtcNow);
        var remove = Session("https://localhost/", retired);
        var keep = Session("https://localhost/", current);
        var otherServer = Session("https://other.invalid/", retired);
        f.Store.WriteDocument("code-quiz-sessions.protected", new[] { remove, keep, otherServer });
        f.Store.WriteDocument("code-quiz-settings.protected", new CodeQuizSettings("fixture", "test-only"));
        var settings = File.ReadAllBytes(Path.Combine(f.StateRoot, "code-quiz-settings.protected"));
        var submissions = new SubmissionService(new SyncStore(f.Store, f.StateRoot), new Transport(current));
        var service = new CodeQuizService(f.Store, submissions);
        Assert.Equal(1, service.RetireConcepts([retired], "https://localhost"));
        Assert.Equal(new[] { keep.Id, otherServer.Id }.Order(), service.Sessions(f.RepositoryRoot).Select(x => x.Id).Order());
        Assert.Equal(settings, File.ReadAllBytes(Path.Combine(f.StateRoot, "code-quiz-settings.protected")));
        Assert.Equal(0, service.RetireConcepts([retired], "https://localhost/"));
    }
    private sealed class Transport(Guid concept) : IAgentTransport
    {
        public int Posts;
        public Task<ExperienceBaseline> ExperienceBaseline(Connection c,CancellationToken ct)=>Task.FromResult(new ExperienceBaseline(Guid.Parse("9de15bb3-7ff4-4bec-b201-b8c07d6f9ca3"),[new(concept,.2,3)]));
        public Task<Connection> Login(string s, bool b, CancellationToken ct) => throw new NotSupportedException();
        public Task<Connection> Refresh(Connection c, CancellationToken ct) => Task.FromResult(c);
        public Task Logout(Connection c, CancellationToken ct) => Task.CompletedTask;
        public Task<AgentConcept[]> Concepts(Connection c, CancellationToken ct) => Task.FromResult(new[] { new AgentConcept(concept, "Reasoning") });
        public Task<CodeQuizReceipt> ImportCodeQuiz(Connection c, CodeQuizImport p, CancellationToken ct)
        { Posts++; return Task.FromResult(new CodeQuizReceipt(p.Id, CodeQuizContract.Digest(p), "/learn/code-checks")); }
    }
    private sealed class Model(Guid concept) : HttpMessageHandler
    {
        public bool Fail;
        public bool Fenced;
        public string QuoteMode = "exact";
        public double AssessmentScore = .5;
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (Fail) return new(HttpStatusCode.TooManyRequests);
            var body = await request.Content!.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var instruction = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            using var data = JsonDocument.Parse(doc.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
            object output = instruction.StartsWith("Update work-experience") ? new { updates = new[] { new WorkConceptUpdate(concept,3,.2,.43,"Changed","This project evidence supports the new value.","None",false) } } : instruction.StartsWith("Assess")
                ? new { results = Enumerable.Range(1, 4).Select(i => {
                    var result = new Dictionary<string, object?> { ["id"] = i.ToString(), ["score"] = AssessmentScore, ["feedback"] = "Partly correct; review the invariant." };
                    if (QuoteMode != "missing") result["answerQuote"] = QuoteMode switch { "paraphrased" => "Someone else's answer", "empty" => "", "nonString" => 42, _ => "My explanation" };
                    return result;
                }) }
                : new { title = "Staged reasoning", questions = Enumerable.Range(1, 4).Select(i => new { id = i.ToString(), conceptId = concept, prompt = "Explain the new invariant", codeLine = data.RootElement.GetProperty("stagedLines").EnumerateArray().Single(l => l.GetProperty("text").GetString() == "+after").GetProperty("id").GetInt32(), rubric = "It preserves the invariant." }) };
            var json = JsonSerializer.Serialize(output);
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { model = "fixture/model:free", choices = new[] { new { message = new { content = Fenced ? "```json\n" + json + "\n```" : json } } } }), Encoding.UTF8, "application/json") };
        }
    }
    [Fact]
    public async Task Actual_stage_is_grounded_answers_survive_failure_and_restart_and_sync_is_account_bound()
    {
        using var f = new AgentFixture(); var concept = Guid.NewGuid(); var owner = Guid.NewGuid();
        var syncStore = new SyncStore(f.Store, f.StateRoot);
        syncStore.Connection(new("https://localhost/", owner, "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var transport = new Transport(concept); var submissions = new SubmissionService( syncStore, transport); var model = new Model(concept);
        var service = new CodeQuizService(f.Store, submissions, model);
        Assert.Throws<AgentException>(() => service.Configure("paid/model", "fixture-secret"));
        service.Configure("fixture/model:free", "fixture-secret");
        f.Write("src/a.txt", "after\n"); f.Run("add", "src/a.txt");
        var preview = await service.Preview(f.RepositoryRoot, default);
        var session = await service.Generate(f.RepositoryRoot, preview.Fingerprint, default);
        Assert.Equal(4, session.Questions.Length);
        Assert.Equal(preview.SourceText, session.SourcePreview!.SourceText);
        Assert.Equal(preview.Fingerprint, session.SourcePreview.Fingerprint);
        Assert.DoesNotContain("It preserves", JsonSerializer.Serialize(CodeQuizService.View(session)));
        var same = await service.Generate(f.RepositoryRoot, preview.Fingerprint, default); Assert.Equal(session.Id, same.Id); Assert.Equal(1, model.Calls);
        session = service.Answers(session, session.Revision, session.Questions.ToDictionary(x => x.Id, _ => "My explanation"), false);
        model.Fail = true;
        Assert.Equal("openrouter_rate_limited_retry_later", (await Assert.ThrowsAsync<AgentException>(() => service.Grade(session, default))).Code);
        var restarted = new CodeQuizService(f.Store, submissions, model);
        session = restarted.Get(session.Id, [f.RepositoryRoot]); Assert.All(session.Questions, x => Assert.Equal("My explanation", x.Answer)); Assert.Null(session.CompletedAt);
        model.Fail = false; model.Fenced = true; session = await restarted.Grade(session, default); Assert.NotNull(session.CompletedAt);
        Assert.Equal(.43,Assert.Single(session.ExperienceUpdates!).NewValue);
        Assert.Throws<AgentException>(() => restarted.Answers(session, session.Revision, session.Questions.ToDictionary(x => x.Id, _ => "changed"), false));
        syncStore.Connection(syncStore.ReadConnection()! with { OwnerId = Guid.NewGuid() });
        await Assert.ThrowsAsync<AgentException>(() => restarted.Sync(session, default)); Assert.Equal(0, transport.Posts);
        syncStore.Connection(syncStore.ReadConnection()! with { OwnerId = owner });
        session = await restarted.Sync(session, default); await restarted.Sync(session, default); Assert.Equal(1, transport.Posts);
        model.Fail = true;
        await Assert.ThrowsAsync<AgentException>(() => restarted.Reassess(session, default));
        Assert.Single(restarted.Sessions(f.RepositoryRoot));
        model.Fail = false;
        var reassessed = await restarted.Reassess(session, default);
        Assert.NotEqual(session.Id, reassessed.Id); Assert.Equal(session.Id, reassessed.ReplacesId);
        Assert.All(reassessed.Questions, x => Assert.Equal("My explanation", x.Answer));
        Assert.Equal(2, restarted.Sessions(f.RepositoryRoot).Length);
        var raw = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(f.StateRoot, "code-quiz-settings.protected"))); Assert.DoesNotContain("fixture-secret", raw);
        f.Write("src/a.txt", "different\n"); f.Run("add", "src/a.txt");
        Assert.Equal("stage_changed_preview_again", (await Assert.ThrowsAsync<AgentException>(() => restarted.Generate(f.RepositoryRoot, preview.Fingerprint, default))).Code);
        Assert.Equal(preview.SourceText, restarted.Get(session.Id, [f.RepositoryRoot]).SourcePreview!.SourceText);
    }

    [Theory]
    [InlineData("exact")]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("paraphrased")]
    [InlineData("nonString")]
    public async Task Optional_citations_do_not_discard_valid_assessments_or_attribute_unverified_words(string quoteMode)
    {
        using var f = new AgentFixture(); var concept = Guid.NewGuid(); var owner = Guid.NewGuid();
        var syncStore = new SyncStore(f.Store, f.StateRoot);
        syncStore.Connection(new("https://localhost/", owner, "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var service = new CodeQuizService(f.Store, new SubmissionService( syncStore, new Transport(concept)), new Model(concept) { QuoteMode = quoteMode });
        service.Configure("fixture/model:free", "fixture-secret");
        f.Write("src/a.txt", "after\n"); f.Run("add", "src/a.txt");
        var preview = await service.Preview(f.RepositoryRoot, default);
        var session = await service.Generate(f.RepositoryRoot, preview.Fingerprint, default);
        session = service.Answers(session, session.Revision, session.Questions.ToDictionary(x => x.Id, _ => "My explanation"), false);
        session = await service.Grade(session, default);
        Assert.NotNull(session.CompletedAt);
        Assert.All(session.Questions, q => {
            Assert.Equal(.5, q.Score); Assert.Contains("Partly correct", q.Feedback);
            Assert.DoesNotContain("Someone else's answer", q.Feedback);
            Assert.Equal(quoteMode == "exact", q.Feedback.StartsWith("«My explanation»"));
        });
    }

    [Fact]
    public async Task Relaxed_citations_do_not_accept_out_of_range_scores()
    {
        using var f = new AgentFixture(); var concept = Guid.NewGuid(); var owner = Guid.NewGuid();
        var syncStore = new SyncStore(f.Store, f.StateRoot);
        syncStore.Connection(new("https://localhost/", owner, "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var service = new CodeQuizService(f.Store, new SubmissionService( syncStore, new Transport(concept)), new Model(concept) { QuoteMode = "missing", AssessmentScore = 10 });
        service.Configure("fixture/model:free", "fixture-secret");
        var session = new CodeQuizSession(Guid.NewGuid(), f.RepositoryRoot, new string('a', 64), "https://localhost/", owner,
            "Fixture", "fixture/model:free", Enumerable.Range(1, 4).Select(i => new CodeQuizQuestion(i.ToString(), concept, "Why?", "+code", "Invariant", "My explanation", null, "")).ToArray(), false, DateTimeOffset.UtcNow);
        Assert.Equal("openrouter_invalid_assessment", (await Assert.ThrowsAsync<AgentException>(() => service.Grade(session, default))).Code);
        Assert.Empty(service.Sessions(f.RepositoryRoot));
    }
}
