using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Cli;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed class LocalAgentWebHostTests
{
    [Fact]
    public void Quiz_generation_repairs_only_structural_fields()
    {
        var conceptId = Guid.NewGuid();
        var quiz = JsonSerializer.SerializeToElement(new { title = "Sample", questions = new object[] {
            new { id = 1, conceptId, codeLine = "1", prompt = "Why?", rubric = "Answer" },
            new { conceptId, codeLine = 1, prompt = "How?", rubric = "Answer" }
        } });
        var parsed = CodeQuizService.ParseQuiz(quiz, ["+line"], [conceptId]);
        Assert.Equal(new[] { "1", "q2" }, parsed.Questions.Select(q => q.Id));
        Assert.Equal("quiz_not_grounded_in_stage", Assert.Throws<AgentException>(() => CodeQuizService.ParseQuiz(quiz, ["+line"], [])).Code);
        var broken = JsonSerializer.SerializeToElement(new { title = "Sample", questions = new[] { new { conceptId, codeLine = "1" } } });
        Assert.Equal("openrouter_invalid_quiz", Assert.Throws<AgentException>(() => CodeQuizService.ParseQuiz(broken, ["+line"], [conceptId])).Code);
    }

    [Fact]
    public async Task Quiz_retake_preserves_history_and_partial_drafts_through_busy_lock()
    {
        using var f = new AgentFixture();
        var owner = Guid.NewGuid();
        var sync = new SyncStore(f.Store, f.StateRoot);
        sync.Connection(new("https://sensei.invalid/", owner, "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var source = Session(f.RepositoryRoot, owner);
        var old = source with { CompletedAt = DateTimeOffset.UtcNow, Assisted = true, Questions = source.Questions
            .Select(q => q with { Score = .5, Answer = "old", Feedback = "graded", AssistanceUsed = true }).ToArray() };
        var passed = old with { Id = Guid.NewGuid(), Questions = old.Questions.Select(q => q with { Score = .75 }).ToArray() };
        f.Store.WriteDocument("code-quiz-sessions.protected", new[] { old, passed });
        var assets = Path.Combine(f.DirectoryRoot, "assets"); Directory.CreateDirectory(assets); File.WriteAllText(Path.Combine(assets, "index.html"), "fixture");
        var submissions = new SubmissionService(sync, new Transport());
        await using var host = await LocalAgentWebHost.Start(f.Store, submissions, f.RepositoryRoot, assets);
        using var client = new HttpClient { BaseAddress = new Uri(host.Address) };
        client.DefaultRequestHeaders.Add("Origin", host.Address);
        var auth = await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode });
        client.DefaultRequestHeaders.Add("X-Sensei-Session", (await auth.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        async Task<JsonElement> Run(string method, object input)
        {
            var id = Guid.NewGuid();
            (await client.PostAsJsonAsync("/api/v1/operations", new { id, method, @params = input })).EnsureSuccessStatusCode();
            return await Wait(client, id);
        }
        Assert.Equal("retake_not_available", (await Run("quiz.retake", new { passed.Id })).GetProperty("error").GetString());
        var id = (await Run("quiz.retake", new { old.Id })).GetProperty("result").GetProperty("id").GetGuid();
        Assert.NotEqual(old.Id, id);
        Assert.Equal(id, (await Run("quiz.retake", new { old.Id })).GetProperty("result").GetProperty("id").GetGuid());
        var service = new CodeQuizService(f.Store, submissions);
        Assert.All(service.Get(id, [f.RepositoryRoot]).Questions, q =>
        {
            Assert.True(q.AnswerAware); Assert.True(q.AssistanceUsed); Assert.Empty(q.Answer); Assert.Empty(q.Feedback); Assert.Null(q.Score);
        });
        var held = new FileStream(Path.Combine(f.StateRoot, "state.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var release = Task.Run(async () => { await Task.Delay(200); held.Dispose(); });
        var first = await Run("quiz.answers", new { id, revision = 1, answers = new Dictionary<string,string> { ["1"] = "first" } });
        await release;
        Assert.Equal(2, first.GetProperty("result").GetProperty("revision").GetInt32());
        Assert.Equal("answer_every_question_first", (await Run("quiz.grade", new { id })).GetProperty("error").GetString());
        var second = new { id, revision = 2, answers = new Dictionary<string,string> { ["2"] = "second" } };
        Assert.Equal(3, (await Run("quiz.answers", second)).GetProperty("result").GetProperty("revision").GetInt32());
        Assert.Equal(3, (await Run("quiz.answers", second with { revision = 3 })).GetProperty("result").GetProperty("revision").GetInt32());
        Assert.Equal("code_check_revision_changed", (await Run("quiz.answers", second)).GetProperty("error").GetString());
        var saved = service.Get(id, [f.RepositoryRoot]);
        Assert.Equal(new[] { "first", "second", "", "" }, saved.Questions.Select(q => q.Answer));
        Assert.All(saved.Questions, q => Assert.True(q.AssistanceUsed));
        Assert.All(service.Get(old.Id, [f.RepositoryRoot]).Questions, q => Assert.Equal("old", q.Answer));
    }

    [Fact]
    public async Task Browser_launch_is_single_use_origin_checked_and_scoped_to_repository_and_owner()
    {
        using var f = new AgentFixture();
        var sync = new SyncStore(f.Store, f.StateRoot);
        var owner = Guid.NewGuid();
        sync.Connection(new("https://sensei.invalid/", owner, "Fixture", "private-access", "private-refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var session = Session(f.RepositoryRoot, owner);
        f.Store.WriteDocument("code-quiz-sessions.protected", new[] { session });
        var assets = Path.Combine(f.DirectoryRoot, "assets"); Directory.CreateDirectory(assets); File.WriteAllText(Path.Combine(assets, "index.html"), "fixture");
        var workStore = new SyncStore(f.Store, f.StateRoot, true);
        workStore.Connection(sync.ReadConnection()! with { Work = true, OrganizationId = Guid.NewGuid(), AccessToken = "private-work-access" });
        var workSession = new SubmissionService(workStore, new Transport());
        await using var host = await LocalAgentWebHost.Start(f.Store, new SubmissionService(sync, new Transport()), f.RepositoryRoot, assets, workSubmissions: workSession);
        using var client = new HttpClient { BaseAddress = new Uri(host.Address) };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/session")).StatusCode);
        client.DefaultRequestHeaders.Add("Origin", "https://foreign.invalid");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode })).StatusCode);
        client.DefaultRequestHeaders.Remove("Origin"); client.DefaultRequestHeaders.Add("Origin", host.Address);
        var bootstrap = await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode });
        bootstrap.EnsureSuccessStatusCode();
        var token = (await bootstrap.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode })).StatusCode);
        client.DefaultRequestHeaders.Add("X-Sensei-Session", token);
        var state = await client.GetStringAsync("/api/v1/session");
        Assert.DoesNotContain("private-access", state); Assert.DoesNotContain("private-refresh", state);
        Assert.DoesNotContain("private-work-access", state); Assert.Contains("workSupported", state);
        var workList = await client.PostAsJsonAsync("/api/v1/query", new { method = "work.quiz.list", @params = new { root = f.RepositoryRoot } });
        workList.EnsureSuccessStatusCode(); Assert.Equal("[]", await workList.Content.ReadAsStringAsync());
        var logout = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/v1/operations", new { id = logout, method = "work.auth.logout", @params = new { } })).EnsureSuccessStatusCode();
        Assert.Equal("completed", (await Wait(client, logout)).GetProperty("state").GetString());
        Assert.Null(workSession.Profile()); Assert.NotNull(sync.ReadConnection());

        client.DefaultRequestHeaders.Host = "foreign.invalid";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/session")).StatusCode);
        client.DefaultRequestHeaders.Host = null;
        var outside = await client.PostAsJsonAsync("/api/v1/query", new { method = "quiz.preview", @params = new { root = f.DirectoryRoot } });
        Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
        var read = await client.PostAsJsonAsync("/api/v1/query", new { method = "quiz.get", @params = new { id = session.Id } });
        read.EnsureSuccessStatusCode();
        Assert.Contains("original source", await read.Content.ReadAsStringAsync());
        var readId = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/v1/operations", new { id = readId, method = "quiz.get", @params = new { id = session.Id } })).EnsureSuccessStatusCode();
        Assert.Equal("completed", (await Wait(client, readId)).GetProperty("state").GetString());
        sync.Connection(sync.ReadConnection()! with { OwnerId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/operations/" + readId)).StatusCode);
        var other = await client.PostAsJsonAsync("/api/v1/query", new { method = "quiz.get", @params = new { id = session.Id } });
        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
        Assert.Contains("code_check_account_mismatch", await other.Content.ReadAsStringAsync());
        var list = await client.PostAsJsonAsync("/api/v1/query", new { method = "quiz.list", @params = new { root = f.RepositoryRoot } });
        Assert.Equal("[]", await list.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Answer_commands_are_idempotent_conflicts_preserve_saved_data_and_preview_is_not_in_import()
    {
        using var f = new AgentFixture(); var sync = new SyncStore(f.Store, f.StateRoot); var owner = Guid.NewGuid();
        sync.Connection(new("https://sensei.invalid/", owner, "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var session = Session(f.RepositoryRoot, owner); f.Store.WriteDocument("code-quiz-sessions.protected", new[] { session });
        var assets = Path.Combine(f.DirectoryRoot, "assets"); Directory.CreateDirectory(assets); File.WriteAllText(Path.Combine(assets, "index.html"), "fixture");
        var submissions = new SubmissionService(sync, new Transport());
        await using var host = await LocalAgentWebHost.Start(f.Store, submissions, f.RepositoryRoot, assets);
        using var client = new HttpClient { BaseAddress = new Uri(host.Address) };
        client.DefaultRequestHeaders.Add("Origin", host.Address);
        var auth = await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode });
        client.DefaultRequestHeaders.Add("X-Sensei-Session", (await auth.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        var id = Guid.NewGuid();
        var command = new { id, method = "quiz.answers", @params = new { id = session.Id, revision = 1, answers = session.Questions.ToDictionary(q => q.Id, _ => "My draft"), assisted = false } };
        (await client.PostAsJsonAsync("/api/v1/operations", command)).EnsureSuccessStatusCode();
        var result = await Wait(client, id); Assert.Equal("completed", result.GetProperty("state").GetString());
        (await client.PostAsJsonAsync("/api/v1/operations", command)).EnsureSuccessStatusCode();
        var service = new CodeQuizService(f.Store, submissions);
        Assert.Equal(2, service.Get(session.Id, [f.RepositoryRoot]).Revision);
        var mismatched = await client.PostAsJsonAsync("/api/v1/operations", new { id, method = "quiz.grade", @params = new { id = session.Id } });
        Assert.Equal(HttpStatusCode.Conflict, mismatched.StatusCode);
        var stale = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/v1/operations", command with { id = stale })).EnsureSuccessStatusCode();
        Assert.Equal("code_check_revision_changed", (await Wait(client, stale)).GetProperty("error").GetString());
        var saved = service.Get(session.Id, [f.RepositoryRoot]);
        Assert.All(saved.Questions, q => Assert.Equal("My draft", q.Answer));
        Assert.Equal("original source", saved.SourcePreview!.SourceText);
        Assert.DoesNotContain("original source", Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(f.StateRoot, "code-quiz-sessions.protected"))));
        var payload = new CodeQuizImport(saved.Id, 1, saved.Fingerprint, saved.Title, saved.Model, saved.Questions, false, false, DateTimeOffset.UtcNow);
        Assert.DoesNotContain("original source", JsonSerializer.Serialize(payload));
        // Old records are still readable without synthesizing source from the current working tree.
        var legacy = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(new[] { saved }, AgentJson.Options))!;
        legacy[0]!.AsObject().Remove("sourcePreview");
        f.Store.WriteDocument("code-quiz-sessions.protected", legacy);
        Assert.Null(service.Get(saved.Id, [f.RepositoryRoot]).SourcePreview);
    }

    [Fact]
    public async Task Autosaves_keep_recent_results_and_never_replay_retired_ids_even_at_capacity()
    {
        using var f = new AgentFixture();
        var sync = new SyncStore(f.Store, f.StateRoot);
        var owner = Guid.NewGuid();
        sync.Connection(new("https://sensei.invalid/", owner, "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var session = Session(f.RepositoryRoot, owner);
        f.Store.WriteDocument("code-quiz-sessions.protected", new[] { session });
        var assets = Path.Combine(f.DirectoryRoot, "assets");
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, "index.html"), "fixture");
        var submissions = new SubmissionService(sync, new Transport());
        await using var host = await LocalAgentWebHost.Start(f.Store, submissions, f.RepositoryRoot, assets, operationLimit: 600);
        using var client = new HttpClient { BaseAddress = new Uri(host.Address) };
        client.DefaultRequestHeaders.Add("Origin", host.Address);
        var auth = await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode });
        client.DefaultRequestHeaders.Add("X-Sensei-Session", (await auth.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());

        var ids = Enumerable.Range(1, 601).Select(_ => Guid.NewGuid()).ToArray();
        Task<HttpResponseMessage> Save(int revision, string? text = null) => client.PostAsJsonAsync("/api/v1/operations", new
        {
            id = ids[revision - 1], method = "quiz.answers",
            @params = new { id = session.Id, revision, answers = session.Questions.ToDictionary(q => q.Id, _ => text ?? $"Draft {revision}"), assisted = false }
        });
        for (var revision = 1; revision <= 600; revision++)
        {
            using var response = await Save(revision);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            var view = await Wait(client, ids[revision - 1]);
            Assert.Equal("completed", view.GetProperty("state").GetString());
            Assert.Equal(revision + 1, view.GetProperty("result").GetProperty("revision").GetInt32());
        }
        var full = await Save(601);
        Assert.Equal(HttpStatusCode.TooManyRequests, full.StatusCode);
        Assert.Contains("operation_history_full", await full.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/operations/" + ids[600])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Save(600)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Save(600, "changed")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/operations/" + ids[584])).StatusCode);
        foreach (var revision in new[] { 1, 584 })
        {
            var url = "/api/v1/operations/" + ids[revision - 1];
            Assert.Equal(HttpStatusCode.Gone, (await client.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Gone, (await Save(revision)).StatusCode);
            Assert.Equal(HttpStatusCode.Gone, (await client.PostAsJsonAsync(url + "/cancel", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await Save(revision, "changed")).StatusCode);
        }
        var saved = new CodeQuizService(f.Store, submissions).Get(session.Id, [f.RepositoryRoot]);
        Assert.Equal(601, saved.Revision);
        Assert.All(saved.Questions, q => Assert.Equal("Draft 600", q.Answer));
        sync.Connection(sync.ReadConnection()! with { OwnerId = Guid.NewGuid() });
        foreach (var revision in new[] { 1, 600 })
        {
            var url = "/api/v1/operations/" + ids[revision - 1];
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Save(revision)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(url + "/cancel", new { })).StatusCode);
        }
        client.DefaultRequestHeaders.Remove("X-Sensei-Session");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Save(1)).StatusCode);
    }

    [Fact]
    public async Task Browser_cancellation_stops_the_model_operation_without_changing_saved_answers()
    {
        using var f = new AgentFixture(); var sync = new SyncStore(f.Store, f.StateRoot); var owner = Guid.NewGuid();
        sync.Connection(new("https://sensei.invalid/", owner, "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var session = Session(f.RepositoryRoot, owner); f.Store.WriteDocument("code-quiz-sessions.protected", new[] { session });
        var submissions = new SubmissionService(sync, new Transport());
        using var model = new WaitingModel(); var quizzes = new CodeQuizService(f.Store, submissions, model); quizzes.Configure("fixture/model:free", "fixture-secret");
        var assets = Path.Combine(f.DirectoryRoot, "assets"); Directory.CreateDirectory(assets); File.WriteAllText(Path.Combine(assets, "index.html"), "fixture");
        await using var host = await LocalAgentWebHost.Start(f.Store, submissions, f.RepositoryRoot, assets, quizService: quizzes);
        using var client = new HttpClient { BaseAddress = new Uri(host.Address) }; client.DefaultRequestHeaders.Add("Origin", host.Address);
        var auth = await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode });
        client.DefaultRequestHeaders.Add("X-Sensei-Session", (await auth.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        var id = Guid.NewGuid();
        (await client.PostAsJsonAsync("/api/v1/operations", new { id, method = "quiz.test", @params = new { } })).EnsureSuccessStatusCode();
        await model.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        // Retiring newer results must never evict an older in-flight operation.
        for (var i = 0; i < 20; i++)
        {
            var read = Guid.NewGuid();
            (await client.PostAsJsonAsync("/api/v1/operations", new { id = read, method = "quiz.get", @params = new { id = session.Id } })).EnsureSuccessStatusCode();
            Assert.Equal("completed", (await Wait(client, read)).GetProperty("state").GetString());
        }
        var duplicate = await client.PostAsJsonAsync("/api/v1/operations", new { id, method = "quiz.test", @params = new { } });
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Equal("running", (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("state").GetString());
        (await client.PostAsJsonAsync("/api/v1/operations/" + id + "/cancel", new { })).EnsureSuccessStatusCode();
        Assert.Equal("cancelled", (await Wait(client, id)).GetProperty("state").GetString());
        Assert.Equal(1, quizzes.Get(session.Id, [f.RepositoryRoot]).Revision);
    }

    [Fact]
    public async Task Host_preview_and_local_inspection_preserve_scoped_masking_and_reject_stale_consent()
    {
        using var f = new AgentFixture(); var sync = new SyncStore(f.Store, f.StateRoot);
        const string secret = "ghp_abcdefghijklmnopqrstuvwx";
        f.Write("src/a.txt", $"token={secret}\ntoken={secret}\n"); f.Bytes("asset.png", [0, 1, 2]); f.Run("add", ".");
        var assets = Path.Combine(f.DirectoryRoot, "assets"); Directory.CreateDirectory(assets); File.WriteAllText(Path.Combine(assets, "index.html"), "fixture");
        await using var host = await LocalAgentWebHost.Start(f.Store, new SubmissionService(sync, new Transport()), f.RepositoryRoot, assets);
        using var client = new HttpClient { BaseAddress = new Uri(host.Address) }; client.DefaultRequestHeaders.Add("Origin", host.Address);
        var auth = await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode });
        client.DefaultRequestHeaders.Add("X-Sensei-Session", (await auth.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        var response = await client.PostAsJsonAsync("/api/v1/query", new { method = "quiz.preview", @params = new { root = f.RepositoryRoot } });
        response.EnsureSuccessStatusCode(); var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(secret, body);
        var preview = JsonSerializer.Deserialize<StagePreview>(body, AgentJson.Options)!;
        var occurrence = preview.Entries!.Single(x => x.Path == "src/a.txt").Occurrences.First().Id;
        var inspect = await client.PostAsJsonAsync("/api/v1/query", new { method = "quiz.inspect", @params = new { root = f.RepositoryRoot, review = preview.Review, occurrenceId = occurrence } });
        inspect.EnsureSuccessStatusCode();
        var shown = (await inspect.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sourceText").GetString()!;
        Assert.Equal(1, shown.Split(secret).Length - 1); Assert.Contains("***", shown);
        var unchanged = await client.PostAsJsonAsync("/api/v1/query", new { method = "quiz.preview", @params = new { root = f.RepositoryRoot } });
        Assert.DoesNotContain(secret, await unchanged.Content.ReadAsStringAsync());
        f.Write("src/a.txt", "token=ghp_differentabcdefghijklmnop\n"); f.Run("add", ".");
        var stale = await client.PostAsJsonAsync("/api/v1/query", new { method = "quiz.inspect", @params = new { root = f.RepositoryRoot, review = preview.Review, occurrenceId = occurrence } });
        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        Assert.DoesNotContain(secret, await stale.Content.ReadAsStringAsync());
        Assert.Contains("stage_changed_preview_again", await stale.Content.ReadAsStringAsync());
        Assert.False(File.Exists(Path.Combine(f.StateRoot, "code-quiz-sessions.protected")));
    }

    private sealed class WaitingModel : HttpMessageHandler
    {
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        { Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellationToken); throw new InvalidOperationException(); }
    }

    private static async Task<JsonElement> Wait(HttpClient client, Guid id)
    {
        for (var i = 0; i < 100; i++)
        {
            var state = await client.GetFromJsonAsync<JsonElement>("/api/v1/operations/" + id);
            if (state.GetProperty("state").GetString() != "running") return state;
            await Task.Delay(10);
        }
        throw new TimeoutException();
    }
    private static CodeQuizSession Session(string root, Guid owner) => new(Guid.NewGuid(), root, new string('a', 64), "https://sensei.invalid/", owner, "Fixture", "fixture",
        Enumerable.Range(1, 4).Select(i => new CodeQuizQuestion(i.ToString(), Guid.NewGuid(), "Explain this", "+original", "hidden rubric", "", null, "")).ToArray(), false, DateTimeOffset.UtcNow,
        SourcePreview: new(root, new string('a', 64), ["src/a.txt"], "original source"));
    private sealed class Transport : IAgentTransport
    {
        public Task<Connection> Login(string s, bool b, CancellationToken ct) => throw new NotSupportedException();
        public Task<Connection> Refresh(Connection c, CancellationToken ct) => Task.FromResult(c);
        public Task Logout(Connection c, CancellationToken ct) => Task.CompletedTask;
        public Task<AgentConcept[]> Concepts(Connection c, CancellationToken ct) => throw new NotSupportedException();
        public Task<CodeQuizReceipt> ImportCodeQuiz(Connection c, CodeQuizImport p, CancellationToken ct) => throw new NotSupportedException();
    }
}
