using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed class WorkQuizTests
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
        public int Revision = 1, Calls;
        public bool Denied, Wait;
        public HttpStatusCode? BackendFailure;
        public WorkRepositoryChoice[]? Choices;
        public TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public const string Secret = "company-key-not-for-local-history";
        public WorkRepositoryChoice Choice => new(connection.OrganizationId!.Value, Project, "Project", Repository, "Repository", "https://gitlab.com/company/repository.git");
        public WorkModelMetadata Metadata => new(connection.OrganizationId!.Value, Project, Repository, "https://model.test/chat", "company/model", Revision, true);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            object output;
            if (request.RequestUri!.Host == "sensei.test")
            {
                Assert.Equal(connection.AccessToken, request.Headers.Authorization?.Parameter);
                if (Denied) return new(HttpStatusCode.Forbidden);
                if (BackendFailure is { } failure) return new(failure);
                var choice = Choices?.FirstOrDefault(x => request.RequestUri.AbsolutePath.Contains(x.RepositoryId.ToString(), StringComparison.Ordinal)) ?? Choice;
                if (request.RequestUri.AbsolutePath.EndsWith("/repositories")) output = Choices ?? [Choice];
                else if (request.RequestUri.AbsolutePath.EndsWith("/quiz-context")) output = new WorkQuizContext(choice,
                    new(1, choice.OrganizationId, choice.ProjectId, 1, ReviewRulesSettings.Empty with { Instruction = "PINNED_PROJECT_RULE" }, null, null),
                    [new(Concept, "Filtering")], Metadata with { ProjectId = choice.ProjectId, RepositoryId = choice.RepositoryId }, DateTimeOffset.UtcNow.AddMinutes(5));
                else
                {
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
                object result = instruction.StartsWith("Assess")
                    ? new { results = Enumerable.Range(1, 4).Select(i => new { id = i.ToString(), score = .75, feedback = "Correct filter reasoning." }) }
                    : new { title = "Company filter", questions = Enumerable.Range(1, 4).Select(i => new { id = i.ToString(), conceptId = Concept, prompt = "Explain the filter", codeLine = data.RootElement.GetProperty("stagedLines").EnumerateArray().First(x => x.GetProperty("text").GetString() == "+after").GetProperty("id").GetInt32(), rubric = "It filters before pagination." }) };
                output = new { choices = new[] { new { message = new { content = JsonSerializer.Serialize(result) }, finish_reason = "stop" } } };
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(output) };
        }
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
