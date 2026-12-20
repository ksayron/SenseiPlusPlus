using System.Text.Json;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;
using Sensei.LocalAgent.Cli;

namespace Sensei.LocalAgent.Tests;

public sealed partial class WorkQuizTests
{
    private sealed class FakeCli(Network network) : IWorkCodexCli
    {
        public int Checks, Runs;
        public bool OversizedQuiz;
        public readonly List<string> QuestionPrompts = new();
        public string? Failure;
        public Task Ready(string root, CancellationToken ct)
        {
            Checks++;
            if (Failure is not null) throw new WorkModelException(Failure);
            return Task.CompletedTask;
        }
        public Task<string> Run(string root, string instruction, string data, DateTimeOffset dispatchBefore, CancellationToken ct)
        {
            Runs++;
            Assert.True(dispatchBefore > DateTimeOffset.UtcNow);
            Assert.DoesNotContain("fixture-access", data);
            Assert.DoesNotContain(Network.Secret, data);
            if (instruction.StartsWith("Return only"))
            {
                Assert.Equal("{}", data);
                return Task.FromResult("{\"ok\":true}");
            }
            Assert.Contains("PINNED_PROJECT_RULE", data);
            using var doc = JsonDocument.Parse(data);
            if (instruction.StartsWith("Review the supplied") && OversizedQuiz) return Task.FromResult(JsonSerializer.Serialize(ReviewResponse(doc.RootElement)));
            if (instruction.StartsWith("Review the supplied"))
                return Task.FromResult("{\"findings\":[],\"limitations\":[],\"contextRequests\":[]}");
            if (instruction.StartsWith("Assess"))
                return Task.FromResult(JsonSerializer.Serialize(new { results = new[] { new { id = "q1", score = 1, feedback = "Correct." } } }));
            QuestionPrompts.Add(instruction);
            if (OversizedQuiz && QuestionPrompts.Count == 1) throw new WorkModelException("work_model_response_too_large");
            var line = doc.RootElement.GetProperty("stagedLines").EnumerateArray().First(x => x.GetProperty("text").GetString() == "+after").GetProperty("id").GetInt32();
            return Task.FromResult(JsonSerializer.Serialize(new { title = "Filtering", questions = new[] { new { id = "q1", conceptId = network.Concept,
                prompt = "Explain the filter", rubric = "Explain the page boundary.", codeLine = line } } }));
        }
    }

    [Fact]
    public async Task WorkCodex_stderr_echo_is_bounded_and_does_not_reject_valid_stdout()
    {
        var echo = new string('x', 1024 * 1024) + "quota exceeded";
        using var stderr = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(echo));
        using var stdout = new MemoryStream("{}"u8.ToArray());
        var streams = await Task.WhenAll(WorkCodexCli.ReadDiagnostics(stderr, default), WorkCodexCli.ReadAnswer(stdout, default));
        Assert.Equal(echo[^(64 * 1024)..], streams[0]);
        Assert.Equal("{}", streams[1]);
        using var large = new MemoryStream(new byte[256 * 1024 + 1]);
        Assert.Equal("work_model_response_too_large", (await Assert.ThrowsAsync<WorkModelException>(() => WorkCodexCli.ReadAnswer(large, default))).Code);
        Assert.Equal(large.Length, large.Position);
    }

    [Fact]
    public async Task WorkCodex_child_echo_over_pipe_capacity_preserves_answer_and_diagnostic_tail()
    {
        // Exercise real redirected pipes with synthetic stdin, no installed Codex or provider.
        var windows = OperatingSystem.IsWindows();
        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = windows ? Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe") : "/bin/sh",
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true
        };
        string[] args = windows
            ? ["-NoProfile", "-NonInteractive", "-Command", "[Console]::Error.Write([Console]::In.ReadToEnd());[Console]::Out.Write('{}')"]
            : ["-c", "cat >&2; printf '{}'"];
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var child = System.Diagnostics.Process.Start(start)!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var stop = deadline.Token.Register(() => { if (!child.HasExited) child.Kill(true); });
        var diagnostics = WorkCodexCli.ReadDiagnostics(child.StandardError.BaseStream, deadline.Token);
        var answer = WorkCodexCli.ReadAnswer(child.StandardOutput.BaseStream, deadline.Token);
        await child.StandardInput.WriteAsync((new string('x', 384 * 1024) + "usage limit").AsMemory(), deadline.Token);
        child.StandardInput.Close();
        await child.WaitForExitAsync(deadline.Token);
        Assert.Equal(0, child.ExitCode);
        Assert.EndsWith("usage limit", await diagnostics);
        Assert.Equal("{}", await answer);
    }

    [Fact]
    public async Task WorkCodex_explicit_retry_after_oversize_only_requests_short_questions()
    {
        using var h = new Harness();
        h.Network.CliEnabled = true; h.Network.ModelEnabled = false;
        var cli = new FakeCli(h.Network) { OversizedQuiz = true };
        var service = new CodeQuizService(h.Fixture.Store, h.Session, work: new(h.Fixture.Store, h.Session, new(h.Network)) { Cli = cli });
        var p = await service.Preview(h.Fixture.RepositoryRoot, default);
        var review = new CodeReviewService(h.Fixture.Store, h.Session, service);
        var run = await review.Start(p.Root, p.Fingerprint, new(h.Network.Project, h.Network.Repository, 1, "codex_cli"), p.Review, default);
        var failed = await review.Run(run.Id, run.Revision, false, default, prepareQuestions: true);
        Assert.Equal("QuestionsFailed", failed.Stage);
        Assert.Equal("work_model_response_too_large", failed.Error);
        Assert.Equal(2, cli.Runs);
        var done = await review.Run(run.Id, failed.Revision, false, default, prepareQuestions: true);
        Assert.Equal("Done", done.Stage);
        Assert.Equal(failed.CompletedAt, done.CompletedAt);
        Assert.Equal("f1", Assert.Single(done.Findings!).Id);
        Assert.Equal(3, cli.Runs);
        Assert.Equal(3, h.Network.Grants);
        Assert.Contains("1 to 10", cli.QuestionPrompts[0]);
        Assert.Contains("1 to 3", cli.QuestionPrompts[1]);
        var resolved = review.Resolve(done.Id, done.Revision, [new("f1", "Fixed", "")]);
        var reopened = await new CodeReviewService(h.Fixture.Store, h.Session, service).Questions(done.Id, default, resolved.Revision);
        Assert.Equal(done.QuizId, reopened.Id);
        Assert.Equal(3, cli.Runs);
        Assert.Equal(3, h.Network.Grants);
    }

    [Fact]
    public async Task WorkCodex_cli_only_status_test_review_questions_and_grade_use_fresh_grants()
    {
        using var h = new Harness();
        h.Network.CliEnabled = true; h.Network.ModelEnabled = false;
        var cli = new FakeCli(h.Network);
        var service = new CodeQuizService(h.Fixture.Store, h.Session, work: new(h.Fixture.Store, h.Session, new(h.Network)) { Cli = cli });
        var p = await service.Preview(h.Fixture.RepositoryRoot, default);
        var target = Assert.Single(p.WorkTargets!);
        Assert.False(target.Model.Enabled);
        Assert.True(target.CliModel!.Enabled);
        var selection = new WorkQuizSelection(h.Network.Project, h.Network.Repository, 1, "codex_cli");
        var input = JsonSerializer.SerializeToElement(new { root = p.Root, selection }, AgentJson.Options);
        var personal = new SubmissionService(new SyncStore(h.Fixture.Store, h.Fixture.StateRoot), new Auth());
        var operations = new AgentOperations(h.Fixture.Store, personal, workSubmissions: h.Session, workQuizService: service);
        await operations.Dispatch("hello", JsonSerializer.SerializeToElement(new { protocolVersion = 1, workspaceRoots = new[] { p.Root } }), default);
        await operations.Dispatch("work.model.status", input, default);
        Assert.Equal(0, h.Network.Grants); Assert.Equal(0, cli.Runs);
        await operations.Dispatch("work.model.test", input, default);
        Assert.Equal(1, cli.Runs); Assert.Equal(1, h.Network.Grants);
        var review = new CodeReviewService(h.Fixture.Store, h.Session, service);
        var run = await review.Start(p.Root, p.Fingerprint, selection, p.Review, default);
        run = await review.Run(run.Id, run.Revision, false, default, prepareQuestions: true);
        Assert.Equal("Done", run.Stage);
        Assert.Equal("codex_cli", run.Binding.Provider);
        var quiz = service.Sessions(p.Root).Single(s => s.Id == run.QuizId);
        Assert.Equal("Codex CLI", quiz.Model);
        quiz = service.Answers(quiz, quiz.Revision, new() { ["q1"] = "Filter before pagination." }, false);
        Assert.Equal(3, cli.Runs); Assert.Equal(3, h.Network.Grants);
        h.Network.ModelEnabled = true; h.Network.CliEnabled = false;
        Assert.Equal("work_cli_not_allowed", (await Assert.ThrowsAsync<WorkModelException>(() => service.Grade(quiz, default))).Code);
        Assert.Equal(3, cli.Runs);
        h.Network.CliEnabled = true;
        Assert.NotNull((await service.Grade(quiz, default)).CompletedAt);
        Assert.Equal(4, cli.Runs); Assert.Equal(4, h.Network.Grants);
        Assert.Equal(0, h.Network.GatewayCredentials); Assert.Equal(0, h.Network.Calls);
    }

    [Fact]
    public async Task WorkCodex_rejects_unapproved_missing_stale_and_mismatched_grants_without_fallback()
    {
        using var h = new Harness();
        var cli = new FakeCli(h.Network);
        var adapter = new WorkQuizAdapter(h.Fixture.Store, h.Session, new(h.Network)) { Cli = cli };
        var selection = new WorkQuizSelection(h.Network.Project, h.Network.Repository, 1, "codex_cli");
        Task Probe() => adapter.CheckCli(h.Fixture.RepositoryRoot, selection, true, default);
        Assert.Equal("work_cli_not_allowed", (await Assert.ThrowsAsync<WorkModelException>(Probe)).Code);
        Assert.Equal(0, cli.Checks);
        h.Network.CliEnabled = true; cli.Failure = "codex_cli_not_found";
        Assert.Equal("codex_cli_not_found", (await Assert.ThrowsAsync<WorkModelException>(Probe)).Code);
        Assert.Equal(0, h.Network.Grants);
        cli.Failure = null; h.Network.Revision++;
        Assert.Equal("work_model_recipient_changed", (await Assert.ThrowsAsync<WorkModelException>(Probe)).Code);
        h.Network.Revision--;
        h.Network.TransformGrant = g => g with { ActorId = Guid.NewGuid() };
        Assert.Equal("work_model_recipient_changed", (await Assert.ThrowsAsync<WorkModelException>(Probe)).Code);
        h.Network.TransformGrant = g => g with { DispatchBefore = DateTimeOffset.UtcNow.AddMinutes(-1) };
        Assert.Equal("work_model_recipient_changed", (await Assert.ThrowsAsync<WorkModelException>(Probe)).Code);
        Assert.Equal(0, cli.Runs); Assert.Equal(0, h.Network.GatewayCredentials); Assert.Equal(0, h.Network.Calls);
    }

    [Fact]
    public void WorkCodex_fixed_invocation_has_no_repository_shell_provider_overrides_or_ambient_credentials()
    {
        var start = WorkCodexCli.StartInfo("codex", "scratch", false);
        Assert.Equal("scratch", start.WorkingDirectory); Assert.True(start.RedirectStandardInput); Assert.False(start.UseShellExecute);
        Assert.Contains("--ignore-user-config", start.ArgumentList); Assert.Contains("read-only", start.ArgumentList);
        Assert.Contains("--ephemeral", start.ArgumentList); Assert.Contains("shell_tool", start.ArgumentList);
        Assert.DoesNotContain("OPENAI_API_KEY", start.Environment.Keys); Assert.DoesNotContain("CODEX_HOME", start.Environment.Keys);
        Assert.DoesNotContain("OPENAI_BASE_URL", start.Environment.Keys);
        var flags = WorkCodexCli.StartInfo("codex", "scratch", true, checkFeatures: true).ArgumentList;
        var listing = string.Join("\n", flags.Where((f, i) => i > 0 && flags[i - 1] == "--disable").Select(f => $"{f} stable false"));
        Assert.True(WorkCodexCli.EffectiveRestrictions(listing));
        Assert.False(WorkCodexCli.EffectiveRestrictions(listing.Replace("shell_tool stable false", "shell_tool stable true")));
        Assert.False(WorkCodexCli.EffectiveRestrictions(listing.Replace("browser_use stable false", "")));
        Assert.Equal(new[] { "login", "status" }, WorkCodexCli.StartInfo("codex", "scratch", true).ArgumentList.ToArray());
    }
}
