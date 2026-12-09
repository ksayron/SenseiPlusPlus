using System.Net;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed partial class WorkQuizTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public async Task Small_real_patch_accepts_adaptive_question_counts_and_report_contract(int count)
    {
        using var h = new Harness(); h.Network.QuestionCount = count;
        var quiz = await h.Generate(await h.Service.Preview(h.Fixture.RepositoryRoot, default));
        Assert.Equal(count, quiz.Questions.Length);
        quiz = h.Service.Answers(quiz, quiz.Revision, quiz.Questions.ToDictionary(q => q.Id, _ => "The boundary controls which records are returned."), false);
        quiz = await h.Service.Grade(quiz, default); Assert.NotNull(quiz.CompletedAt);
        var reports = new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        await reports.Generate(quiz, default);
        var preview = JsonSerializer.SerializeToElement(await reports.Preview(quiz, "Work", default), ReportCardContract.Json);
        Assert.Equal(count, preview.GetProperty("payload").GetProperty("questions").GetArrayLength());
    }
    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public async Task Out_of_range_model_questionnaire_is_not_saved(int count)
    {
        using var h = new Harness(); h.Network.QuestionCount = count;
        var error = await Assert.ThrowsAsync<AgentException>(() => h.Generate(h.Service.Preview(h.Fixture.RepositoryRoot, default).GetAwaiter().GetResult()));
        Assert.Equal("openrouter_invalid_quiz", error.Code); Assert.Empty(h.Service.Sessions(h.Fixture.RepositoryRoot));
    }
    [Fact]
    public async Task Helped_answer_is_frozen_and_new_case_survives_restart_before_estimate_eligibility()
    {
        using var h = new Harness(); h.Network.QuestionCount = 1;
        var quiz = await h.Generate(await h.Service.Preview(h.Fixture.RepositoryRoot, default));
        quiz = h.Service.Answers(quiz, quiz.Revision, quiz.Questions.ToDictionary(q => q.Id, _ => "An explanation supplied with help."), true);
        quiz = await h.Service.Grade(quiz, default); Assert.Null(quiz.CompletedAt); Assert.Equal(2, quiz.Questions.Length);
        var original = quiz.Questions[0]; var fresh = quiz.Questions[1]; Assert.Equal(original.Id, fresh.FollowsUpQuestionId);
        Assert.False(WorkKnowledgeContract.SupportsEstimate(CodeQuizService.Facts(quiz, original.ConceptId)));
        var restarted = new CodeQuizService(h.Fixture.Store, h.Session, work: new(h.Fixture.Store, h.Session, new(h.Network)));
        quiz = restarted.Get(quiz.Id, [h.Fixture.RepositoryRoot]);
        var view = JsonSerializer.SerializeToElement(CodeQuizService.View(quiz), ReportCardContract.Json);
        Assert.NotEqual(JsonValueKind.Null, view.GetProperty("questions")[0].GetProperty("rubric").ValueKind);
        Assert.Equal(JsonValueKind.Null, view.GetProperty("questions")[1].GetProperty("rubric").ValueKind);
        Assert.Throws<AgentException>(() => restarted.Answers(quiz, quiz.Revision,
            quiz.Questions.ToDictionary(q => q.Id, _ => "Rewrite exposed answers"), false));
        quiz = restarted.Answers(quiz, quiz.Revision, quiz.Questions.ToDictionary(q => q.Id,
            q => q.Feedback.Length > 0 ? q.Answer : "The changed boundary returns a different set of records."), false);
        quiz = await restarted.Grade(quiz, default); Assert.NotNull(quiz.CompletedAt);
        Assert.True(WorkKnowledgeContract.SupportsEstimate(CodeQuizService.Facts(quiz, original.ConceptId)));
        var regraded = await restarted.Reassess(quiz, default);
        Assert.All(regraded.Questions, q => Assert.True(q.AnswerAware));
        Assert.False(WorkKnowledgeContract.SupportsEstimate(CodeQuizService.Facts(regraded, original.ConceptId)));
    }
    [Fact]
    public async Task Help_at_ten_questions_completes_without_fabricating_fresh_evidence()
    {
        using var h = new Harness(); h.Network.QuestionCount = 10;
        var quiz = await h.Generate(await h.Service.Preview(h.Fixture.RepositoryRoot, default));
        quiz = h.Service.Answers(quiz, quiz.Revision, quiz.Questions.ToDictionary(q => q.Id, _ => "An assisted explanation."), true);
        quiz = await h.Service.Grade(quiz, default); Assert.NotNull(quiz.CompletedAt); Assert.Equal(10, quiz.Questions.Length);
        Assert.False(WorkKnowledgeContract.SupportsEstimate(CodeQuizService.Facts(quiz, quiz.Questions[0].ConceptId)));
    }
    [Fact]
    public async Task First_sending_confirmation_is_persisted_even_if_live_Work_access_is_already_disabled()
    {
        using var h = new Harness(); h.Network.QuestionCount = 1;
        var quiz = await h.Generate(await h.Service.Preview(h.Fixture.RepositoryRoot, default));
        quiz = h.Service.Answers(quiz, quiz.Revision, quiz.Questions.ToDictionary(q => q.Id, _ => "A permitted answer."), false);
        quiz = await h.Service.Grade(quiz, default);
        var reports = new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network); await reports.Generate(quiz, default);
        var preview = JsonSerializer.SerializeToElement(await reports.Preview(quiz, "Work", default), ReportCardContract.Json);
        h.Network.Denied = true; h.Network.ReportStatus = HttpStatusCode.Forbidden;
        var result = JsonSerializer.SerializeToElement(await reports.Send(quiz, "Work", preview.GetProperty("digest").GetString()!, default), ReportCardContract.Json);
        Assert.Equal("Waiting", result.GetProperty("delivery").GetProperty("state").GetString());
        Assert.NotEqual(default, result.GetProperty("delivery").GetProperty("confirmedAt").GetDateTimeOffset());
        h.Network.Denied = false; h.Network.ReportStatus = null;
        var queued = await new WorkReportOutbox(h.Fixture.Store, h.Session, h.Network).Dispatch(quiz.Id, default);
        Assert.Equal("Sent", queued.State); Assert.NotNull(queued.Receipt);
    }
}
