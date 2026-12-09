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
        public readonly List<string> Bodies = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (Fail) return new(HttpStatusCode.TooManyRequests);
            var body = await request.Content!.ReadAsStringAsync(ct);
            Bodies.Add(body);
            using var doc = JsonDocument.Parse(body);
            var instruction = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            using var data = JsonDocument.Parse(doc.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
            object output = instruction.StartsWith("Update work-experience") ? new { updates = new[] { new WorkConceptUpdate(concept,3,.2, data.RootElement.GetProperty("questions")[0].TryGetProperty("answerAware", out var aware) && aware.ValueKind == JsonValueKind.True ? .2 : .43, data.RootElement.GetProperty("questions")[0].TryGetProperty("answerAware", out var exposed) && exposed.ValueKind == JsonValueKind.True ? "Unassessed" : "Changed", "This project evidence is limited to the supplied answers.","None",false) } } : instruction.StartsWith("Assess")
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

    [Fact]
    public async Task Partial_preview_accounts_for_filtered_paths_and_sends_only_masked_source()
    {
        using var f = new AgentFixture(); var concept = Guid.NewGuid();
        var sync = new SyncStore(f.Store, f.StateRoot);
        sync.Connection(new("https://localhost/", Guid.NewGuid(), "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false));
        var model = new Model(concept);
        var service = new CodeQuizService(f.Store, new SubmissionService(sync, new Transport(concept)), model);
        service.Configure("fixture/model:free", "fixture-key");
        const string secret = "ghp_abcdefghijklmnopqrstuvwx";
        f.Write("src/a.txt", "after\npassword = \"" + secret + "\";\n");
        f.Bytes("asset.png", [1, 0, 2]); f.Write(".env", "token=" + secret);
        f.Write(".gitignore", "ignored.cs\n"); f.Write("ignored.cs", secret);
        f.Run("add", "-f", "."); var index = File.ReadAllBytes(Path.Combine(f.RepositoryRoot, ".git", "index"));
        var preview = await service.Preview(f.RepositoryRoot, default);
        Assert.False(preview.Complete);
        Assert.Contains(preview.Entries!, x => x.Path == ".env" && x.Reason == "credential_path");
        Assert.Contains(preview.Entries!, x => x.Path == "ignored.cs" && x.Reason == "git_ignored");
        Assert.Contains(preview.Entries!, x => x.Path == "asset.png" && x.Reason == "binary");
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(preview)); Assert.Contains("***", preview.SourceText);
        var session = await service.Generate(f.RepositoryRoot, preview.Fingerprint, default, review: preview.Review);
        Assert.DoesNotContain(secret, Assert.Single(model.Bodies));
        Assert.Equal(preview.SourceText, session.SourcePreview!.SourceText);
        Assert.Equal(preview.Fingerprint, session.SourcePreview.Fingerprint);
        Assert.False(service.Get(session.Id, [f.RepositoryRoot]).SourcePreview!.Complete);
        Assert.Equal(index, File.ReadAllBytes(Path.Combine(f.RepositoryRoot, ".git", "index")));
    }

    [Fact]
    public async Task One_occurrence_exception_is_bound_to_the_entire_stage_and_actual_payload()
    {
        using var f = new AgentFixture();
        var service = new CodeQuizService(f.Store, new SubmissionService(new SyncStore(f.Store, f.StateRoot), new Transport(Guid.NewGuid())));
        const string token = "ghp_abcdefghijklmnopqrstuvwx";
        f.Write("src/a.txt", $"after\ntoken={token}\ntoken={token}\n"); f.Run("add", ".");
        var preview = await service.Preview(f.RepositoryRoot, default);
        Assert.Equal(preview.Fingerprint, (await service.Preview(f.RepositoryRoot, default, new(SelectedFiles: ["src/a.txt"]))).Fingerprint);
        var matches = Assert.Single(preview.Entries!).Occurrences; Assert.Equal(2, matches.Length);
        var options = preview.Review! with { ApprovedOccurrences = [matches[0].Id] };
        var allowed = await service.Preview(f.RepositoryRoot, default, options);
        Assert.Single(allowed.Entries!.SelectMany(x => x.Occurrences), x => x.Approved);
        Assert.Equal(1, allowed.SourceText.Split(token).Length - 1);
        Assert.NotEqual(preview.Fingerprint, allowed.Fingerprint); Assert.NotEqual(preview.PayloadDigest, allowed.PayloadDigest);
        Assert.Equal("stage_changed_preview_again", (await Assert.ThrowsAsync<AgentException>(() => service.Generate(f.RepositoryRoot, preview.Fingerprint, default, review: options))).Code);
        f.Write("other.cs", "new staged file"); f.Run("add", ".");
        Assert.Equal("stage_changed_preview_again", (await Assert.ThrowsAsync<AgentException>(() => service.Preview(f.RepositoryRoot, default, options))).Code);
        var fresh = await service.Preview(f.RepositoryRoot, default);
        Assert.DoesNotContain(token, fresh.SourceText);
        Assert.Equal("preview_exception_changed", (await Assert.ThrowsAsync<AgentException>(() => service.Preview(f.RepositoryRoot, default, fresh.Review! with { ApprovedOccurrences = [matches[0].Id] }))).Code);
        f.Write("src/a.txt", "after\ntoken=ghp_changedabcdefghijklmnop\n"); f.Run("add", ".");
        Assert.Equal("stage_changed_preview_again", (await Assert.ThrowsAsync<AgentException>(() => service.Preview(f.RepositoryRoot, default, options))).Code);
    }

    [Fact]
    public async Task Empty_permitted_selection_is_inspectable_and_never_calls_provider()
    {
        using var f = new AgentFixture(); var model = new Model(Guid.NewGuid());
        var service = new CodeQuizService(f.Store, new SubmissionService(new SyncStore(f.Store, f.StateRoot), new Transport(Guid.NewGuid())), model);
        f.Write(".env", "password=abcdefghijklmnop"); f.Run("add", ".env");
        var preview = await service.Preview(f.RepositoryRoot, default);
        Assert.Empty(preview.Files); Assert.Empty(preview.SourceText); Assert.Single(preview.Entries!);
        Assert.Equal("preview_has_no_content", (await Assert.ThrowsAsync<AgentException>(() => service.Generate(f.RepositoryRoot, preview.Fingerprint, default, review: preview.Review))).Code);
        Assert.Equal(0, model.Calls);
        f.Write("src/a.txt", "after\n"); f.Run("add", "."); preview = await service.Preview(f.RepositoryRoot, default);
        var none = await service.Preview(f.RepositoryRoot, default, preview.Review! with { SelectedFiles = [] });
        Assert.Empty(none.Files); Assert.Contains(none.Entries!, x => x.Reason == "not_selected");
    }

    [Fact]
    public async Task File_and_text_limits_can_be_adjusted_without_modifying_index()
    {
        using var f = new AgentFixture();
        var service = new CodeQuizService(f.Store, new SubmissionService(new SyncStore(f.Store, f.StateRoot), new Transport(Guid.NewGuid())));
        for (var i = 0; i < 102; i++) f.Write($"files/{i:D3}.cs", "supported source\n");
        f.Write("large.cs", new string('a', 110000)); f.Bytes("oversized.cs", new byte[GitContext.MaximumTextBytes + 1]);
        f.Run("add", "."); var index = File.ReadAllBytes(Path.Combine(f.RepositoryRoot, ".git", "index"));
        var preview = await service.Preview(f.RepositoryRoot, default);
        Assert.Equal(100, preview.Files.Length); Assert.Contains(preview.Entries!, x => x.Reason == "file_limit_exceeded");
        var adjusted = await service.Preview(f.RepositoryRoot, default, preview.Review! with { SelectedFiles = ["files/101.cs", "large.cs", "oversized.cs"] });
        Assert.Equal(new[] { "files/101.cs" }, adjusted.Files);
        Assert.Contains(adjusted.Entries!, x => x.Path == "large.cs" && x.Reason == "text_limit_exceeded");
        Assert.Contains(adjusted.Entries!, x => x.Path == "oversized.cs" && x.Reason == "oversized");
        Assert.Equal(index, File.ReadAllBytes(Path.Combine(f.RepositoryRoot, ".git", "index")));
    }

    [Fact]
    public async Task Unsupported_encoding_links_submodules_and_conflicts_remain_visible()
    {
        using var f = new AgentFixture();
        var service = new CodeQuizService(f.Store, new SubmissionService(new SyncStore(f.Store, f.StateRoot), new Transport(Guid.NewGuid())));
        f.Write("src/a.txt", "after\n"); f.Bytes("encoding.cs", [255, 254, 253]); f.Run("add", ".");
        var blob = f.Run("rev-parse", ":src/a.txt").Trim(); var commit = f.Run("rev-parse", "HEAD").Trim();
        f.Run("update-index", "--add", "--cacheinfo", $"120000,{blob},link.cs");
        f.Run("update-index", "--add", "--cacheinfo", $"160000,{commit},submodule");
        var preview = await service.Preview(f.RepositoryRoot, default);
        Assert.Contains(preview.Entries!, x => x.Path == "encoding.cs" && x.Reason == "unsupported_encoding");
        Assert.Contains(preview.Entries!, x => x.Path == "link.cs" && x.Reason == "symlink_or_reparse_point");
        Assert.Contains(preview.Entries!, x => x.Path == "submodule" && x.Reason == "submodule");
        Assert.Contains("src/a.txt", preview.Files);
        var before = f.Run("rev-parse", "HEAD:src/a.txt").Trim();
        f.Run("update-index", "--force-remove", "src/a.txt");
        var entries = $"100644 {before} 1\tsrc/a.txt\n100644 {blob} 2\tsrc/a.txt\n100644 {before} 3\tsrc/a.txt\n";
        var result = await new GitProcess().Run(f.RepositoryRoot, ["update-index", "--index-info"], default, Encoding.UTF8.GetBytes(entries));
        Assert.Equal(0, result.ExitCode);
        preview = await service.Preview(f.RepositoryRoot, default);
        Assert.Contains(preview.Entries!, x => x.Path == "src/a.txt" && x.Reason == "unmerged");
        Assert.Empty(preview.SourceText);
    }

    [Theory]
    [InlineData("password = \"sample-password-123\";")]
    [InlineData("{\"apiKey\":\"sample-password-123\"}")]
    [InlineData("github_pat_abcdefghijklmnopqrstuvwxyz")]
    [InlineData("-----BEGIN PRIVATE KEY-----\nabcde\n-----END PRIVATE KEY-----")]
    public void Masking_retains_structure_and_does_not_expose_detected_values(string text)
    {
        var result = SecretGuard.Mask(text, "revision", "file.cs", []);
        Assert.Single(result.Occurrences); Assert.Contains("***", result.Text); Assert.DoesNotContain("sample-password-123", result.Text);
        Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz", result.Text); Assert.DoesNotContain("abcde", result.Text);
    }
}
