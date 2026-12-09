using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Sensei.Mobile.Core;
using Sensei.Mobile.Core.Contracts;

namespace Sensei.Mobile.Tests;

public sealed class RecoveryTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "sensei-mobile-" + Guid.NewGuid() + ".sqlite");
    [Theory]
    [InlineData(1, null, "Objective check · Correct")]
    [InlineData(0, null, "Objective check · Not correct yet")]
    [InlineData(null, "Partly", "Self review · Partly")]
    public void Binary_objective_results_and_self_review_have_distinct_labels(int? score, string? rating, string label)
        => Assert.Equal(label, LearningPresentation.ResultLabel(new Feedback { Score = score, SelfReview = rating }));
    public void Dispose() { foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    [Fact]
    public void Restart_preserves_draft_and_exact_pending_operation_and_isolates_accounts()
    {
        var store = new LocalWorkStore(path); var owner = Guid.NewGuid(); var session = Guid.NewGuid(); var item = Guid.NewGuid();
        var draft = new LocalDraft(owner, session, item, new Answer { Selected = ["a"] }, "First reasoning", false);
        var request = new PendingRequest(Guid.NewGuid(), owner, session, "learning/sessions/" + session, "POST", "{\"operationId\":\"same\"}", "7");
        var durable = store.Begin(request, draft);
        var reopened = new LocalWorkStore(path);
        Assert.Equal("First reasoning", reopened.Read(owner, session, item)!.Note);
        Assert.Equal(durable, Assert.Single(reopened.Pending(owner)));
        Assert.Null(reopened.Read(Guid.NewGuid(), session, item)); Assert.Empty(reopened.Pending(Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => reopened.Begin(request with { Id = Guid.NewGuid() }));
    }
    [Fact]
    public void Late_acknowledgement_cannot_mark_a_newer_device_edit_saved()
    {
        var store = new LocalWorkStore(path); var owner = Guid.NewGuid(); var session = Guid.NewGuid(); var item = Guid.NewGuid();
        var first = new LocalDraft(owner, session, item, null, "First", false);
        var request = store.Begin(new(Guid.NewGuid(), owner, session, "learning/sessions", "PUT", "{}", "3"), first);
        store.Save(first with { Note = "Newer unsent edit" }); store.Complete(request);
        Assert.Empty(store.Pending(owner)); Assert.False(store.Read(owner, session, item)!.ServerSaved);
        Assert.Equal("Newer unsent edit", store.Read(owner, session, item)!.Note);
    }
    [Fact]
    public void Conflict_resolution_preserves_the_answer_and_does_not_discard_uncertain_requests()
    {
        var store = new LocalWorkStore(path); var owner = Guid.NewGuid(); var session = Guid.NewGuid(); var item = Guid.NewGuid();
        var draft = new LocalDraft(owner, session, item, null, "Private draft", false);
        var request = store.Begin(new(Guid.NewGuid(), owner, session, "learning/sessions", "PUT", "{}", "3"), draft);
        Assert.Throws<InvalidOperationException>(() => store.ResolveConflict(request));
        store.Conflict(request); store.ResolveConflict(Assert.Single(store.Pending(owner)));
        Assert.Empty(store.Pending(owner)); Assert.Equal("Private draft", store.Read(owner, session, item)!.Note); Assert.False(store.Read(owner, session, item)!.ServerSaved);
    }
    [Fact]
    public async Task Lost_response_retries_the_same_payload_and_ETag_without_duplicate_operations()
    {
        var owner = Guid.NewGuid(); var calls = new List<(string? Body, string? Version)>(); var loseResponse = true;
        using var http = new HttpClient(new Handler(async request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/auth/me")) return Profile(owner);
            calls.Add((await request.Content!.ReadAsStringAsync(), request.Headers.IfMatch.Single().Tag));
            if (loseResponse) { loseResponse = false; throw new HttpRequestException("Response lost after commit"); }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new MutationResource { Replayed = true, Session = new SessionResource { Id = Guid.NewGuid(), VersionToken = "5" } }, options: MobileJson.Options) };
        })) { BaseAddress = new Uri("https://sensei.test") };
        var manager = Manager(http, owner); await manager.Restore(); var api = new LearningApi(http, manager); var store = new LocalWorkStore(path); var service = new DurableLearning(api, store);
        var session = Guid.NewGuid();
        await Assert.ThrowsAsync<HttpRequestException>(() => service.Execute(session, "/" + session + "/pause", "4", new OperationRequest { OperationId = Guid.NewGuid() }));
        var pending = Assert.Single(store.Pending(owner)); var result = await service.Retry(pending);
        Assert.True(result.Replayed); Assert.Equal(calls[0], calls[1]); Assert.Empty(store.Pending(owner));
    }
    [Fact]
    public async Task Account_switch_does_not_submit_another_owners_pending_work()
    {
        var owner = Guid.NewGuid(); using var http = new HttpClient(new Handler(_ => Task.FromResult(Profile(owner)))) { BaseAddress = new Uri("https://sensei.test") };
        var manager = Manager(http, owner); await manager.Restore();
        var service = new DurableLearning(new LearningApi(http, manager), new LocalWorkStore(path));
        await Assert.ThrowsAsync<AccountChangedException>(() => service.Retry(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "learning/sessions", "POST", "{}", null)));
    }
    [Fact]
    public async Task Reading_material_uses_generated_metadata_and_keeps_a_retryable_activity_receipt()
    {
        var owner = Guid.NewGuid(); var material = Guid.NewGuid(); var fail = true; var operationIds = new List<Guid>();
        using var http = new HttpClient(new Handler(async request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/auth/me")) return Profile(owner);
            if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK) { Content = JsonContent.Create(new MaterialResource { Id = material, Blocks = [new ContentBlock { Kind = "paragraph", Text = "Reading survives an activity save failure." }] }, options: MobileJson.Options) };
            var body = JsonSerializer.Deserialize<MaterialViewRequest>(await request.Content!.ReadAsStringAsync(), MobileJson.Options)!;
            operationIds.Add(body.OperationId);
            if (fail) { fail = false; throw new HttpRequestException("Reading activity response lost"); }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new ActivityReceipt { OperationId = body.OperationId, MaterialVersionId = material, Replayed = true }, options: MobileJson.Options) };
        })) { BaseAddress = new Uri("https://sensei.test") };
        var manager = Manager(http, owner); await manager.Restore();
        var api = new LearningApi(http, manager); var store = new LocalWorkStore(path);
        var vm = new WorkspaceViewModel(api, new DurableLearning(api, store), store, manager);
        await vm.ReadMaterial(material);
        Assert.Equal(material, vm.Material!.Id); Assert.Single(store.Pending(owner));
        await vm.RetryPending();
        Assert.Empty(store.Pending(owner)); Assert.Equal(operationIds[0], operationIds[1]);
    }

    [Fact]
    public async Task Repeating_the_same_native_editor_value_does_not_dirty_a_confirmed_draft()
    {
        var owner = Guid.NewGuid(); var session = Guid.NewGuid(); var item = Guid.NewGuid();
        using var http = new HttpClient(new Handler(_ => Task.FromResult(Profile(owner)))) { BaseAddress = new Uri("https://sensei.test") };
        var manager = Manager(http, owner); await manager.Restore();
        var api = new LearningApi(http, manager); var store = new LocalWorkStore(path);
        var answer = new Answer { Selected = ["a"] };
        store.Save(new(owner, session, item, answer, "Confirmed note", true));
        var vm = new WorkspaceViewModel(api, new DurableLearning(api, store), store, manager)
        { CurrentSession = new() { Id = session, Position = 0, Items = [new ItemPresentation { Id = item, Position = 0 }] } };
        vm.Edit(new Answer { Selected = ["a"], Pairs = new() }, "Confirmed note");
        Assert.True(store.Read(owner, session, item)!.ServerSaved);
    }

    [Fact]
    public async Task Concurrent_expired_requests_share_one_rotating_refresh_and_persist_it()
    {
        var owner = Guid.NewGuid(); var auth = new Authentication(); var store = new CredentialStore(new("old", "old-refresh", DateTimeOffset.UtcNow.AddMinutes(-1), owner));
        using var http = new HttpClient(new Handler(_ => Task.FromResult(Profile(owner)))) { BaseAddress = new Uri("https://sensei.test") };
        var manager = new SessionManager(store, auth, http); await manager.Restore();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => manager.AccessToken(owner, CancellationToken.None)));
        Assert.Equal(1, auth.RefreshCount); Assert.Equal("rotated", store.Value!.RefreshToken);
    }
    [Fact]
    public void Six_exercise_contracts_preserve_structured_answers_and_nullable_outcomes()
    {
        foreach (var type in Enum.GetValues<ExerciseType>())
        {
            var source = new ItemPresentation { Type = type, Outcome = null, Draft = new Draft { Answer = new Answer { Selected = ["a", "b"], Pairs = new() { ["left"] = "right" }, NoIssue = false } } };
            var result = JsonSerializer.Deserialize<ItemPresentation>(JsonSerializer.Serialize(source, MobileJson.Options), MobileJson.Options)!;
            Assert.Equal(type, result.Type); Assert.Null(result.Outcome); Assert.Equal("right", result.Draft.Answer!.Pairs!["left"]);
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Batch_recovery_preserves_conflicted_draft_without_blocking_another_session(bool alreadyConflicted)
    {
        var owner = Guid.NewGuid(); var first = Guid.NewGuid(); var second = Guid.NewGuid(); var item = Guid.NewGuid();
        var calls = new List<Guid>();
        using var http = new HttpClient(new Handler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/auth/me")) return Task.FromResult(Profile(owner));
            var id = Guid.Parse(path.Split('/')[^1]); calls.Add(id);
            return Task.FromResult(id == first
                ? new HttpResponseMessage(HttpStatusCode.PreconditionFailed) { Content = JsonContent.Create(new { title = "Version changed" }) }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new MutationResource { Session = new SessionResource { Id = second } }, options: MobileJson.Options) });
        })) { BaseAddress = new Uri("https://sensei.test") };
        var manager = Manager(http, owner); await manager.Restore(); var api = new LearningApi(http, manager);
        var store = new LocalWorkStore(path);
        PendingRequest Enqueue(Guid id, string note) => store.Begin(new(Guid.NewGuid(), owner, id, $"learning/sessions/{id}", "PUT", "{}", "1"), new(owner, id, item, null, note, false));
        var conflict = Enqueue(first, "Original reasoning");
        if (alreadyConflicted) store.Conflict(conflict);
        Enqueue(second, "Independent reasoning");
        var vm = new WorkspaceViewModel(api, new DurableLearning(api, store), store, manager) { CurrentSession = new SessionResource { Id = first } };
        await vm.RetryPending();
        Assert.Equal(alreadyConflicted ? new[] { second } : new[] { first, second }, calls);
        var remaining = Assert.Single(store.Pending(owner)); Assert.Equal(conflict.Id, remaining.Id); Assert.Equal("conflict", remaining.State);
        Assert.Equal("Original reasoning", store.Read(owner, first, item)!.Note); Assert.False(store.Read(owner, first, item)!.ServerSaved);
        Assert.True(store.Read(owner, second, item)!.ServerSaved); Assert.Equal(first, vm.CurrentSession!.Id);
        Assert.Contains("needing review: 1", vm.Message);
        calls.Clear(); await vm.RetryPending(); Assert.Empty(calls); // Do not replay the blocked session on later retries.
    }

    private static SessionManager Manager(HttpClient http, Guid owner) => new(new CredentialStore(new("token", "refresh", DateTimeOffset.UtcNow.AddHours(1), owner)), new Authentication(), http);
    private static HttpResponseMessage Profile(Guid owner) => new(HttpStatusCode.OK) { Content = JsonContent.Create(new AccountSession { Id = owner, Email = "learner@example.test" }, options: MobileJson.Options) };
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request); }
    private sealed class CredentialStore(Credentials? value) : ICredentialStore
    {
        public Credentials? Value = value;
        public Task<Credentials?> Read() => Task.FromResult(Value);
        public Task Write(Credentials credentials) { Value = credentials; return Task.CompletedTask; }
        public void Clear() => Value = null;
    }
    private sealed class Authentication : IBrowserAuthentication
    {
        public int RefreshCount;
        public Task<Credentials> SignIn(CancellationToken ct) => throw new NotSupportedException();
        public Task Revoke(Credentials credentials, CancellationToken ct) => Task.CompletedTask;
        public Task<Credentials> Refresh(Credentials credentials, CancellationToken ct) { RefreshCount++; return Task.FromResult(credentials with { AccessToken = "new-token", RefreshToken = "rotated", ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5) }); }
    }
}
