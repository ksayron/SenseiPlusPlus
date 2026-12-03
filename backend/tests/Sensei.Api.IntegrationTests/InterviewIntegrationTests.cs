using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Interviews.Application;
using Sensei.Modules.Interviews.Domain;
using Sensei.Modules.Interviews.Infrastructure;
using System.Buffers.Binary;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class InterviewIntegrationTests(PostgreSqlFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.Parse("2026-11-28T14:00:00Z"); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Model : IInterviewIntelligence
    {
        public bool Fail;
        public Task<QuestionAssessment> AssessAsync(string language, string level, InterviewQuestion q, CancellationToken ct) => Fail
            ? Task.FromException<QuestionAssessment>(new InterviewModelUnavailableException())
            : Task.FromResult(new QuestionAssessment(3, language == "ru" ? "Проверенный тестовый ответ." : "Reviewed fixture answer.", q.Answer, "Review the question criteria.", "", "integration-fixture"));
    }
    private sealed class Harness : IAsyncDisposable
    {
        public readonly Clock Clock = new(); public readonly Model Model = new();
        public readonly Speech Speech = new();
        public readonly WebApplicationFactory<Program> Factory;
        public Harness(PostgreSqlFixture fixture)
        {
            Factory = fixture.CreateFactory().WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            {
                foreach (var descriptor in s.Where(d => d.ImplementationType?.Name == "InterviewWorker").ToArray()) s.Remove(descriptor);
                s.AddSingleton<TimeProvider>(Clock); s.AddSingleton<IInterviewIntelligence>(Model);
                s.AddSingleton<ISpeechTranscriber>(Speech);
            }));
        }
        public async Task<HttpClient> Owner()
        {
            await using var scope = Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var user = UserAccount.Create($"interview-{Guid.NewGuid():N}@example.test", "Interview candidate", "en", "en", "UTC", Clock.Now);
            db.Add(user); await db.CommitAsync(default);
            var client = Factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Owner-Id", user.Id.ToString()); return client;
        }
        public HttpClient Anonymous() { var client = Factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Owner-Id", "invalid"); return client; }
        public async Task Process(Guid id) { await using var scope = Factory.Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<InterviewProcessor>().ProcessOneAsync(default, id); }
        public async Task<T> Db<T>(Func<SenseiDbContext, Task<T>> query) { await using var scope = Factory.Services.CreateAsyncScope(); return await query(scope.ServiceProvider.GetRequiredService<SenseiDbContext>()); }
        public ValueTask DisposeAsync() => Factory.DisposeAsync();
    }
    private sealed class Speech : ISpeechTranscriber
    {
        public int Calls;
        public Task<string> TranscribeAsync(ReadOnlyMemory<byte> wav, string language, CancellationToken ct)
        { LocalInterviewRuntime.ValidateWave(wav.Span); Calls++; return Task.FromResult("Await does not block the thread."); }
    }
    private static async Task<InterviewView> Create(HttpClient client, InterviewMode mode = InterviewMode.Text, InterviewTarget target = InterviewTarget.Role, string language = "en")
    {
        using var response = await client.PostAsJsonAsync("/api/v1/interviews", new InterviewSetup(mode, target, "C# .NET SQL backend", "junior", language), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode); return (await response.Content.ReadFromJsonAsync<InterviewView>(Json))!;
    }
    private static async Task<HttpResponseMessage> Command(HttpClient client, InterviewView s, string action, Guid? question = null, string text = "", Guid? operation = null, string? guest = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/{(guest is null ? "interviews" : "interview-guest")}/{s.Id}/{action}") { Content = JsonContent.Create(new InterviewAction(operation ?? Guid.NewGuid(), question, text), options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{HttpContract.VersionToken(s.Version)}\"");
        if (guest is not null) request.Headers.Add("X-Interview-Guest", guest);
        return await client.SendAsync(request);
    }
    private static async Task<InterviewView> Read(HttpResponseMessage response)
    { Assert.Equal(HttpStatusCode.OK, response.StatusCode); return (await response.Content.ReadFromJsonAsync<InterviewView>(Json))!; }
    private static async Task Csrf(HttpClient client)
    { var token = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Remove("X-CSRF-Token"); client.DefaultRequestHeaders.Add("X-CSRF-Token", token.GetProperty("token").GetString()); }
    private static async Task<(HttpClient Client, GuestSession Grant)> Guest(Harness h, HttpClient owner, InterviewView s)
    {
        using var invitationResponse = await Command(owner, s, "invite");
        var invite = (await invitationResponse.Content.ReadFromJsonAsync<GuestInvitation>(Json))!;
        Assert.Equal(HttpStatusCode.OK, invitationResponse.StatusCode);
        var client = h.Anonymous(); await Csrf(client);
        using var joined = await client.PostAsJsonAsync("/api/v1/interview-guest/join", new JoinRequest(s.Id, invite.Invitation));
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode); return (client, (await joined.Content.ReadFromJsonAsync<GuestSession>())!);
    }
    private sealed record JoinRequest(Guid SessionId, string Invitation);
    [Theory]
    [InlineData(InterviewTarget.Role, "en")][InlineData(InterviewTarget.Topics, "ru")][InlineData(InterviewTarget.Vacancy, "en")]
    public async Task All_setup_entry_points_persist_scoped_plans(InterviewTarget target, string language)
    {
        await using var h = new Harness(fixture); using var owner = await h.Owner(); using var other = await h.Owner();
        var s = await Create(owner, target: target, language: language);
        Assert.Equal(target, s.TargetKind); Assert.Equal(language, s.Language); Assert.All(s.Questions, q => Assert.Null(q.Rubric));
        using var read = await owner.GetAsync($"/api/v1/interviews/{s.Id}"); Assert.Equal(s.Id, (await Read(read)).Id);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/interviews/{s.Id}")).StatusCode);
    }
    [Fact]
    public async Task Text_review_replays_and_deletion_cascades_without_knowledge_writes()
    {
        await using var h = new Harness(fixture); using var owner = await h.Owner(); var s = await Create(owner);
        foreach (var q in s.Questions.ToArray()) s = await Read(await Command(owner, s, "draft", q.Id, "A reviewed answer with an example."));
        var old = s; var op = Guid.NewGuid(); s = await Read(await Command(owner, s, "submit", operation: op));
        Assert.Equal(InterviewStatus.ReviewPending, s.Status); Assert.Empty(s.Feedback);
        Assert.Equal(s.Version, (await Read(await Command(owner, old, "submit", operation: op))).Version);
        await h.Process(s.Id); s = await Read(await owner.GetAsync($"/api/v1/interviews/{s.Id}"));
        Assert.Equal(InterviewStatus.Completed, s.Status); Assert.Equal(s.Questions.Count, s.Feedback.Count); Assert.All(s.Questions, q => Assert.NotNull(q.Rubric));
        var ownerId = Guid.Parse(owner.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());
        Assert.Equal(0, await h.Db(db => db.Set<Sensei.Modules.Evidence.Domain.KnowledgeContribution>().CountAsync(x => x.OwnerId == ownerId)));
        Assert.Equal(0, await h.Db(db => db.Set<Sensei.Modules.Evidence.Domain.KnowledgeState>().CountAsync(x => x.OwnerId == ownerId)));
        var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/interviews/{s.Id}"); request.Headers.TryAddWithoutValidation("If-Match", $"\"{HttpContract.VersionToken(s.Version)}\"");
        Assert.Equal(HttpStatusCode.NoContent, (await owner.SendAsync(request)).StatusCode);
        Assert.Equal(0, await h.Db(db => db.Set<InterviewTurn>().CountAsync(t => t.SessionId == s.Id)));
        Assert.Equal(0, await h.Db(db => db.Set<InterviewFeedback>().CountAsync(t => t.SessionId == s.Id)));
        Assert.Equal(0, await h.Db(db => db.Set<InterviewCommandReceipt>().CountAsync(t => t.SessionId == s.Id)));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/interviews/{s.Id}")).StatusCode);
    }
    [Fact]
    public async Task Guest_is_anonymous_one_use_and_cannot_open_saved_review()
    {
        await using var h = new Harness(fixture); using var owner = await h.Owner(); var s = await Create(owner, InterviewMode.Human);
        var (client, grant) = await Guest(h, owner, s); using var guest = client; guest.DefaultRequestHeaders.Add("X-Interview-Guest", grant.Token);
        var view = await Read(await guest.GetAsync($"/api/v1/interview-guest/{s.Id}")); Assert.All(view.Questions, q => Assert.NotEmpty(q.Rubric!));
        using var ownerAgain = await owner.GetAsync($"/api/v1/interviews/{s.Id}"); s = await Read(ownerAgain); Assert.All(s.Questions, q => Assert.Null(q.Rubric));
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync($"/api/v1/interviews/{s.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Command(guest, view, "complete", guest: grant.Token)).StatusCode);
        view = await Read(await Command(guest, view, "observation", view.ActiveQuestionId, "Explained the trade-off clearly.", guest: grant.Token));
        s = await Read(await owner.GetAsync($"/api/v1/interviews/{s.Id}")); Assert.DoesNotContain(s.Turns, t => t.Speaker == InterviewSpeaker.Observation);
        s = await Read(await Command(owner, s, "complete", text: "skip-unanswered"));
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/v1/interview-guest/{s.Id}")).StatusCode);
        await h.Process(s.Id); s = await Read(await owner.GetAsync($"/api/v1/interviews/{s.Id}")); Assert.Contains(s.Turns, t => t.Speaker == InterviewSpeaker.Observation);
    }
    [Fact]
    public async Task Guest_credential_expires_and_revocation_is_immediate()
    {
        await using var h = new Harness(fixture); using var owner = await h.Owner(); var s = await Create(owner, InterviewMode.Human);
        var (client, grant) = await Guest(h, owner, s); using var guest = client; guest.DefaultRequestHeaders.Add("X-Interview-Guest", grant.Token);
        h.Clock.Now = h.Clock.Now.AddHours(3);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/v1/interview-guest/{s.Id}")).StatusCode);
        h.Clock.Now = h.Clock.Now.AddHours(-3); s = await Read(await owner.GetAsync($"/api/v1/interviews/{s.Id}"));
        Assert.Equal(HttpStatusCode.NoContent, (await Command(owner, s, "revoke")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/v1/interview-guest/{s.Id}")).StatusCode);
    }
    [Fact]
    public async Task Missing_model_failure_preserves_answers_and_retry_finishes_review()
    {
        await using var h = new Harness(fixture); using var owner = await h.Owner(); var s = await Create(owner);
        foreach (var q in s.Questions.ToArray()) s = await Read(await Command(owner, s, "draft", q.Id, "An answer that must survive."));
        s = await Read(await Command(owner, s, "complete")); h.Model.Fail = true; await h.Process(s.Id); s = await Read(await owner.GetAsync($"/api/v1/interviews/{s.Id}"));
        Assert.Equal(InterviewStatus.ReviewFailed, s.Status); Assert.All(s.Questions, q => Assert.Equal("An answer that must survive.", q.Answer));
        s = await Read(await Command(owner, s, "retry")); h.Model.Fail = false; await h.Process(s.Id);
        Assert.Equal(InterviewStatus.Completed, (await Read(await owner.GetAsync($"/api/v1/interviews/{s.Id}"))).Status);
    }
    [Fact]
    public async Task Stale_mutation_is_rejected_but_exact_operation_replay_is_safe()
    {
        await using var h = new Harness(fixture); using var owner = await h.Owner(); var s = await Create(owner); var op = Guid.NewGuid();
        var updated = await Read(await Command(owner, s, "draft", s.Questions[0].Id, "Saved draft", op));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Command(owner, s, "draft", s.Questions[0].Id, "Different draft")).StatusCode);
        Assert.Equal(updated.Version, (await Read(await Command(owner, s, "draft", s.Questions[0].Id, "Saved draft", op))).Version);
        Assert.Equal(HttpStatusCode.Conflict, (await Command(owner, updated, "draft", s.Questions[0].Id, "Other content", op)).StatusCode);
    }
    [Fact]
    public async Task Guest_live_connection_is_closed_on_session_end()
    {
        await using var h = new Harness(fixture); using var owner = await h.Owner(); var s = await Create(owner, InterviewMode.Human); var (client, grant) = await Guest(h, owner, s); using var guest = client;
        var connector = h.Factory.Server.CreateWebSocketClient();
        connector.ConfigureRequest = request => request.Headers["X-Owner-Id"] = "invalid";
        using var ws = await connector.ConnectAsync(new Uri("ws://localhost/realtime/interviews"), default);
        await Send(ws, "{\"protocol\":\"json\",\"version\":1}\u001e"); await Receive(ws);
        await Send(ws, JsonSerializer.Serialize(new { type = 1, invocationId = "1", target = "Join", arguments = new object[] { s.Id, grant.Token } }) + "\u001e");
        Assert.Contains("\"type\":3", await Receive(ws));
        s = await Read(await owner.GetAsync($"/api/v1/interviews/{s.Id}")); await Read(await Command(owner, s, "cancel"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { while (ws.State == WebSocketState.Open) { var read = await ws.ReceiveAsync(new byte[4096], timeout.Token); if (read.MessageType == WebSocketMessageType.Close) break; } }
        catch (Exception e) when (e is WebSocketException or IOException) { }
        Assert.NotEqual(WebSocketState.Open, ws.State);
    }

    [Fact]
    public async Task Audio_requires_csrf_is_bounded_and_replays_without_retranscribing()
    {
        await using var h = new Harness(fixture); using var owner = await h.Owner(); var s = await Create(owner, InterviewMode.Voice);
        var bytes = new byte[364]; "RIFF"u8.CopyTo(bytes); "WAVEfmt "u8.CopyTo(bytes.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), 16); BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(22), 1); BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), 16000);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(34), 16); "data"u8.CopyTo(bytes.AsSpan(36)); BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), bytes.Length - 44);
        var operation = Guid.NewGuid();
        async Task<HttpResponseMessage> Upload(byte[] body, Guid? question = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/media/v1/interviews/{s.Id}/audio") { Content = new ByteArrayContent(body) };
            request.Content.Headers.ContentType = new("audio/wav"); request.Headers.Add("X-Operation-Id", operation.ToString());
            request.Headers.Add("X-Interview-Question", (question ?? s.ActiveQuestionId)!.Value.ToString()); return await owner.SendAsync(request);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(bytes)).StatusCode); Assert.Equal(0, h.Speech.Calls);
        await Csrf(owner);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Upload(new byte[512045])).StatusCode);
        var first = await Read(await Upload(bytes)); Assert.Equal(1, h.Speech.Calls); Assert.Contains(first.Turns, t => t.Speaker == InterviewSpeaker.Candidate);
        var replay = await Read(await Upload(bytes)); Assert.Equal(first.Version, replay.Version); Assert.Equal(1, h.Speech.Calls);
        Assert.Equal(HttpStatusCode.Conflict, (await Upload(bytes, Guid.NewGuid())).StatusCode);
        bytes[^1] = 1; Assert.Equal(HttpStatusCode.Conflict, (await Upload(bytes)).StatusCode); Assert.Equal(1, h.Speech.Calls);
    }
    private static Task Send(WebSocket ws, string data) => ws.SendAsync(Encoding.UTF8.GetBytes(data), WebSocketMessageType.Text, true, default);
    private static async Task<string> Receive(WebSocket ws) { var data = new byte[8192]; using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)); var result = await ws.ReceiveAsync(data, timeout.Token); return Encoding.UTF8.GetString(data, 0, result.Count); }
}
