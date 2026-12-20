using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed partial class WorkQuizTests
{
    private sealed class Auth : IAgentTransport
    {
        public Task<Connection> Login(string s, bool i, CancellationToken ct) => throw new NotSupportedException();
        public Task<Connection> Refresh(Connection c, CancellationToken ct) => Task.FromResult(c);
        public Task Logout(Connection c, CancellationToken ct) => Task.CompletedTask;
        public Task<AgentConcept[]> Concepts(Connection c, CancellationToken ct) => throw new InvalidOperationException("Personal catalog must not be used");
        public Task<ExperienceBaseline> ExperienceBaseline(Connection c, CancellationToken ct) => throw new InvalidOperationException("Personal baseline must not be used");
        public Task<CodeQuizReceipt> ImportCodeQuiz(Connection c, CodeQuizImport p, CancellationToken ct) => throw new InvalidOperationException("Personal import must not be used");
    }
    private sealed class Network(Connection connection) : HttpMessageHandler
    {
        public readonly Guid Project = Guid.NewGuid(), Repository = Guid.NewGuid(), Concept = Guid.NewGuid();
        public int Revision = 1, Calls, QuestionCount = 4;
        public VerificationPolicy? Verification;
        public string Prompt = "Explain the filter";
        public HttpStatusCode? ReportStatus;
        public bool Denied, Wait;
        public bool ModelEnabled = true;
        public bool CliEnabled;
        public int Grants, GatewayCredentials;
        public Func<WorkCliGrant, WorkCliGrant>? TransformGrant;
        public Func<JsonElement, object>? ReviewResult;
        public HttpStatusCode? BackendFailure;
        public WorkRepositoryChoice[]? Choices;
        public TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public const string Secret = "company-key-not-for-local-history";
        public int LinkedRequests, PrivateSubmissions;
        public Guid LinkedId = Guid.NewGuid();
        public bool LosePrivateReceipt, ModelOnly;
        public string AuthorizationState = "Approved";
        public WorkKnowledgeSnapshot? KnowledgeSnapshot;
        public WorkReportSubmission? SentWork;
        public ExternalContextSnapshot? ContextSnapshot;
        public bool ContextDenied, ContextChanged;
        public JsonElement? ContextModelInput;
        public JsonElement? SummaryInput;
        public WorkKnowledgeReport? SentPrivate;
        public bool LoseWorkReceipt;
        public WorkRepositoryChoice Choice => new(connection.OrganizationId!.Value, Project, "Project", Repository, "Repository", "https://gitlab.com/company/repository.git");
        public WorkModelMetadata Metadata => new(connection.OrganizationId!.Value, Project, Repository, "https://model.test/chat", "company/model", Revision, ModelEnabled);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            object output;
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/agent/work-knowledge/linked")
            {
                if (ModelOnly)
                {
                    var denied = new HttpResponseMessage(HttpStatusCode.Forbidden);
                    denied.Headers.WwwAuthenticate.ParseAdd("Bearer error=\"insufficient_access\"");
                    return denied;
                }
                LinkedRequests++;
                Assert.Equal(connection.AccessToken, request.Headers.Authorization?.Parameter);
                var input = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                Assert.Equal(connection.OwnerId, input.GetProperty("workOwnerId").GetGuid());
                Assert.Equal(Project, input.GetProperty("projectId").GetGuid());
                Assert.Equal(Repository, input.GetProperty("repositoryId").GetGuid());
                Assert.Equal(connection.OrganizationId, input.GetProperty("organizationId").GetGuid());
                Assert.Equal(Revision, input.GetProperty("recipientRevision").GetInt32());
                Assert.Equal("gateway", input.GetProperty("provider").GetString());
                Assert.Equal(Concept, input.GetProperty("conceptIds")[0].GetGuid());
                Assert.DoesNotContain("question", input.GetRawText());
                if (LinkedRequests > 1) Assert.Equal(LinkedId, input.GetProperty("priorAuthorizationId").GetGuid());
                KnowledgeSnapshot ??= new(Guid.NewGuid(), input.GetProperty("reviewId").GetGuid(), [new(Concept, null, 0)], Metadata.Endpoint, DateTimeOffset.UtcNow.AddMinutes(20));
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = LinkedId, capability = new string('c', 64), expiresAt = KnowledgeSnapshot.ExpiresAt }) };
            }
            if (path == "/connect/work-knowledge/request")
            {
                var input = (await request.Content!.ReadFromJsonAsync<WorkKnowledgeRequest>(ct))!;
                Assert.Equal(connection.OwnerId, input.WorkOwnerId); Assert.Equal(Metadata.Endpoint, input.ModelRecipient);
                KnowledgeSnapshot = new(Guid.NewGuid(), input.ReviewId, [new(Concept, .8, 3)], input.ModelRecipient, DateTimeOffset.UtcNow.AddMinutes(20));
                var id = Guid.NewGuid(); return new(HttpStatusCode.OK) { Content = JsonContent.Create(new WorkKnowledgeConnection(id, new string('s', 64), $"/settings?knowledgeRequest={id}", DateTimeOffset.UtcNow.AddMinutes(10))) };
            }
            if (path == "/connect/work-knowledge/poll") return new(HttpStatusCode.OK) { Content = JsonContent.Create(new WorkKnowledgeAccess(AuthorizationState, AuthorizationState == "Approved" ? new string('c', 64) : null, DateTimeOffset.UtcNow.AddMinutes(20))) };
            if (path.StartsWith("/api/v1/agent/work-knowledge/", StringComparison.Ordinal))
            {
                Assert.Equal(new string('c', 64), request.Headers.Authorization?.Parameter);
                if (path.EndsWith("/snapshot", StringComparison.Ordinal)) return new(HttpStatusCode.OK) { Content = JsonContent.Create(KnowledgeSnapshot) };
                if (path.EndsWith("/receipt", StringComparison.Ordinal))
                {
                    if (SentPrivate is null) return new(HttpStatusCode.NotFound);
                    return new(HttpStatusCode.OK) { Content = JsonContent.Create(new WorkKnowledgeReceipt(SentPrivate.Id, WorkKnowledgeContract.Digest(SentPrivate), "Pending")) };
                }
                PrivateSubmissions++;
                SentPrivate = await request.Content!.ReadFromJsonAsync<WorkKnowledgeReport>(ct);
                if (LosePrivateReceipt) throw new HttpRequestException("Synthetic lost receipt");
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new WorkKnowledgeReceipt(SentPrivate!.Id, WorkKnowledgeContract.Digest(SentPrivate), "Pending")) };
            }
            if (path == "/api/v1/agent/work/reports")
            {
                if (ReportStatus is { } status) return new(status) { Content = JsonContent.Create(new { code = "account_restricted" }) };
                Assert.Equal(connection.AccessToken, request.Headers.Authorization?.Parameter);
                var input = (await request.Content!.ReadFromJsonAsync<WorkReportSubmission>(ct))!;
                if (SentWork is not null) Assert.Equal(ReportCardContract.Digest(SentWork), ReportCardContract.Digest(input));
                SentWork = input;
                if (LoseWorkReceipt) { LoseWorkReceipt = false; throw new HttpRequestException("Fixture lost response after acceptance"); }
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new WorkReportReceipt(input.Id, ReportCardContract.Digest(input),
                    $"/work?project={Project}&report={input.Id}", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMonths(1))) };
            }
            if (request.RequestUri!.Host == "sensei.test")
            {
                Assert.Equal(connection.AccessToken, request.Headers.Authorization?.Parameter);
                if (Denied) return new(HttpStatusCode.Forbidden);
                if (BackendFailure is { } failure) return new(failure);
                var choice = Choices?.FirstOrDefault(x => request.RequestUri.AbsolutePath.Contains(x.RepositoryId.ToString(), StringComparison.Ordinal)) ?? Choice;
                if (path.EndsWith("/context/providers")) output = new[] { new ExternalContextProvider("gitlab", Guid.Empty, "https://gitlab.com", ["issue"]) };
                else if (path.EndsWith("/context/resolve/gitlab")) output = ContextSnapshot!.Sources;
                else if (path.EndsWith("/context/capture")) output = ContextSnapshot!;
                else if (path.EndsWith("/context/check")) output = new ExternalContextFreshness(DateTimeOffset.UtcNow, ContextSnapshot!.Sources.Select(x => new ExternalContextStatus(x.Reference, ContextDenied ? "Denied" : ContextChanged ? "Changed" : "Current")).ToArray());
                else if (request.RequestUri.AbsolutePath.EndsWith("/repositories")) output = Choices ?? [Choice];
                else if (request.RequestUri.AbsolutePath.EndsWith("/quiz-context")) output = new WorkQuizContext(choice,
                    new(1, choice.OrganizationId, choice.ProjectId, 1, ReviewRulesSettings.Empty with { Instruction = "PINNED_PROJECT_RULE", Verification = Verification }, null, null),
                    [new(Concept, "Filtering")], Metadata with { ProjectId = choice.ProjectId, RepositoryId = choice.RepositoryId }, DateTimeOffset.UtcNow.AddMinutes(5),
                    CliEnabled ? new(choice.OrganizationId, choice.ProjectId, choice.RepositoryId, "cli://codex", "Codex CLI", Revision, true) : null);
                else if (path.EndsWith("/codex-cli-grant"))
                {
                    Grants++;
                    Assert.True(CliEnabled);
                    var requestBody = (await request.Content!.ReadFromJsonAsync<WorkModelRequest>(ct))!;
                    Assert.Equal(Revision, requestBody.ExpectedRecipientRevision);
                    var grant = new WorkCliGrant(connection.OwnerId, choice.OrganizationId, choice.ProjectId, choice.RepositoryId,
                        "cli://codex", "Codex CLI", Revision, DateTimeOffset.UtcNow.AddSeconds(30), requestBody.RequestId);
                    output = TransformGrant?.Invoke(grant) ?? grant;
                }
                else
                {
                    GatewayCredentials++;
                    var input = await request.Content!.ReadFromJsonAsync<WorkModelRequest>(ct);
                    if (input!.ExpectedRecipientRevision != Revision) return new(HttpStatusCode.Conflict) { Content = JsonContent.Create(new { code = "model_recipient_changed" }) };
                    output = new WorkModelCredential { OrganizationId = connection.OrganizationId!.Value, ProjectId = Project, RepositoryId = Repository,
                        Endpoint = Metadata.Endpoint, Model = Metadata.Model, ApiKey = Secret, RecipientRevision = Revision, CredentialRevision = 1, DispatchBefore = DateTimeOffset.UtcNow.AddSeconds(30) };
                }
            }
            else
            {
                Calls++; Started.TrySetResult();
                Assert.Equal(Secret, request.Headers.Authorization?.Parameter);
                var text = await request.Content!.ReadAsStringAsync(ct); Assert.DoesNotContain(Secret, text); Assert.Contains("PINNED_PROJECT_RULE", text);
                if (Wait) await Task.Delay(Timeout.Infinite, ct);
                using var doc = JsonDocument.Parse(text);
                var instruction = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
                using var data = JsonDocument.Parse(doc.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
                if (ContextSnapshot is not null) ContextModelInput = data.RootElement.Clone();
                if (instruction.StartsWith("Prepare two")) SummaryInput = data.RootElement.Clone();
                object result = instruction.StartsWith("Review the supplied") ? ReviewResult!(data.RootElement) : instruction.StartsWith("Prepare two") ? new { work = new ReportPresentation("Filtering change", "Added filtering before pagination."), personal = new ReportPresentation("Filtering change", "Added filtering before pagination.") }
                    : instruction.StartsWith("You are finishing") ? PrivateResult(data.RootElement)
                    : instruction.StartsWith("Assess")
                    ? new { results = data.RootElement.GetProperty("questions").EnumerateArray().Select(q => new { id = q.GetProperty("id").GetString(), score = .75, feedback = "Correct filter reasoning." }) }
                    : instruction.StartsWith("Create fresh") ? (object)new { questions = data.RootElement.GetProperty("candidates").EnumerateArray().Select(q => new { followsUpQuestionId = q.GetProperty("id").GetString(), prompt = "What changes if the second filter runs after the boundary for case " + q.GetProperty("id").GetString() + "?", rubric = "Identify which records are excluded by the changed boundary.", codeLine = data.RootElement.GetProperty("stagedLines").EnumerateArray().First(x => x.GetProperty("text").GetString() == "+after").GetProperty("id").GetInt32() }) }
                    : new { title = "Company filter", questions = Enumerable.Range(1, QuestionCount).Select(i => new { id = i.ToString(), conceptId = Concept, prompt = Prompt, codeLine = data.RootElement.GetProperty("stagedLines").EnumerateArray().First(x => x.GetProperty("text").GetString() == "+after").GetProperty("id").GetInt32(), rubric = "It filters before pagination." }) };
                output = new { choices = new[] { new { message = new { content = JsonSerializer.Serialize(result) }, finish_reason = "stop" } } };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(output) };
        }
        private object PrivateResult(JsonElement data)
        {
            Assert.DoesNotContain("Added filtering before pagination.", data.GetRawText());
            if (LinkedRequests > 0) Assert.Equal(JsonValueKind.Null, data.GetProperty("concepts")[0].GetProperty("value").ValueKind);
            else Assert.Equal(.8, data.GetProperty("concepts")[0].GetProperty("value").GetDouble());
            return new { concepts = new[] { new { conceptId = Concept, newValue = .7, state = "Changed", feedback = LinkedRequests > 0 ? "return x; https://private.test/secret Repository" : "Partial reasoning supports a lower estimate with limited coverage." } } };
        }
    }
    [Fact]
    public async Task Linked_transfer_recovers_lost_reply_without_another_assessment_or_Work_send()
    {
        using var h = new Harness();
        var session = await h.Generate(await h.Service.Preview(h.Fixture.RepositoryRoot, default));
        session = h.Service.Answers(session, session.Revision, session.Questions.ToDictionary(q => q.Id, _ => "The filter is applied before the page boundary."), false);
        session = await h.Service.Grade(session, default);
        var reports = new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        await reports.Generate(session, default);
        var work = new ReportPresentation("Filtering change", "Added filtering before pagination.");
        reports.Update(session, 1, work, new("Private summary", session.Questions[0].Answer + " https://private.test/secret return x;"));
        h.Network.ModelOnly = true;
        Assert.Equal("work_report_sign_in_again_required", (await Assert.ThrowsAsync<AgentException>(
            () => reports.PrepareLinkedKnowledge(session, 2, default))).Code);
        h.Network.ModelOnly = false;
        var preview = JsonSerializer.SerializeToElement(await reports.PrepareLinkedKnowledge(session, 2, default), ReportCardContract.Json);
        var digest = preview.GetProperty("privateDigest").GetString()!;
        Assert.True(preview.GetProperty("linkedPreview").GetBoolean());
        Assert.Equal(.7, preview.GetProperty("privateReport").GetProperty("concepts")[0].GetProperty("newValue").GetDouble());
        Assert.Equal("report_preview_changed", (await Assert.ThrowsAsync<AgentException>(
            () => reports.SendLinkedKnowledge(session, 2, "stale", default))).Code);
        Assert.Equal(0, h.Network.PrivateSubmissions);
        var beforeSend = h.Network.Calls;
        h.Network.ModelOnly = true;
        Assert.Equal("work_report_sign_in_again_required", (await Assert.ThrowsAsync<AgentException>(
            () => reports.SendLinkedKnowledge(session, 2, digest, default))).Code);
        h.Network.ModelOnly = false;
        Assert.Null(h.Network.SentPrivate);
        h.Network.LosePrivateReceipt = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => reports.SendLinkedKnowledge(session, 2, digest, default));
        var calls = h.Network.Calls;
        var resumed = new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        var receipt = JsonSerializer.SerializeToElement(await resumed.SendLinkedKnowledge(session, 2, digest, default), ReportCardContract.Json);
        Assert.Equal("Pending", receipt.GetProperty("privateReceipt").GetProperty("state").GetString());
        await resumed.SendLinkedKnowledge(session, 2, digest, default);
        Assert.Equal(calls, h.Network.Calls);
        Assert.Equal(beforeSend, calls);
        Assert.Equal(3, h.Network.LinkedRequests);
        Assert.Equal(digest, WorkKnowledgeContract.Digest(h.Network.SentPrivate!));
        Assert.Equal(1, h.Network.PrivateSubmissions);
        Assert.Null(h.Network.SentWork);
        var payload = JsonSerializer.Serialize(h.Network.SentPrivate, WorkKnowledgeContract.Json);
        foreach (var excluded in new[] { session.Questions[0].Answer, session.Questions[0].Prompt, "Repository", "company/model", "https://", "+after", "return x;", "Private summary", "Applied filtering" })
            Assert.DoesNotContain(excluded, payload);
    }
    [Fact]
    public async Task Final_reports_use_company_model_scoped_private_evidence_and_independent_recoverable_transfers()
    {
        using var h = new Harness(); var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var session = await h.Generate(p);
        session = h.Service.Answers(session, session.Revision, session.Questions.ToDictionary(q => q.Id, _ => "The filter is applied before the page boundary."), true);
        session = await h.Service.Grade(session, default);
        Assert.Null(session.CompletedAt);
        Assert.Equal(8, session.Questions.Length);
        session = h.Service.Answers(session, session.Revision, session.Questions.ToDictionary(q => q.Id, q => q.Feedback.Length > 0 ? q.Answer : "The changed boundary excludes different records."), false);
        session = await h.Service.Grade(session, default);
        var reports = new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        await reports.Generate(session, default);
        reports.Update(session, 1, new("Filtering change", "Added filtering before pagination."), new("Project detail", "Generic technical summary."));
        var preview = JsonSerializer.SerializeToElement(await reports.Preview(session, "Work", default), ReportCardContract.Json);
        var digest = preview.GetProperty("digest").GetString()!;
        Assert.DoesNotContain("codeReference", preview.GetRawText()); Assert.DoesNotContain("experienceUpdates", preview.GetRawText());
        h.Network.LoseWorkReceipt = true;
        var queuedResult = JsonSerializer.SerializeToElement(await reports.Send(session, "Work", digest, default), ReportCardContract.Json);
        Assert.Equal("Waiting", queuedResult.GetProperty("delivery").GetProperty("state").GetString());
        await reports.Send(session, "Work", digest, default);
        var workDigest = ReportCardContract.Digest(h.Network.SentWork!);
        Assert.Equal("private_feedback_contains_work_context", (await Assert.ThrowsAsync<AgentException>(() => reports.AssessKnowledge(session, false, default))).Code);
        reports.Update(session, 2, new("Filtering change", "Added filtering before pagination."), new("Filtering change", "Added filtering before pagination."));
        var initialRequest = JsonSerializer.SerializeToElement(await reports.ConnectKnowledge(session, default), ReportCardContract.Json);
        h.Network.AuthorizationState = "Expired";
        var expired = JsonSerializer.SerializeToElement(await reports.PollKnowledge(session, default), ReportCardContract.Json);
        Assert.True(expired.GetProperty("authorizationExpiresAt").GetDateTimeOffset() <= DateTimeOffset.UtcNow);
        var renewed = JsonSerializer.SerializeToElement(await reports.ConnectKnowledge(session, default), ReportCardContract.Json);
        Assert.NotEqual(initialRequest.GetProperty("authorizationUrl").GetString(), renewed.GetProperty("authorizationUrl").GetString());
        h.Network.AuthorizationState = "Pending";
        var pending = JsonSerializer.SerializeToElement(await reports.PollKnowledge(session, default), ReportCardContract.Json);
        Assert.False(pending.GetProperty("authorized").GetBoolean());
        h.Network.AuthorizationState = "Approved";
        var approved = JsonSerializer.SerializeToElement(await reports.PollKnowledge(session, default), ReportCardContract.Json);
        Assert.True(approved.GetProperty("authorized").GetBoolean());
        Assert.Equal(workDigest, ReportCardContract.Digest(h.Network.SentWork!));
        await reports.AssessKnowledge(session, false, default);
        var privateView = JsonSerializer.SerializeToElement(reports.View(session), ReportCardContract.Json);
        var privateDigest = privateView.GetProperty("privateDigest").GetString()!;
        await reports.SubmitKnowledge(session, privateDigest, default);
        Assert.Equal(.7, h.Network.SentPrivate!.Concepts[0].NewValue);
        Assert.Equal("AssistanceUsed", h.Network.SentPrivate.Concepts[0].Assistance);
        Assert.Equal(workDigest, ReportCardContract.Digest(h.Network.SentWork!));
        Assert.DoesNotContain("questions", JsonSerializer.Serialize(h.Network.SentPrivate, WorkKnowledgeContract.Json));
        h.Fixture.Write("src/a.txt", "changed stage\n"); h.Fixture.Run("add", "src/a.txt");
        var retained = JsonSerializer.SerializeToElement(await reports.Preview(session, "Work", default), ReportCardContract.Json);
        Assert.Equal(workDigest, retained.GetProperty("digest").GetString());
        Assert.Equal("stage_changed_preview_again", (await Assert.ThrowsAsync<AgentException>(() => reports.AssessKnowledge(session, true, default))).Code);
    }
    private static object ReviewResponse(JsonElement data, bool badAnchor = false)
    {
        var line = data.GetProperty("stagedLines").EnumerateArray().First(x => x.GetProperty("text").GetString() == "after");
        var n = line.GetProperty("sourceLine").GetInt32();
        return new { findings = new[] { new { id = "f1", path = badAnchor ? "outside.cs" : "src/a.txt", sourceLine = n,
            severity = "Low", kind = "Clarity", message = "Name needs clarification", reason = "The local name is ambiguous.",
            suggestedAction = "Clarify the name or explain the convention.", confidence = "Medium", limitations = Array.Empty<string>(),
            patch = new { title = "Minor local formatting", edits = new[] { new { path = "src/a.txt", sourceLine = n, before = "after", after = "after " } } } } },
            limitations = new[] { "Not executed" }, contextRequests = Array.Empty<object>() };
    }
    [Fact]
    public async Task Combined_review_checkpoints_findings_and_retries_only_questions()
    {
        using var h = new Harness();
        var analyses = 0;
        h.Network.ReviewResult = data => { analyses++; return ReviewResponse(data); };
        h.Network.QuestionCount = 0;
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(preview.Root, preview.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), preview.Review, default);
        run = await reviews.Run(run.Id, run.Revision, false, default, prepareQuestions: true);
        Assert.Equal("QuestionsFailed", run.Stage);
        Assert.Equal(80, run.Progress);
        Assert.Equal("openrouter_invalid_quiz", run.Error);
        Assert.Null(run.QuizId);
        Assert.Equal("f1", Assert.Single(run.Findings!).Id);
        Assert.Equal(2, h.Network.Calls);
        var failed = run;
        h.Network.QuestionCount = 4;
        reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        run = await reviews.Run(run.Id, run.Revision, false, default, prepareQuestions: true);
        Assert.Equal("Done", run.Stage);
        Assert.Equal(100, run.Progress);
        Assert.Equal(failed.CompletedAt, run.CompletedAt);
        Assert.Null(run.Error);
        Assert.NotNull(run.QuizId);
        Assert.Equal("review_revision_changed", (await Assert.ThrowsAsync<AgentException>(() => reviews.Run(run.Id, failed.Revision, false, default, true))).Code);
        Assert.Equal("resolve_findings_first", (await Assert.ThrowsAsync<AgentException>(() => reviews.Questions(run.Id, default))).Code);
        reviews.Resolve(run.Id, run.Revision, [new("f1", "Left", "Deferred")]);
        Assert.Equal(run.QuizId, (await reviews.Questions(run.Id, default)).Id);
        Assert.Equal(3, h.Network.Calls);
        Assert.Equal(1, analyses);
    }

    [Fact]
    public async Task Combined_review_cancels_only_questions_after_findings_checkpoint()
    {
        using var h = new Harness();
        h.Network.ReviewResult = data => {
            h.Network.Wait = true;
            return ReviewResponse(data);
        };
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(preview.Root, preview.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), preview.Review, default);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var pending = reviews.Run(run.Id, run.Revision, false, cancel.Token, prepareQuestions: true);
        while (h.Network.Calls < 2 && !pending.IsCompleted) await Task.Delay(25, cancel.Token);
        var snapshot = reviews.Get(run.Id);
        Assert.Equal("Questions", snapshot.Stage);
        Assert.Equal("f1", Assert.Single(snapshot.Findings!).Id);
        cancel.Cancel();
        var stopped = await pending;
        Assert.Equal("QuestionsCancelled", stopped.Stage);
        Assert.Null(stopped.QuizId);
        Assert.Equal(snapshot.CompletedAt, stopped.CompletedAt);
        Assert.Equal(2, h.Network.Calls);
    }
    [Fact]
    public async Task Saved_review_resolutions_preserve_questionnaire_and_send_final_projection_without_score_gate()
    {
        using var h = new Harness(); h.Network.ReviewResult = data => ReviewResponse(data);
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(preview.Root, preview.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), preview.Review, default);
        Assert.Equal(0, h.Network.Calls);
        var index = h.Fixture.Run("write-tree"); var file = File.ReadAllText(Path.Combine(preview.Root, "src/a.txt"));
        run = await reviews.Run(run.Id, run.Revision, false, default);
        Assert.Equal("Completed", run.State); Assert.NotNull(run.CompletedAt); Assert.NotNull(Assert.Single(run.Findings!).Patch);
        Assert.Equal(index, h.Fixture.Run("write-tree")); Assert.Equal(file, File.ReadAllText(Path.Combine(preview.Root, "src/a.txt")));
        Assert.Equal("resolve_findings_first", (await Assert.ThrowsAsync<AgentException>(() => reviews.Questions(run.Id, default))).Code);
        run = reviews.Resolve(run.Id, run.Revision, [new("f1", "Disputed", "This is the project convention.")]);
        Assert.Equal("Name needs clarification", Assert.Single(run.Findings!).Message);
        var session = await reviews.Questions(run.Id, default);
        Assert.Equal(4, session.Questions.Length); Assert.Equal(run.Id, session.ReviewRunId); Assert.Equal(run.Binding.Rules.Id, session.Work!.Rules.Id);
        Assert.Equal(session.Id, (await reviews.Questions(run.Id, default)).Id);
        session = h.Service.Answers(session, session.Revision, session.Questions.ToDictionary(q => q.Id, _ => "The saved answer."), false);
        session = await h.Service.Grade(session, default);
        // Simulate a completed low/null-scoring check. Eligibility is completion, not a threshold.
        session = session with { Questions = session.Questions.Select(q => q with { Score = 0 }).ToArray() };
        var reports = new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        await reports.Generate(session, default);
        Assert.Contains("Not executed", h.Network.SummaryInput!.Value.GetProperty("review").GetProperty("limitations").ToString());
        Assert.DoesNotContain("patch", h.Network.SummaryInput.Value.GetRawText());
        var payload = JsonSerializer.SerializeToElement(await reports.Preview(session, "Work", default), ReportCardContract.Json);
        Assert.Equal("Disputed", payload.GetProperty("payload").GetProperty("review").GetProperty("findings")[0].GetProperty("resolution").GetString());
        var digest = payload.GetProperty("digest").GetString()!;
        run = reviews.Get(run.Id);
        run = reviews.Resolve(run.Id, run.Revision, [new("f1", "Left", "Deferred with the current naming convention.")]);
        Assert.Equal("report_preview_changed", (await Assert.ThrowsAsync<AgentException>(() => reports.Send(session, "Work", digest, default))).Code);
        Assert.False(reviews.Get(run.Id).Frozen); Assert.Null(h.Network.SentWork);
        payload = JsonSerializer.SerializeToElement(await reports.Preview(session, "Work", default), ReportCardContract.Json);
        Assert.Equal("Deferred with the current naming convention.", payload.GetProperty("payload").GetProperty("review").GetProperty("findings")[0].GetProperty("explanation").GetString());
        var changedDigest = payload.GetProperty("digest").GetString()!;
        Assert.NotEqual(digest, changedDigest); digest = changedDigest;
        h.Fixture.Write("src/a.txt", "changed before confirmation\n"); h.Fixture.Run("add", "src/a.txt");
        Assert.Equal("stage_changed_preview_again", (await Assert.ThrowsAsync<AgentException>(() => reports.Send(session, "Work", digest, default))).Code);
        Assert.False(reviews.Get(run.Id).Frozen); Assert.Null(h.Network.SentWork);
        h.Fixture.Write("src/a.txt", "after\n"); h.Fixture.Run("add", "src/a.txt");
        h.Network.LoseWorkReceipt = true;
        var queuedResult = JsonSerializer.SerializeToElement(await reports.Send(session, "Work", digest, default), ReportCardContract.Json);
        Assert.Equal("Waiting", queuedResult.GetProperty("delivery").GetProperty("state").GetString());
        Assert.True(reviews.Get(run.Id).Frozen);
        h.Fixture.Write("src/a.txt", "changed after an uncertain send\n"); h.Fixture.Run("add", "src/a.txt");
        var recovered = JsonSerializer.SerializeToElement(await new CodeReportService(h.Fixture.Store, h.Session, h.Service, h.Network).Preview(session, "Work", default), ReportCardContract.Json);
        Assert.Equal(digest, recovered.GetProperty("digest").GetString());
        Assert.Equal(payload.GetProperty("payload").GetRawText(), recovered.GetProperty("payload").GetRawText());
        await reports.Send(session, "Work", digest, default);
        Assert.All(h.Network.SentWork!.Questions, q => Assert.Equal(0, q.Score));
        Assert.Equal("Reviewed", h.Network.SentWork.Mode);
        Assert.DoesNotContain("patch", JsonSerializer.Serialize(h.Network.SentWork, ReportCardContract.Json));
    }
    [Fact]
    public async Task Unavailable_provider_reports_failed_coverage_without_advancing_or_redispatching()
    {
        using var h = new Harness();
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(preview.Root, preview.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), preview.Review, default);
        h.Network.ReviewResult = _ => {
            Assert.Equal(25, reviews.Get(run.Id).Progress);
            throw new WorkModelException("work_model_rate_limited");
        };
        run = await reviews.Run(run.Id, run.Revision, false, default);
        Assert.Equal("Failed", run.State); Assert.Equal("work_model_rate_limited", run.Error);
        Assert.Null(run.CompletedAt); Assert.Equal(1, h.Network.Calls);
        await Assert.ThrowsAsync<AgentException>(() => reviews.RequireReady(run.Id, default));
        Assert.Null(h.Network.SentWork);
    }
    [Theory]
    [InlineData("work_model_connection_refused")]
    [InlineData("work_model_response_timeout")]
    [InlineData("work_model_invalid_output")]
    [InlineData("work_model_empty_output")]
    public async Task No_usable_model_reply_fails_closed_and_preserves_original_binding(string code)
    {
        using var h = new Harness();
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var original = await reviews.Start(preview.Root, preview.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), preview.Review, default);
        h.Network.ReviewResult = _ => throw new WorkModelException(code);
        await Assert.ThrowsAsync<WorkModelException>(() => reviews.Run(original.Id, original.Revision, false, default));
        var failed = reviews.Get(original.Id);
        Assert.Equal("Failed", failed.State); Assert.Equal(code, failed.Error); Assert.Null(failed.CompletedAt); Assert.Null(failed.QuizId);
        Assert.Equal(original.Source.Fingerprint, failed.Source.Fingerprint); Assert.Equal(original.Binding.Repository, failed.Binding.Repository);
        await Assert.ThrowsAsync<AgentException>(() => reviews.RequireReady(failed.Id, default));
        Assert.Equal(1, h.Network.Calls); Assert.Null(h.Network.SentWork);
    }
    [Fact]
    public async Task Invalid_review_is_saved_as_incomplete_and_changed_stage_cannot_continue()
    {
        using var h = new Harness(); h.Network.ReviewResult = data => ReviewResponse(data, true);
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(preview.Root, preview.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), preview.Review, default);
        await Assert.ThrowsAsync<AgentException>(() => reviews.Run(run.Id, run.Revision, false, default));
        run = new CodeReviewService(h.Fixture.Store, h.Session, h.Service).Get(run.Id);
        Assert.Equal("Failed", run.State); Assert.Null(run.CompletedAt); Assert.Equal("review_not_grounded_in_stage", run.Error);
        h.Network.ReviewResult = data => ReviewResponse(data);
        run = await reviews.Run(run.Id, run.Revision, false, default);
        run = reviews.Resolve(run.Id, run.Revision, [new("f1", "Fixed", "")]);
        Assert.Empty(reviews.Projection(run.Id).Findings);
        h.Fixture.Write("src/a.txt", "different staged source\n"); h.Fixture.Run("add", "src/a.txt");
        Assert.Equal("stage_changed_preview_again", (await Assert.ThrowsAsync<AgentException>(() => reviews.Questions(run.Id, default))).Code);
        Assert.NotNull(reviews.Get(run.Id).CompletedAt);
    }
    [Fact]
    public async Task Hotfix_bypasses_both_checks_and_disabled_model_and_recovers_identical_receipt()
    {
        using var h = new Harness(); h.Network.ModelEnabled = false;
        var preview = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var hotfix = new HotfixReportService(h.Fixture.Store, h.Session, h.Service, h.Network);
        var draft = await hotfix.Start(preview.Root, preview.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), preview.Review, default);
        draft = hotfix.Update(draft.Id, draft.Revision, new("Urgent rollback", "Restored the previous processing behavior."));
        var payload = JsonSerializer.SerializeToElement(await hotfix.Preview(draft.Id, default), ReportCardContract.Json);
        var digest = payload.GetProperty("digest").GetString()!;
        Assert.Equal("confirm_unchecked_hotfix", (await Assert.ThrowsAsync<AgentException>(() => hotfix.Send(draft.Id, digest, false, default))).Code);
        h.Network.LoseWorkReceipt = true;
        Assert.Equal("Waiting", (await hotfix.Send(draft.Id, digest, true, default)).Delivery!.State);
        Assert.Throws<AgentException>(() => hotfix.Update(draft.Id, draft.Revision, new("Changed", "Cannot edit an uncertain submission.")));
        h.Fixture.Write("src/a.txt", "new stage after dispatch\n"); h.Fixture.Run("add", "src/a.txt");
        draft = await new HotfixReportService(h.Fixture.Store, h.Session, h.Service, h.Network).Send(draft.Id, digest, true, default);
        Assert.NotNull(draft.Receipt); Assert.Equal(0, h.Network.Calls); Assert.Empty(h.Service.Sessions(preview.Root));
        Assert.Equal("HOTFIX", h.Network.SentWork!.Mode); Assert.Empty(h.Network.SentWork.Questions); Assert.Null(h.Network.SentWork.Review);
        Assert.Equal(default, h.Network.SentWork.CompletedAt);
    }
    [Fact]
    public async Task Denied_context_continues_with_pinned_evidence_and_generates_questions_without_a_manual_step()
    {
        using var h = new Harness(); var calls = 0;
        h.Network.ReviewResult = data => {
            var limited = data.GetProperty("proceedWithAvailableContext").GetBoolean();
            if (++calls == 1)
            {
                Assert.False(limited);
                return new { findings = Array.Empty<object>(), limitations = Array.Empty<string>(), contextRequests = new[] { new { path = "Program.cs", reason = "Need the caller's contract." } } };
            }
            Assert.True(limited);
            Assert.Empty(data.GetProperty("projectReviewRules").GetProperty("context").EnumerateArray());
            return ReviewResponse(data);
        };
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(p.Root, p.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), p.Review, default);
        run = await reviews.Run(run.Id, run.Revision, false, default, prepareQuestions: true);
        Assert.Equal(2, calls); Assert.Equal("Completed", run.State); Assert.Equal("Done", run.Stage);
        Assert.NotNull(run.QuizId); Assert.Equal("f1", Assert.Single(run.Findings!).Id);
        Assert.Empty(run.Binding.Rules.Context);
        Assert.Contains("Program.cs:repository_reading_denied", run.Limitations!);
        Assert.DoesNotContain(run.Limitations!, x => x.EndsWith(":context_pending", StringComparison.Ordinal));
    }
    [Fact]
    public async Task Partial_review_preserves_validated_findings_until_an_explicit_successful_retry_supersedes_them()
    {
        using var h = new Harness(); var requested = false;
        h.Network.ReviewResult = data => {
            if (requested) throw new WorkModelException("work_model_rate_limited");
            requested = true;
            var output = JsonSerializer.SerializeToElement(ReviewResponse(data));
            return new { findings = output.GetProperty("findings"), limitations = new[] { "Context not yet supplied" }, contextRequests = new[] { new { path = "src/missing.txt", reason = "Need the caller's contract." } } };
        };
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(p.Root, p.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), p.Review, default);
        run = await reviews.Run(run.Id, run.Revision, false, default);
        var restarted = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        Assert.Equal("Partial", run.State); Assert.Equal(50, run.Progress); Assert.Null(run.CompletedAt);
        Assert.Equal("f1", Assert.Single(run.Findings!).Id); Assert.Contains("Context not yet supplied", run.Limitations!);
        await Assert.ThrowsAsync<AgentException>(() => restarted.Questions(run.Id, default));
        // A pre-upgrade interruption persisted this same snapshot in NeedsContext.
        h.Fixture.Store.WithLock(() => {
            h.Fixture.Store.WriteDocument("work-code-reviews.protected", new[] { run with { State = "NeedsContext", Error = null } });
            return true;
        });
        h.Network.ReviewResult = data => {
            Assert.True(data.GetProperty("proceedWithAvailableContext").GetBoolean());
            return new { findings = Array.Empty<object>(), limitations = Array.Empty<string>(), contextRequests = Array.Empty<object>() };
        };
        run = await restarted.Run(run.Id, run.Revision, false, default);
        Assert.Contains("src/missing.txt:repository_reading_denied", run.Limitations!);
        Assert.Equal("Completed", run.State); Assert.Equal(100, run.Progress);
        Assert.Empty(run.Findings!); Assert.DoesNotContain("Context not yet supplied", run.Limitations!); Assert.Null(h.Network.SentWork);
    }
    [Fact]
    public async Task Minor_patch_can_span_files_and_resolutions_have_revision_conflicts()
    {
        using var h = new Harness(); h.Fixture.Write("src/b.txt", "another\n"); h.Fixture.Run("add", "src/b.txt");
        h.Network.ReviewResult = data => {
            var lines = data.GetProperty("stagedLines").EnumerateArray().Where(x => x.GetProperty("text").GetString() is "after" or "another").ToArray();
            return new { findings = new[] { new { id = "f1", path = "src/a.txt", sourceLine = lines.First(x => x.GetProperty("path").GetString() == "src/a.txt").GetProperty("sourceLine").GetInt32(), severity = "Low", kind = "Style", message = "Whitespace consistency", reason = "Two lines use inconsistent spacing.", suggestedAction = "Optionally align whitespace.", confidence = "High", limitations = Array.Empty<string>(), patch = new { title = "Minor whitespace", edits = lines.Select(x => new { path = x.GetProperty("path").GetString(), sourceLine = x.GetProperty("sourceLine").GetInt32(), before = x.GetProperty("text").GetString(), after = x.GetProperty("text").GetString() + " " }) } } }, limitations = Array.Empty<string>(), contextRequests = Array.Empty<object>() };
        };
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default); var index = h.Fixture.Run("write-tree");
        var reviews = new CodeReviewService(h.Fixture.Store, h.Session, h.Service);
        var run = await reviews.Start(p.Root, p.Fingerprint, new(h.Network.Project, h.Network.Repository, 1), p.Review, default);
        run = await reviews.Run(run.Id, run.Revision, false, default);
        Assert.Equal(2, Assert.Single(run.Findings!).Patch!.Edits.Select(e => e.Path).Distinct().Count());
        var revision = run.Revision;
        run = reviews.Resolve(run.Id, revision, [new("f1", "Left", "Cosmetic change deferred.")]);
        Assert.Equal("review_revision_changed", Assert.Throws<AgentException>(() => reviews.Resolve(run.Id, revision, [new("f1", "Fixed", "")])).Code);
        Assert.Equal(index, h.Fixture.Run("write-tree"));
        Assert.Equal(4, (await reviews.Questions(run.Id, default)).Questions.Length);
    }
    [Theory]
    [InlineData("valid")]
    [InlineData("missing-edits")]
    [InlineData("null-after")]
    [InlineData("wrong-line-type")]
    public async Task Local_browser_transport_requires_review_before_the_existing_work_questionnaire(string patchCase)
    {
        using var h = new Harness();
        h.Network.ReviewResult = data => {
            var output = JsonSerializer.SerializeToNode(ReviewResponse(data))!;
            var patch = output["findings"]![0]!["patch"]!;
            if (patchCase == "missing-edits") patch.AsObject().Remove("edits");
            if (patchCase == "null-after") patch["edits"]![0]!["after"] = null;
            if (patchCase == "wrong-line-type") patch["edits"]![0]!["sourceLine"] = "not-a-line";
            return output;
        };
        var assets = Path.Combine(h.Fixture.DirectoryRoot, "ui"); Directory.CreateDirectory(assets); File.WriteAllText(Path.Combine(assets, "index.html"), "fixture");
        var personal = new SubmissionService(new SyncStore(h.Fixture.Store, h.Fixture.StateRoot), new Auth());
        await using var host = await Sensei.LocalAgent.Cli.LocalAgentWebHost.Start(h.Fixture.Store, personal,
            h.Fixture.RepositoryRoot, assets, workSubmissions: h.Session, workQuizService: h.Service);
        using var client = new HttpClient { BaseAddress = new Uri(host.Address) }; client.DefaultRequestHeaders.Add("Origin", host.Address);
        var bootstrap = await client.PostAsJsonAsync("/api/v1/bootstrap", new { code = host.LaunchCode });
        client.DefaultRequestHeaders.Add("X-Sensei-Session", (await bootstrap.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        async Task<JsonElement> Operation(string method, object input)
        {
            var id = Guid.NewGuid(); (await client.PostAsJsonAsync("/api/v1/operations", new { id, method, @params = input })).EnsureSuccessStatusCode();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (true)
            {
                using var response = await client.GetAsync("/api/v1/operations/" + id, deadline.Token);
                if (!response.IsSuccessStatusCode)
                {
                    var code = response.StatusCode == HttpStatusCode.BadRequest
                        ? (await response.Content.ReadFromJsonAsync<JsonElement>(deadline.Token)).GetProperty("error").GetString()
                        : null;
                    // Polling reads the current account under the same state lock as the running review.
                    // Retry only a busy read, never the operation or an authorization failure.
                    if (code == "state_busy")
                    {
                        await Task.Delay(100, deadline.Token);
                        continue;
                    }
                    Assert.Fail($"Polling {method} returned HTTP {(int)response.StatusCode}; error: {code ?? "none"}");
                }
                var job = await response.Content.ReadFromJsonAsync<JsonElement>(deadline.Token);
                if (job.GetProperty("state").GetString() != "running") return job;
                await Task.Delay(50, deadline.Token);
            }
        }
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        var input = new { root = p.Root, fingerprint = p.Fingerprint, selection = new WorkQuizSelection(h.Network.Project, h.Network.Repository, 1), review = p.Review };
        Assert.Equal("complete_review_first", (await Operation("work.quiz.generate", input)).GetProperty("error").GetString());
        var prepared = (await Operation("work.review.start", input)).GetProperty("result").Deserialize<CodeReviewRun>(AgentJson.Options)!;
        var completed = (await Operation("work.review.run", new { prepared.Id, prepared.Revision, prepareQuestions = patchCase == "valid" })).GetProperty("result").Deserialize<CodeReviewRun>(AgentJson.Options)!;
        Assert.Equal("Completed", completed.State);
        var finding = Assert.Single(completed.Findings!);
        Assert.Equal("f1", finding.Id);
        Assert.Equal(patchCase == "valid", finding.Patch is not null);
        if (patchCase == "valid")
        {
            Assert.NotNull(completed.QuizId);
            var hidden = await client.PostAsJsonAsync("/api/v1/query", new { method = "work.quiz.list", @params = new { root = p.Root } });
            Assert.Equal(0, (await hidden.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
            var rejected = await client.PostAsJsonAsync("/api/v1/query", new { method = "work.quiz.get", @params = new { id = completed.QuizId } });
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        var resolved = await Operation("work.review.resolve", new { completed.Id, completed.Revision, resolutions = new[] { new FindingResolution("f1", "Disputed", "The convention is intentional.") } });
        Assert.Equal("completed", resolved.GetProperty("state").GetString());
        var saved = resolved.GetProperty("result").Deserialize<CodeReviewRun>(AgentJson.Options)!;
        // The browser sends the revision *after* saving dispositions. Older callers only sent an id.
        object request = patchCase == "valid" ? new { saved.Id, saved.Revision } : new { saved.Id };
        var opened = await Operation("work.review.questions", request);
        Assert.False(opened.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String, error.ToString());
        var questions = opened.GetProperty("result");
        if (patchCase == "valid")
        {
            Assert.Equal(completed.QuizId, questions.GetProperty("id").GetGuid());
            Assert.Equal(2, h.Network.Calls);
            var draft = await Operation("work.quiz.answers", new {
                id = completed.QuizId, revision = questions.GetProperty("revision").GetInt32(),
                answers = questions.GetProperty("questions").EnumerateArray().ToDictionary(
                    q => q.GetProperty("id").GetString()!, _ => "Saved draft"), assisted = false
            });
            Assert.Equal("completed", draft.GetProperty("state").GetString());
            foreach (var repeat in new object[] { new { completed.Id, completed.Revision }, new { completed.Id } })
            {
                var reopened = (await Operation("work.review.questions", repeat)).GetProperty("result");
                Assert.Equal(completed.QuizId, reopened.GetProperty("id").GetGuid());
                Assert.Equal("Saved draft", reopened.GetProperty("questions")[0].GetProperty("answer").GetString());
            }
            Assert.Equal(2, h.Network.Calls);
        }
        Assert.Equal(4, questions.GetProperty("questions").GetArrayLength());
        Assert.Equal(completed.Id, questions.GetProperty("reviewRunId").GetGuid());
        var listed = await client.PostAsJsonAsync("/api/v1/query", new { method = "work.review.list", @params = new { root = p.Root } });
        Assert.Equal(1, (await listed.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
        h.Store.Connection(h.Connection with { OwnerId = Guid.NewGuid() });
        var denied = await client.PostAsJsonAsync("/api/v1/query", new { method = "work.review.get", @params = new { completed.Id } });
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
    }
    private sealed class Harness : IDisposable
    {
        public readonly AgentFixture Fixture = new();
        public readonly Connection Connection = new("https://sensei.test/", Guid.NewGuid(), "Worker", "fixture-access", "fixture-refresh", DateTimeOffset.UtcNow.AddHours(1), false, true, Guid.NewGuid());
        public readonly SyncStore Store;
        public readonly SubmissionService Session;
        public readonly Network Network;
        public readonly CodeQuizService Service;
        public Harness()
        {
            Fixture.Run("remote", "add", "origin", "git@gitlab.com:company/repository.git");
            Fixture.Write("src/a.txt", "after\n"); Fixture.Run("add", "src/a.txt");
            Store = new(Fixture.Store, Fixture.StateRoot, true); Store.Connection(Connection);
            Session = new(Store, new Auth()); Network = new(Connection);
            Service = new(Fixture.Store, Session, work: new(Fixture.Store, Session, new(Network)));
        }
        public Task<CodeQuizSession> Generate(StagePreview p) => Service.Generate(Fixture.RepositoryRoot, p.Fingerprint, default, new(Network.Project, Network.Repository, Network.Revision));
        public void Dispose() { Network.Dispose(); Fixture.Dispose(); }
    }
    [Fact]
    public async Task Work_code_is_graded_with_company_rules_and_saved_separately_without_personal_assessment_or_import()
    {
        using var h = new Harness(); var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        Assert.Single(p.WorkTargets!); Assert.Equal(0, h.Network.Calls);
        var quiz = await h.Generate(p); Assert.Equal(4, quiz.Questions.Length); Assert.NotNull(quiz.Work);
        Assert.Equal(p.SourceText, quiz.SourcePreview!.SourceText);
        Assert.DoesNotContain(Network.Secret, JsonSerializer.Serialize(CodeQuizService.View(quiz)));
        quiz = h.Service.Answers(quiz, quiz.Revision, quiz.Questions.ToDictionary(x => x.Id, _ => "Filter before pagination"), false);
        h.Fixture.Write("src/a.txt", "changed after generation\n"); h.Fixture.Run("add", "src/a.txt");
        quiz = await h.Service.Grade(quiz, default); Assert.NotNull(quiz.CompletedAt); Assert.Null(quiz.ExperienceUpdates); Assert.Null(quiz.AssessmentEpoch);
        Assert.Equal(2, h.Network.Calls);
        Assert.Equal("work_result_local_only", (await Assert.ThrowsAsync<AgentException>(() => h.Service.Sync(quiz, default))).Code);
        Assert.Empty(new CodeQuizService(h.Fixture.Store, h.Session).Sessions(h.Fixture.RepositoryRoot));
        Assert.Equal(quiz.Id, h.Service.Get(quiz.Id, [h.Fixture.RepositoryRoot]).Id);
    }
    [Fact]
    public async Task Changed_model_or_revoked_access_prevents_source_dispatch()
    {
        using var h = new Harness(); var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        h.Network.Revision = 2;
        await Assert.ThrowsAsync<WorkModelException>(() => h.Service.Generate(h.Fixture.RepositoryRoot, p.Fingerprint, default, new(h.Network.Project, h.Network.Repository, 1)));
        h.Network.Denied = true; await Assert.ThrowsAsync<WorkModelException>(() => h.Generate(p));
        Assert.Equal(0, h.Network.Calls);
    }
    [Fact]
    public async Task Logout_cancels_work_generation_and_does_not_save_a_result()
    {
        using var h = new Harness(); var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        h.Network.Wait = true; var running = h.Generate(p); await h.Network.Started.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await h.Session.Logout(default); await Assert.ThrowsAsync<WorkModelException>(() => running.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(h.Service.Sessions(h.Fixture.RepositoryRoot));
    }
    [Theory]
    [InlineData("git@gitlab.com:company/repository.git", "gitlab.com/company/repository")]
    [InlineData("https://gitlab.com/company/repository.git", "gitlab.com/company/repository")]
    [InlineData("https://secret@gitlab.com/company/repository", null)]
    [InlineData("https://gitlab.com/company/../repository", null)]
    [InlineData("https://gitlab.com/company/repository?token=secret", null)]
    public void Repository_matching_is_exact_and_credential_free(string remote, string? expected) => Assert.Equal(expected, WorkQuizAdapter.RemoteIdentity(remote));

    [Fact]
    public async Task Fork_upstream_aliases_and_multiple_product_repositories_remain_explicit_choices()
    {
        using var h = new Harness();
        var choice = h.Network.Choice;
        var second = choice with { RepositoryId = Guid.NewGuid(), Name = "API", Remote = "https://gitlab.com/company/api" };
        h.Network.Choices = [choice, second, choice with { OrganizationId = Guid.NewGuid(), RepositoryId = Guid.NewGuid() }];
        h.Fixture.Run("remote", "set-url", "origin", "https://gitlab.com/fork/repository");
        h.Fixture.Run("remote", "add", "upstream", choice.Remote);
        h.Fixture.Run("remote", "add", "alias", "ssh://git@gitlab.com/company/repository.git");
        h.Fixture.Run("remote", "add", "api", second.Remote);
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        Assert.Equal(2, p.WorkTargets!.Length);
        Assert.All(p.WorkTargets, x => Assert.Equal(choice.ProjectId, x.Repository.ProjectId));
        Assert.Equal(["alias", "upstream"], p.WorkTargets.Single(x => x.Repository.RepositoryId == choice.RepositoryId).MatchedRemotes!);
        Assert.DoesNotContain(p.WorkTargets, x => x.MatchedRemotes!.Contains("origin"));
        Assert.Equal("work_repository_selection_required", (await Assert.ThrowsAsync<AgentException>(() => h.Service.Generate(h.Fixture.RepositoryRoot, p.Fingerprint, default))).Code);
        Assert.Equal(0, h.Network.Calls);
    }

    [Fact]
    public async Task Unknown_remote_and_backend_failure_never_reuse_a_successful_match()
    {
        using var h = new Harness();
        var p = await h.Service.Preview(h.Fixture.RepositoryRoot, default);
        Assert.Single(p.WorkTargets!);
        h.Network.BackendFailure = HttpStatusCode.ServiceUnavailable;
        await Assert.ThrowsAsync<WorkModelException>(() => h.Service.Preview(h.Fixture.RepositoryRoot, default));
        await Assert.ThrowsAsync<WorkModelException>(() => h.Generate(p));
        h.Network.BackendFailure = null;
        h.Fixture.Run("remote", "set-url", "origin", "https://other.test/company/repository.git");
        Assert.Empty((await h.Service.Preview(h.Fixture.RepositoryRoot, default)).WorkTargets!);
        Assert.Equal("work_repository_remote_mismatch", (await Assert.ThrowsAsync<AgentException>(() => h.Generate(p))).Code);
        Assert.Equal(0, h.Network.Calls);
        Assert.Empty(h.Service.Sessions(h.Fixture.RepositoryRoot));
    }
}
