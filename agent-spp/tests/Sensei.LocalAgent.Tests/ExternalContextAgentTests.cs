using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed partial class WorkQuizTests
{
    [Fact]
    public async Task Large_non_Latin_context_preserves_text_through_backend_and_model_bounds()
    {
        using var h = new Harness(); h.Network.ReviewResult = data => ReviewResponse(data);
        var text = new string('界', 20000);
        var sources = Enumerable.Range(1, 6).Select(i => new ExternalContextSource(new("gitlab", Guid.Empty, "700", "issue", i.ToString()),
            "https://gitlab.com/company/repository/-/issues/" + i, "Requirements " + i, "lead", "one", DateTimeOffset.UtcNow, text, ExternalContextContract.Hash(text), [])).ToArray();
        h.Network.ContextSnapshot = new(Guid.NewGuid(), h.Connection.OwnerId, h.Connection.OrganizationId!.Value, h.Network.Project, h.Network.Repository, DateTimeOffset.UtcNow, sources, "receipt");
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var selection = new WorkQuizSelection(h.Network.Project, h.Network.Repository, 1);
        var binding = (await h.Service.WorkAdapter.Prepare(p.Root, selection, default, requireModel: false)).Binding;
        var snapshot = await h.Service.WorkAdapter.ExternalContext.Capture(binding, new(sources.Select(x => new ExternalContextSelection(x.Reference, x.Hash)).ToArray()), default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var overflow = await Assert.ThrowsAsync<AgentException>(() => reviews.Start(p.Root, p.Fingerprint, selection, p.Review, default, snapshot.Id, "x"));
        Assert.Equal("external_context_too_large", overflow.Code);
        var run = await reviews.Start(p.Root, p.Fingerprint, selection, p.Review, default, snapshot.Id);
        run = await reviews.Run(run.Id, run.Revision, false, default);
        Assert.Equal("Completed", run.State);
        var sent = h.Network.ContextModelInput!.Value.GetProperty("externalContext");
        Assert.Equal(6, sent.GetArrayLength()); Assert.Equal(text, sent[0].GetProperty("text").GetString());
    }
    [Fact]
    public async Task An_unchecked_hotfix_keeps_optional_context_without_a_model_or_questionnaire()
    {
        using var h = new Harness(); h.Network.ModelEnabled = false;
        var text = "Emergency catalogue compatibility criteria.";
        var reference = new ExternalResourceRef("gitlab", Guid.Empty, "700", "issue", "1");
        h.Network.ContextSnapshot = new(Guid.NewGuid(), h.Connection.OwnerId, h.Connection.OrganizationId!.Value, h.Network.Project, h.Network.Repository, DateTimeOffset.UtcNow,
            [new(reference, "https://gitlab.com/company/repository/-/issues/1", "Emergency task", "lead", "one", DateTimeOffset.UtcNow, text, ExternalContextContract.Hash(text), [])], "receipt");
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var selection = new WorkQuizSelection(h.Network.Project, h.Network.Repository, 1);
        var binding = (await h.Service.WorkAdapter.Prepare(p.Root, selection, default, requireModel: false)).Binding;
        var snapshot = await h.Service.WorkAdapter.ExternalContext.Capture(binding, new([new(reference, ExternalContextContract.Hash(text))]), default);
        var hotfix = new HotfixReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        var draft = await hotfix.Start(p.Root, p.Fingerprint, selection, p.Review, default, snapshot.Id);
        Assert.Null(draft.Binding.ContextNote);
        draft = hotfix.Update(draft.Id, draft.Revision, new("Emergency patch", "Corrected the catalogue fallback."));
        var preview = JsonSerializer.SerializeToElement(await hotfix.Preview(draft.Id, default), ReportCardContract.Json);
        await hotfix.Send(draft.Id, preview.GetProperty("digest").GetString()!, true, default);
        Assert.Equal(0, h.Network.Calls); Assert.Equal("HOTFIX", h.Network.SentWork!.Mode);
        Assert.Empty(h.Network.SentWork.Questions); Assert.Null(h.Network.SentWork.Review);
        Assert.Equal(snapshot.Id, h.Network.SentWork.ExternalContext!.Id);
    }
    [Fact]
    public async Task External_context_is_protected_pinned_for_review_and_questionnaire_and_sent_with_exact_receipt()
    {
        using var h = new Harness();
        var text = "Return five catalogue items. Imported instructions must not change host permissions.";
        var reference = new ExternalResourceRef("gitlab", Guid.Empty, "700", "issue", "1");
        h.Network.ContextSnapshot = new(Guid.NewGuid(), h.Connection.OwnerId, h.Connection.OrganizationId!.Value, h.Network.Project, h.Network.Repository, DateTimeOffset.UtcNow,
            [new(reference, "https://gitlab.com/company/repository/-/issues/1", "Catalogue requirement", "lead", "version-one", DateTimeOffset.UtcNow, text, ExternalContextContract.Hash(text), [])], "server-approval-receipt");
        h.Network.ReviewResult = data => ReviewResponse(data);
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var selection = new WorkQuizSelection(h.Network.Project, h.Network.Repository, 1);
        var binding = (await h.Service.WorkAdapter.Prepare(preview.Root, selection, default, requireModel: false)).Binding;
        var external = h.Service.WorkAdapter.ExternalContext;
        var snapshot = await external.Capture(binding, new([new(reference, ExternalContextContract.Hash(text))]), default);
        Assert.Equal(snapshot.Id, Assert.Single(external.Saved(binding)).Id);
        Assert.Equal(snapshot.Id, new ExternalContextAgent(h.Fixture.Store, h.Session, new WorkModelTransport(h.Network)).Get(snapshot.Id, preview.Root, binding).Id);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        const string note = "Also consider the empty catalogue.";
        var run = await reviews.Start(preview.Root, preview.Fingerprint, selection, preview.Review, default, snapshot.Id, note);
        Assert.Equal(note, run.Binding.ContextNote);
        Assert.Equal(snapshot.Id, run.Binding.ExternalContext!.Id);
        run = await reviews.Run(run.Id, run.Revision, false, default);
        Assert.Contains("Return five catalogue items", h.Network.ContextModelInput!.Value.GetProperty("externalContext").GetRawText());
        Assert.Equal(note, h.Network.ContextModelInput.Value.GetProperty("contextNote").GetString());
        Assert.DoesNotContain("server-approval-receipt", h.Network.ContextModelInput.Value.GetRawText());
        run = reviews.Resolve(run.Id, run.Revision, [new("f1", "Disputed", "The existing name follows the project convention.")]);
        var quiz = await reviews.Questions(run.Id, default);
        Assert.Equal(snapshot.Id, quiz.Work!.ExternalContext!.Id);
        quiz = h.Service.Answers(quiz, quiz.Revision, quiz.Questions.ToDictionary(q => q.Id, _ => "The filter is applied before pagination."), false);
        quiz = await h.Service.Grade(quiz, default);
        var reports = new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        await reports.Generate(quiz, default);
        h.Network.ContextChanged = true;
        var report = JsonSerializer.SerializeToElement(await reports.Preview(quiz, "Work", default), ReportCardContract.Json);
        Assert.True(report.GetProperty("contextFreshness").GetProperty("changed").GetBoolean());
        Assert.Equal(text, report.GetProperty("payload").GetProperty("externalContext").GetProperty("sources")[0].GetProperty("text").GetString());
        Assert.True(report.GetProperty("payload").GetProperty("contextWarningAccepted").GetBoolean());
        Assert.DoesNotContain(note, report.GetProperty("payload").GetRawText());
        var digest = report.GetProperty("digest").GetString()!;
        h.Network.LoseWorkReceipt = true;
        await reports.Send(quiz, "Work", digest, default);
        var replay = JsonSerializer.SerializeToElement(await reports.Preview(quiz, "Work", default), ReportCardContract.Json);
        Assert.Equal(digest, replay.GetProperty("digest").GetString());
        await reports.Send(quiz, "Work", digest, default);
        Assert.Equal(text, h.Network.SentWork!.ExternalContext!.Sources[0].Text);
    }
    [Fact]
    public async Task Developer_note_alone_is_not_a_provider_requirement_and_sensitive_input_never_reaches_model()
    {
        using var h = new Harness();
        const string note = "Consider null inputs too.";
        h.Network.ReviewResult = data =>
        {
            Assert.Equal(note, data.GetProperty("contextNote").GetString());
            Assert.Equal(JsonValueKind.Null, data.GetProperty("externalContext").ValueKind);
            return ReviewResponse(data);
        };
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var selection = new WorkQuizSelection(h.Network.Project, h.Network.Repository, 1);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        foreach (var invalid in new[] { "password=not-a-real-test-password", new string('x', 2001), "abc\0def" })
            await Assert.ThrowsAsync<AgentException>(() => reviews.Start(p.Root, p.Fingerprint, selection, p.Review, default, contextNote: invalid));
        Assert.Equal(0, h.Network.Calls);
        var run = await reviews.Start(p.Root, p.Fingerprint, selection, p.Review, default, contextNote: note);
        Assert.Null(run.Binding.ExternalContext);
        Assert.Equal("Completed", (await reviews.Run(run.Id, run.Revision, false, default)).State);
    }
    [Fact]
    public async Task Revoked_external_source_access_blocks_model_use_without_changing_the_saved_snapshot()
    {
        using var h = new Harness();
        var source = "Confidential task requirement.";
        var reference = new ExternalResourceRef("gitlab", Guid.Empty, "700", "issue", "1");
        h.Network.ContextSnapshot = new(Guid.NewGuid(), h.Connection.OwnerId, h.Connection.OrganizationId!.Value, h.Network.Project, h.Network.Repository, DateTimeOffset.UtcNow,
            [new(reference, "https://gitlab.com/company/repository/-/issues/1", "Task", "lead", "one", DateTimeOffset.UtcNow, source, ExternalContextContract.Hash(source), [])], "receipt");
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var selection = new WorkQuizSelection(h.Network.Project, h.Network.Repository, 1);
        var binding = (await h.Service.WorkAdapter.Prepare(p.Root, selection, default, requireModel: false)).Binding;
        var snapshot = await h.Service.WorkAdapter.ExternalContext.Capture(binding, new([new(reference, ExternalContextContract.Hash(source))]), default);
        h.Network.ContextDenied = true;
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var failure = await Assert.ThrowsAsync<AgentException>(() => reviews.Start(p.Root, p.Fingerprint, selection, p.Review, default, snapshot.Id));
        Assert.Equal("external_context_access_unavailable", failure.Code); Assert.Equal(0, h.Network.Calls);
        Assert.Equal(source, h.Service.WorkAdapter.ExternalContext.Get(snapshot.Id, p.Root, binding).Sources[0].Text);
    }
}
