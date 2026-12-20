using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Cli;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed partial class WorkQuizTests
{
    [Theory]
    [InlineData("chrome.exe", "Chrome", "Google", "Browser")]
    [InlineData("ms-teams.exe", "Teams", "Microsoft Corporation", "Allowed")]
    [InlineData("Teams.exe", "Teams", "Microsoft Corporation", "Allowed")]
    [InlineData("SLACK.EXE", "Slack", "Slack Technologies", "Allowed")]
    [InlineData("Zoom.exe", "Zoom Workplace", "Zoom Video Communications", "Allowed")]
    [InlineData("ms-teams.exe", "", "", "Gap")]
    [InlineData("ShellExperienceHost.exe", "", "", "Gap")]
    [InlineData("SearchHost.exe", "", "", "Gap")]
    [InlineData("LockApp.exe", "", "", "Gap")]
    [InlineData("TextInputHost.exe", "", "", "Gap")]
    [InlineData("explorer.exe", "", "", "Gap")]
    [InlineData("ChatGPT.exe", "Codex", "", "AI")]
    [InlineData("ChatGPT.exe", "ChatGPT", "", "AI")]
    [InlineData("Claude.exe", "Claude", "", "AI")]
    [InlineData("ChatGPT.exe", "Notes", "", "Switch")]
    [InlineData("Notepad.exe", "Notepad", "", "Switch")]
    public void Foreground_rules_respect_exceptions_and_uncertainty(string file, string product, string publisher, string expected)
    {
        Assert.Equal(expected, ForegroundMonitor.Classify(file, product, publisher, ["Teams", "Slack", "Zoom"]));
    }

    [Fact]
    public void Project_exceptions_are_narrow_and_known()
    {
        new VerificationPolicy(VerificationPolicy.Supported).Validate();
        foreach (var name in new[] { "*", "Chrome", "https://chatgpt.com", "https://app.slack.com.evil.test", "slack.exe" })
            Assert.Throws<ArgumentException>(() => new VerificationPolicy([name]).Validate());
        Assert.Throws<ArgumentException>(() => new VerificationPolicy(["Teams", "Teams"]).Validate());
        Assert.Equal("Switch", ForegroundMonitor.Classify("Teams.exe", "Teams", "Microsoft", []));
    }

    [Theory]
    [InlineData(0, 0.25)]
    [InlineData(0.5, 0.50)]
    [InlineData(1, 0.75)]
    public void Deduction_is_local_once_with_fifty_percentage_points_of_recovery(double follow, double expected)
    {
        var concept = Guid.NewGuid();
        FinalReportQuestion Q(string id, double score, string? parent = null) =>
            new(id, [concept], "prompt", "answer", score, "feedback", "criterion", parent, false, false);
        FinalReportQuestion[] questions = [Q("a", 1), Q("b", 1), Q("c", follow, "a")];
        Observation[] signals = [new("a", true, true, 4, 200), new("b", Copies: 8), new("c", Kind: "Fresh")];
        var scored = VerificationResult.Compute(1, signals, questions, true);
        Assert.Equal((decimal)expected, scored.Credits[0].Adjusted);
        Assert.Equal((1m + (decimal)expected) / 2m, scored.Adjusted);
        Assert.Equal(1m, scored.Raw);
        var pilot = VerificationResult.Calculate(1, signals, questions);
        Assert.False(pilot.Deductions);
        Assert.Equal(1m, pilot.Adjusted);
        Assert.Throws<ArgumentException>(() => scored.Validate(questions));
        Assert.Throws<ArgumentException>(() => (pilot with { Adjusted = 0 }).Validate(questions));
        questions[0] = Q("a", .8);
        Assert.Equal(.8m * (decimal)expected, VerificationResult.Compute(1, signals, questions, true).Credits[0].Adjusted);
        signals[2] = signals[2] with { Interrupted = true };
        Assert.Equal(.2m, VerificationResult.Compute(1, signals, questions, true).Credits[0].Adjusted);
        signals[0] = new("a", Interrupted: true);
        Assert.Equal(.8m, VerificationResult.Compute(1, [signals[0]], [questions[0]], true).Adjusted);
    }

    [Fact]
    public async Task Verified_review_hides_prompts_until_start_and_keeps_followup_and_retake_separate()
    {
        using var h = new Harness();
        h.Network.ReviewResult = data => ReviewResponse(data);
        h.Network.Verification = new(["Teams"]);
        h.Network.QuestionCount = 2;
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(preview.Root, preview.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), preview.Review, default);
        run = await reviews.Run(run.Id, run.Revision, false, default);
        run = reviews.Resolve(run.Id, run.Revision, [new("f1", "Disputed", "This is the project convention.")]);
        var s = await reviews.Questions(run.Id, default);
        Assert.NotNull(s.Verification);
        Assert.DoesNotContain("Explain the filter", JsonSerializer.Serialize(CodeQuizService.View(s)));
        Assert.Throws<AgentException>(() => h.Service.Answers(s, s.Revision, new() { ["1"] = "bypass" }));
        await Assert.ThrowsAsync<AgentException>(() => h.Service.Grade(s, default));
        var sensor = "Allowed";
        var ops = new AgentOperations(h.Fixture.Store, h.Session, h.Service, true) { SampleForTests = () => sensor };
        await ops.Dispatch("hello", JsonSerializer.SerializeToElement(new { protocolVersion = IdeBridge.ProtocolVersion, workspaceRoots = new[] { s.Root } }), default);
        var segment = Guid.NewGuid();
        Task<object> Send(object body) => ops.Dispatch("verification.exchange", JsonSerializer.SerializeToElement(body, AgentJson.Options), default);
        var first = JsonSerializer.SerializeToElement(await Send(new { s.Id, segment, sequence = 0, action = "start" }), ReportCardContract.Json);
        Assert.Equal("1", first.GetProperty("id").GetString());
        Assert.False(first.TryGetProperty("rubric", out _));
        Assert.Throws<AgentException>(() => h.Fixture.Store.VerificationLock(run.Id));
        await Assert.ThrowsAsync<AgentException>(() => Send(new { s.Id, segment = Guid.NewGuid(), sequence = 1, action = "pulse", question = "1", answer = "wrong window" }));
        var pulse = new { s.Id, segment, sequence = 1, action = "pulse", question = "1", answer = "before pagination", assisted = false };
        await Send(pulse);
        await Assert.ThrowsAsync<AgentException>(() => Send(pulse));
        sensor = "AI";
        await Task.Delay(450);
        sensor = "Allowed";
        await Send(new { s.Id, segment, sequence = 2, action = "navigate", question = "1", answer = "before pagination", assisted = false, navigate = 1 });
        await Send(new { s.Id, segment, sequence = 3, action = "lock", question = "2", answer = "before pagination", assisted = false });
        s = h.Service.Get(s.Id, [s.Root]);
        Assert.True(s.Verification!.Observations[0].Ai);
        Assert.False(s.Verification.Observations[1].Flagged);
        s = await h.Service.Grade(s, default);
        Assert.Null(s.CompletedAt);
        Assert.DoesNotContain("Correct filter reasoning.", JsonSerializer.Serialize(CodeQuizService.View(s)));
        Assert.Equal(2, s.Verification!.Round);
        Assert.Equal("Fresh", s.Verification.Observations[2].Kind);
        Assert.Equal("Clarification", s.Verification.Observations[3].Kind);
        s = h.Service.SaveVerification(s, s.Verification with { Locked = true },
            s.Questions.Select(q => q.FollowsUpQuestionId == null ? q : q with { Answer = "changed condition" }).ToArray());
        s = await h.Service.Grade(s, default);
        Assert.NotNull(s.CompletedAt);
        var reports = new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        await reports.Generate(s, default);
        var json = JsonSerializer.SerializeToElement(await reports.Preview(s, "Work", default), ReportCardContract.Json);
        var report = json.GetProperty("payload").Deserialize<WorkReportSubmission>(ReportCardContract.Json)!;
        ReportCardContract.Validate(report);
        Assert.Equal(3, report.SchemaVersion);
        Assert.Equal(2, report.Verification!.Credits.Length);
        Assert.Equal(.75m, report.Verification.Adjusted);
        await Assert.ThrowsAsync<AgentException>(() => h.Service.Retake(s, default));
        h.Network.Prompt = "What happens when the offset changes?";
        var next = await h.Service.Retake(s, default);
        Assert.Equal(2, next.Verification!.Attempt);
        Assert.All(next.Verification.Observations, x => Assert.False(x.Flagged));
        Assert.Equal(next.Id, (await reviews.Questions(run.Id, default)).Id);
        Assert.Equal(next.Id, (await h.Service.Retake(s, default)).Id);
        Assert.True(h.Service.Get(s.Id, [s.Root]).Verification!.Observations[0].Ai);
    }
}
