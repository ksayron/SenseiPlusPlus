using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Sensei.Modules.Evidence.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Evidence.Domain;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Api;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class LearningIntegrationTests(PostgreSqlFixture fixture)
{
    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Theory]
    [InlineData("POST", "/api/v1/learning/session-previews")]
    [InlineData("POST", "/api/v1/learning/sessions")]
    [InlineData("PUT", "/api/v1/learning/sessions/00000000-0000-0000-0000-000000000001/items/00000000-0000-0000-0000-000000000002/draft")]
    [InlineData("POST", "/api/v1/sync/push")]
    public async Task Retired_mutations_return_the_replacement_without_writing_history(string verb, string path)
    {
        using var factory = fixture.CreateFactory();
        using var client = await Client(factory);
        var owner = Owner(client);
        using var request = new HttpRequestMessage(new HttpMethod(verb), path) { Content = JsonContent.Create(new { operationId = Guid.NewGuid() }) };
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("practice_schema_retired", problem.GetProperty("code").GetString());
        Assert.Equal("/practice", problem.GetProperty("practiceUrl").GetString());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<LearningSession>().AnyAsync(x => x.OwnerId == owner));
        Assert.False(await db.Set<OperationReceipt>().AnyAsync(x => x.OwnerId == owner));
        Assert.False(await db.Set<SyncOperationReceipt>().AnyAsync(x => x.OwnerId == owner));
    }

    [Fact]
    public async Task Clock_controlled_reviews_keep_original_admissions_after_withdrawal_and_restart()
    {
        var clock = new TestClock();
        using var factory = fixture.CreateFactory().WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var client = await Client(factory);
        var owner = Guid.Parse(client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());
        var concept = await Concept("value-reference-fixture");
        var objective = await Start(factory, client, ExerciseType.MultipleChoice);
        await Change(factory, client, (r, account) => r.ItemAction(account, Id(objective), Id(Item(objective)), Version(objective), "attempts", new ItemCommand(Guid.NewGuid(), new Answer(["c"])), default));
        async Task Review(string rating)
        {
            var session = await Start(factory, client, ExerciseType.Flashcard);
            var item = Item(session);
            session = (await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "assistance", new ItemCommand(Guid.NewGuid(), Assistance: "Reveal"), default))).GetProperty("session");
            await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "self-reviews", new ItemCommand(Guid.NewGuid(), Rating: rating), default));
        }
        await Review("Again"); await Review("Partly"); await Review("Recalled");
        clock.Now = clock.Now.AddHours(72).AddMilliseconds(-1);
        await Review("Recalled");
        clock.Now = clock.Now.AddMilliseconds(1);
        await Review("Recalled");
        Guid latestObservation;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var contributions = await db.Set<KnowledgeContribution>().Where(x => x.OwnerId == owner).ToArrayAsync();
            Assert.Equal(2, contributions.Count(x => x.Admitted));
            var state = await db.Set<KnowledgeState>().SingleAsync(x => x.OwnerId == owner);
            Assert.Equal("transfer-v2", state.PolicyVersion);
            Assert.Null(state.Estimate); // Legacy self-reviews are retained, not transfer evidence.
            latestObservation = contributions.Where(x => x.Admitted).OrderByDescending(x => x.ReceivedAt).First().ObservationId;
        }
        var observation = await Body(await client.GetAsync($"/api/v1/evidence/observations/{latestObservation}"));
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/evidence/observations/{latestObservation}/status") { Content = JsonContent.Create(new { status = "Withdrawn" }) };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{Token(observation)}\"");
        await Body(await client.SendAsync(request));
        await Review("Recalled");
        using var restarted = fixture.CreateFactory();
        await using var verification = restarted.Services.CreateAsyncScope();
        await verification.ServiceProvider.GetRequiredService<ITransactionRunner>().RunAsync(async () =>
        {
            await verification.ServiceProvider.GetRequiredService<KnowledgeService>().RebuildAsync(owner, concept, default);
            return true;
        }, default);
        var context = verification.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var rebuilt = await context.Set<KnowledgeState>().SingleAsync(x => x.OwnerId == owner);
        Assert.Equal("transfer-v2", rebuilt.PolicyVersion);
        Assert.Null(rebuilt.Estimate);
        Assert.Equal(2, await context.Set<KnowledgeContribution>().CountAsync(x => x.OwnerId == owner && x.Admitted));
        Assert.Equal(clock.Now, (await context.Set<SelfReviewAllowance>().SingleAsync(x => x.OwnerId == owner)).LastAdmittedAt);
    }
    [Fact]
    public async Task Overlapping_reviews_create_one_first_allowance_per_concept_and_rebuild_preserves_admissions()
    {
        using var factory = fixture.CreateFactory();
        using var client = await Client(factory);
        var owner = Guid.Parse(client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());
        var concepts = new[] { await Concept("value-reference-fixture"), await Concept("oop-fixture") };
        var now = DateTimeOffset.UtcNow;
        var results = new List<TrustedLearningResult>();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var exercise = await db.Set<ExerciseVersion>().FirstAsync(x => x.Type == ExerciseType.Flashcard && x.PackVersionId == null);
            for (var i = 0; i < 2; i++)
            {
                var session = new LearningSession { OwnerId = owner, State = SessionState.Completed, RequestedCount = 3, ActualCount = 1, CreatedAt = now, UpdatedAt = now };
                var item = new SessionItem { OwnerId = owner, SessionId = session.Id, ExerciseVersionId = exercise.Id, Outcome = ItemOutcome.SelfReviewed };
                var attempt = new LearningAttempt { OwnerId = owner, SessionId = session.Id, ItemId = item.Id, ExerciseVersionId = exercise.Id, ReceivedAt = now };
                var result = new ExerciseResult { OwnerId = owner, AttemptId = attempt.Id, SelfReview = "Recalled" };
                db.AddRange(session, item, attempt, result);
                results.Add(new(owner, result.Id, attempt.Id, exercise.FamilyId, session.Id, i == 0 ? concepts : concepts.AsEnumerable().Reverse().ToArray(), null, "Recalled", false, false, now));
            }
            await db.SaveChangesAsync();
        }
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrivals = 0;
        async Task Submit(TrustedLearningResult result)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var tx = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
            await tx.RunAsync(async () =>
            {
                if (Interlocked.Increment(ref arrivals) == 2) ready.SetResult();
                await ready.Task;
                await scope.ServiceProvider.GetRequiredService<KnowledgeService>().StageAsync(result, default);
                return true;
            }, default);
        }
        await Task.WhenAll(results.Select(Submit)).WaitAsync(TimeSpan.FromSeconds(30));
        using var restarted = fixture.CreateFactory();
        await using var verification = restarted.Services.CreateAsyncScope();
        var context = verification.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var contributions = await context.Set<KnowledgeContribution>().Where(x => x.OwnerId == owner).ToArrayAsync();
        Assert.Equal(4, contributions.Length);
        foreach (var concept in concepts) Assert.Single(contributions, x => x.ConceptId == concept && x.Admitted);
        Assert.Equal(2, await context.Set<SelfReviewAllowance>().CountAsync(x => x.OwnerId == owner));
        await verification.ServiceProvider.GetRequiredService<ITransactionRunner>().RunAsync(async () =>
        {
            foreach (var concept in concepts)
                await verification.ServiceProvider.GetRequiredService<KnowledgeService>().RebuildAsync(owner, concept, default);
            return true;
        }, default);
        Assert.All(await context.Set<KnowledgeState>().Where(x => x.OwnerId == owner).ToArrayAsync(), x => Assert.Null(x.Estimate));
        Assert.Equal(2, await context.Set<KnowledgeContribution>().CountAsync(x => x.OwnerId == owner && x.Admitted));
    }

    [Fact]
    public async Task Active_session_keeps_disabled_content_pinned_and_new_preview_reports_shortage()
    {
        using var factory = fixture.CreateFactory();
        using var client = await Client(factory);
        var session = await Start(factory, client, ExerciseType.Matching);
        var item = Item(session);
        var versionId = item.GetProperty("exerciseVersionId").GetGuid();
        var answer = await Correct(item);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var version = await db.Set<ExerciseVersion>().SingleAsync(x => x.Id == versionId);
        version.Available = false;
        await db.SaveChangesAsync();
        try
        {
            var preview = await Historical(factory, r => r.Preview(Owner(client), new(3, item.GetProperty("conceptId").GetGuid(), Types: [ExerciseType.Matching]), default));
            Assert.Equal(0, preview.ActualCount);
            var saved = await Body(await client.GetAsync($"/api/v1/learning/sessions/{Id(session)}"));
            Assert.Equal(versionId, Item(saved).GetProperty("exerciseVersionId").GetGuid());
            var accepted = await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "attempts", new ItemCommand(Guid.NewGuid(), answer), default));
            Assert.Equal(1, Item(accepted.GetProperty("session")).GetProperty("feedback")[0].GetProperty("score").GetInt32());
        }
        finally
        {
            version.Available = true;
            await db.SaveChangesAsync();
        }
    }
    private static readonly JsonSerializerOptions Json = ContentJson.Options;
    private async Task<HttpClient> Client(WebApplicationFactory<Program> factory)
    {
        await using (var scope = factory.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<LearningFixtures>().Seed();
        var client = factory.CreateClient();
        var created = await client.PostAsJsonAsync("/api/v1/identity/users", new { email = $"learning-{Guid.NewGuid():N}@example.test", displayName = "Learning test", uiLocale = "en", answerLanguage = "en", timeZone = "UTC" });
        created.EnsureSuccessStatusCode(); var owner = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        client.DefaultRequestHeaders.Add("X-Owner-Id", owner.ToString()); return client;
    }
    private async Task<Guid> Concept(string key)
    {
        using var factory = fixture.CreateFactory(); await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<Concept>().Where(x => x.Key == key).Select(x => x.Id).SingleAsync();
    }
    private static async Task<JsonElement> Body(HttpResponseMessage response) { response.EnsureSuccessStatusCode(); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
    private static async Task<HttpResponseMessage> Command(HttpClient client, string path, object body, string? version, string method = "POST")
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/v1/learning/" + path) { Content = JsonContent.Create(body, options: Json) };
        if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\""); return await client.SendAsync(request);
    }
    // Use real application transactions to arrange historical activity. HTTP reads below deliberately
    // go through the current host; no test switch reopens the retired write routes.
    private static Guid Owner(HttpClient client) => Guid.Parse(client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());

    private static async Task<T> Historical<T>(WebApplicationFactory<Program> factory, Func<LearningRuntime, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<LearningRuntime>());
    }

    private async Task<JsonElement> Start(WebApplicationFactory<Program> factory, HttpClient client, ExerciseType type = ExerciseType.Prediction, int count = 3)
        => await StartHistorical(factory, client, new(count, await Concept("value-reference-fixture"), Types: [type], ReturnContext: "/practice"));

    private static async Task<JsonElement> StartHistorical(WebApplicationFactory<Program> factory, HttpClient client, SessionSetup setup)
    {
        var outcome = await Historical(factory, r => r.Start(Owner(client), Guid.NewGuid(), setup, default));
        return await client.GetFromJsonAsync<JsonElement>($"/api/v1/learning/sessions/{outcome.SessionId}");
    }

    private static async Task<JsonElement> Change(WebApplicationFactory<Program> factory, HttpClient client, Func<LearningRuntime, Guid, Task<CommandOutcome>> apply)
    {
        var result = await Historical(factory, r => apply(r, Owner(client)));
        var session = await client.GetFromJsonAsync<JsonElement>($"/api/v1/learning/sessions/{result.SessionId}");
        return JsonSerializer.SerializeToElement(new { result.OutcomeId, result.Replayed, session }, Json);
    }

    private static int Version(JsonElement session) => HttpContract.RequireVersion('"' + Token(session) + '"');
    private static string Token(JsonElement session) => session.GetProperty("versionToken").GetString()!;
    private static Guid Id(JsonElement session) => session.GetProperty("id").GetGuid();
    private static JsonElement Item(JsonElement session) => session.GetProperty("items")[session.GetProperty("position").GetInt32()];
    private async Task<Answer> Correct(JsonElement item)
    {
        using var factory = fixture.CreateFactory(); await using var scope = factory.Services.CreateAsyncScope(); var id = item.GetProperty("exerciseVersionId").GetGuid();
        var version = await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<ExerciseVersion>().SingleAsync(x => x.Id == id);
        return ContentJson.Read<EvaluationDefinition>(version.EvaluationJson).Accepted[0];
    }
    [Fact]
    public async Task All_objective_formats_validate_without_consuming_attempts_and_keep_notes_ungraded()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory);
        foreach (var type in Enum.GetValues<ExerciseType>().Where(x => x != ExerciseType.Flashcard))
        {
            var session = await Start(factory, client, type); var item = Item(session);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => Historical(factory, r => r.ItemAction(Owner(client), Id(session), Id(item), Version(session), "attempts", new(Guid.NewGuid(), new Answer(["unknown"])), default)));
            var original = (await Body(await client.GetAsync($"/api/v1/learning/sessions/{Id(session)}"))); Assert.Equal(Token(session), Token(original));
            var correctAnswer = await Correct(item);
            var accepted = await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "attempts", new ItemCommand(Guid.NewGuid(), correctAnswer, "This note is not graded."), default));
            session = accepted.GetProperty("session"); var feedback = Item(session).GetProperty("feedback")[0]; Assert.Equal(1, feedback.GetProperty("score").GetInt32()); Assert.Equal("This note is not graded.", feedback.GetProperty("note").GetString());
            if (session.GetProperty("state").GetString() == "Active") await Change(factory, client, (r, account) => r.Lifecycle(account, Id(session), Version(session), Guid.NewGuid(), "end", default));
        }
    }
    [Fact]
    public async Task Draft_pause_resume_feedback_advance_and_receipt_replay_survive_restart()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); var session = await Start(factory, client); var item = Item(session);
        var saved = await Change(factory, client, (r, account) => r.SaveDraft(account, Id(session), Id(item), Version(session), Guid.NewGuid(), new(new Answer(["a"]), "Preserve this draft"), default)); session = saved.GetProperty("session");
        session = (await Change(factory, client, (r, account) => r.Lifecycle(account, Id(session), Version(session), Guid.NewGuid(), "pause", default))).GetProperty("session");
        using var restarted = fixture.CreateFactory(); using var otherClient = restarted.CreateClient(); otherClient.DefaultRequestHeaders.Add("X-Owner-Id", client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());
        var resumed = await Body(await otherClient.GetAsync($"/api/v1/learning/sessions/{Id(session)}")); Assert.Equal("Preserve this draft", Item(resumed).GetProperty("draft").GetProperty("note").GetString());
        session = (await Change(restarted, otherClient, (r, account) => r.Lifecycle(account, Id(session), Version(session), Guid.NewGuid(), "resume", default))).GetProperty("session");
        var operation = Guid.NewGuid(); var payload = new ItemCommand(operation, await Correct(item)); var staleVersion = Version(session);
        var accepted = await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), staleVersion, "attempts", payload, default)); session = accepted.GetProperty("session"); Assert.Equal(0, session.GetProperty("position").GetInt32());
        session = (await Change(factory, client, (r, account) => r.Lifecycle(account, Id(session), Version(session), Guid.NewGuid(), "advance", default))).GetProperty("session");
        var replay = await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), staleVersion, "attempts", payload, default)); Assert.True(replay.GetProperty("replayed").GetBoolean()); Assert.Equal(accepted.GetProperty("outcomeId").GetGuid(), replay.GetProperty("outcomeId").GetGuid()); Assert.Equal(Token(session), Token(replay.GetProperty("session")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Historical(factory, r => r.ItemAction(Owner(client), Id(session), Id(item), staleVersion, "attempts", payload with { Note = "different" }, default)));
    }
    [Fact]
    public async Task Initial_presentation_has_no_keys_and_owners_cannot_read_nested_resources()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); using var other = await Client(factory); var session = await Start(factory, client); var item = Item(session);
        var json = session.GetRawText(); Assert.DoesNotContain("evaluationJson", json); Assert.DoesNotContain("referenceAnswer", json); Assert.DoesNotContain("accepted", json); Assert.DoesNotContain("explanation", json);
        foreach (var path in new[] { $"sessions/{Id(session)}", $"sessions/{Id(session)}/summary", $"sessions/{Id(session)}/items/{Id(item)}", $"sessions/{Id(session)}/items/{Id(item)}/assistance" }) Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync("/api/v1/learning/" + path)).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Command(other, $"sessions/{Id(session)}/end", new { operationId = Guid.NewGuid() }, Token(session))).StatusCode);
    }
    [Fact]
    public async Task Concurrent_starts_and_duplicate_submissions_have_single_committed_effect()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); var setup = new SessionSetup(3, await Concept("value-reference-fixture"), Types: [ExerciseType.Prediction]);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<(JsonElement? Session, Exception? Error)> StartRace()
        {
            await gate.Task;
            try { return (await StartHistorical(factory, client, setup), null); }
            catch (InvalidOperationException error) { return (null, error); }
        }
        var starts = new[] { StartRace(), StartRace() }; gate.SetResult();
        var responses = await Task.WhenAll(starts);
        Assert.Single(responses, x => x.Error?.Message == "Resume or end the existing session first.");
        var session = Assert.Single(responses, x => x.Session.HasValue).Session!.Value; var item = Item(session); var answer = await Correct(item); var operation = Guid.NewGuid();
        var submitGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<JsonElement> SubmitRace() { await submitGate.Task; return await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "attempts", new ItemCommand(operation, answer), default)); }
        var submissions = new[] { SubmitRace(), SubmitRace() }; submitGate.SetResult(); var results = await Task.WhenAll(submissions); Assert.Equal(results[0].GetProperty("outcomeId").GetGuid(), results[1].GetProperty("outcomeId").GetGuid());
        await using var scope = factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); var itemId = Id(item); Assert.Equal(1, await db.Set<LearningAttempt>().CountAsync(x => x.ItemId == itemId));
    }
    [Fact]
    public async Task Historical_drafts_reject_stale_versions_and_retired_endpoint_rejects_all_writes()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); var session = await Start(factory, client); var path = $"sessions/{Id(session)}/items/{Id(Item(session))}/draft";
        var payload = new { operationId = Guid.NewGuid(), answer = new Answer(["a"]), note = "acknowledged" };
        Assert.Equal(HttpStatusCode.Gone, (await Command(client, path, payload, null, "PUT")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Command(client, path, payload, "bad-token", "PUT")).StatusCode);
        await Change(factory, client, (r, account) => r.SaveDraft(account, Id(session), Id(Item(session)), Version(session), Guid.NewGuid(), new(new Answer(["a"]), "acknowledged"), default));
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => Historical(factory, r => r.SaveDraft(Owner(client), Id(session), Id(Item(session)), Version(session), Guid.NewGuid(), new(new Answer(["b"]), "stale"), default)));
        var saved = await Body(await client.GetAsync($"/api/v1/learning/sessions/{Id(session)}")); Assert.Equal("acknowledged", Item(saved).GetProperty("draft").GetProperty("note").GetString());
    }
    [Fact]
    public async Task Flashcard_reviews_preserve_activity_and_cooldown_without_objective_estimate()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory);
        for (var i = 0; i < 2; i++)
        {
            var session = await Start(factory, client, ExerciseType.Flashcard); var item = Item(session);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => Historical(factory, r => r.ItemAction(Owner(client), Id(session), Id(item), Version(session), "self-reviews", new(Guid.NewGuid(), Rating: "Recalled"), default)));
            session = (await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "assistance", new ItemCommand(Guid.NewGuid(), Assistance: "Reveal"), default))).GetProperty("session");
            await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "self-reviews", new ItemCommand(Guid.NewGuid(), Rating: "Recalled"), default));
        }
        var owner = Guid.Parse(client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single()); await using var scope = factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var contributions = await db.Set<KnowledgeContribution>().Where(x => x.OwnerId == owner).ToArrayAsync(); Assert.Equal(2, contributions.Length); Assert.Single(contributions, x => x.Admitted); Assert.Null((await db.Set<KnowledgeState>().SingleAsync(x => x.OwnerId == owner)).Estimate);
    }
    [Fact]
    public async Task Deferred_mode_is_rejected_and_shortage_does_not_repeat_families()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); var concept = await Concept("oop-fixture");
        await Assert.ThrowsAnyAsync<ArgumentException>(() => StartHistorical(factory, client, new(3, concept, FeedbackPolicy: "EndOfSession")));
        var preview = await Historical(factory, r => r.Preview(Owner(client), new(10, concept), default)); Assert.Equal(1, preview.ActualCount);
        var session = await StartHistorical(factory, client, new(10, concept)); Assert.Equal(1, session.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Failure_after_evidence_staging_rolls_back_answer_projection_and_receipt()
    {
        using var normal = fixture.CreateFactory(); using var client = await Client(normal); var session = await Start(normal, client); var item = Item(session); var operation = Guid.NewGuid();
        using var failing = fixture.CreateFactory().WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddScoped<ILearningKnowledge, FailingKnowledge>()));
        using var faultClient = failing.CreateClient(); faultClient.DefaultRequestHeaders.Add("X-Owner-Id", client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());
        var payload = new ItemCommand(operation, await Correct(item));
        var fault = await Assert.ThrowsAsync<Exception>(() => Historical(failing, r => r.ItemAction(Owner(faultClient), Id(session), Id(item), Version(session), "attempts", payload, default)));
        Assert.Equal("Injected projection failure", fault.Message);
        await using (var scope = normal.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); var itemId = Id(item); var owner = Guid.Parse(client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());
            Assert.False(await db.Set<LearningAttempt>().AnyAsync(x => x.ItemId == itemId)); Assert.False(await db.Set<OperationReceipt>().AnyAsync(x => x.OperationId == operation)); Assert.False(await db.Set<KnowledgeContribution>().AnyAsync(x => x.OwnerId == owner)); Assert.False(await db.Set<KnowledgeState>().AnyAsync(x => x.OwnerId == owner));
        }
        var accepted = await Change(normal, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "attempts", payload, default)); Assert.False(accepted.GetProperty("replayed").GetBoolean());
    }
    private sealed class FailingKnowledge(KnowledgeService knowledge) : ILearningKnowledge
    {
        public async Task Stage(ResultEvidence r, CancellationToken ct) { await knowledge.StageAsync(new(r.OwnerId, r.ResultId, r.AttemptId, r.FamilyId, r.SessionId, r.ConceptIds, r.Score, r.SelfReview, r.Assisted, r.AnswerAware, r.ReceivedAt), ct); throw new Exception("Injected projection failure"); }
        public async Task<KnowledgeSnapshot[]> Read(Guid owner, Guid? concept, CancellationToken ct) => (await knowledge.Summaries(owner, concept, ct)).Select(x => new KnowledgeSnapshot(x.ConceptId, x.InternalEstimate, x.FamilyCount, x.AssistedCount, x.SelfReviewCount, x.QualifyingFamilies, x.QualifyingSessions, x.Correctness, x.ObservationIds, x.NextPositiveReviewAt, x.RecentFamilies)).ToArray();
    }
    [Fact]
    public async Task Concurrent_graph_additions_cannot_jointly_commit_a_cycle()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory);
        async Task<Guid> NewConcept() => (await Body(await client.PostAsJsonAsync("/api/v1/learning/concepts", new { key = Guid.NewGuid().ToString(), name = "Graph test", description = "Race fixture", locale = "en", difficulty = "Intermediate" }))).GetProperty("id").GetGuid();
        var a = await NewConcept(); var b = await NewConcept(); var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> Add(Guid source, Guid target) { await gate.Task; return await client.PostAsJsonAsync("/api/v1/learning/concept-relations", new { sourceId = source, targetId = target, kind = "Prerequisite" }); }
        var calls = new[] { Add(a, b), Add(b, a) }; gate.SetResult(); var results = await Task.WhenAll(calls); Assert.Single(results, x => x.IsSuccessStatusCode); Assert.Single(results, x => x.StatusCode == HttpStatusCode.BadRequest);
    }
    [Fact]
    public async Task Free_practice_satisfies_shared_roadmap_evidence_without_fabricating_traversal()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); var concept = await Concept("value-reference-fixture");
        // Six distinct objective families over two sessions; selection favors unseen families.
        for (var iteration = 0; iteration < 2; iteration++)
        {
            var types = Enum.GetValues<ExerciseType>().Where(x => x != ExerciseType.Flashcard).ToArray();
            var session = await StartHistorical(factory, client, new(3, concept, Types: types));
            for (var index = 0; index < 3; index++)
            {
                var item = Item(session); var correctAnswer = await Correct(item); session = (await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "attempts", new ItemCommand(Guid.NewGuid(), correctAnswer), default))).GetProperty("session");
                if (index < 2) session = (await Change(factory, client, (r, account) => r.Lifecycle(account, Id(session), Version(session), Guid.NewGuid(), "advance", default))).GetProperty("session");
            }
        }
        var roadmaps = (await Body(await client.GetAsync("/api/v1/learning/roadmaps?limit=100"))).GetProperty("items"); var roadmap = roadmaps.EnumerateArray().Single(x => x.GetProperty("title").GetString()!.StartsWith("C# fundamentals"));
        var view = await Body(await client.GetAsync($"/api/v1/learning/roadmaps/{Id(roadmap)}")); var stage = view.GetProperty("stages")[0];
        Assert.Equal("No objective evidence", stage.GetProperty("evidenceStatus").GetString());
        // Only transfer evidence contributes to the current roadmap. Arrange persisted
        // completed runs as the boundary fixture; producing them is covered by PracticeScenarioIntegrationTests.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var owner = Owner(client); var now = DateTimeOffset.UtcNow;
            Assert.Equal(6, await db.Set<KnowledgeContribution>().Where(x => x.OwnerId == owner && x.ConceptId == concept).CountAsync());
            for (var index = 0; index < 6; index++)
            {
                var key = $"roadmap-transfer-{index}";
                var run = new PracticeRun { OwnerId = owner, ScenarioKey = key, DefinitionHash = key, CreatedAt = now, CompletedAt = now };
                db.Add(run);
                db.Add(new PracticeEvidence { OwnerId = owner, RunId = run.Id, ConceptId = concept, Family = key, DefinitionHash = key, Score = 1, Weight = 1, ReceivedAt = now });
            }
            await db.SaveChangesAsync();
        }
        view = await Body(await client.GetAsync($"/api/v1/learning/roadmaps/{Id(roadmap)}")); stage = view.GetProperty("stages")[0];
        Assert.Equal("Evidence requirement met", stage.GetProperty("evidenceStatus").GetString()); Assert.Equal("Not visited", stage.GetProperty("traversal").GetString()); Assert.Equal(JsonValueKind.Null, view.GetProperty("enrollment").ValueKind);
        Assert.Equal("Insufficient exercise coverage", view.GetProperty("stages")[1].GetProperty("evidenceStatus").GetString());
        var evidence = await Body(await client.GetAsync($"/api/v1/evidence/knowledge/{concept}")); Assert.Equal(6, evidence.GetProperty("familyCount").GetInt32()); Assert.DoesNotContain("estimate", evidence.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Manual_attempt_labels_are_untrusted_and_withdrawal_rebuilds_without_removing_attempts()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); var session = await Start(factory, client); var item = Item(session); var concept = item.GetProperty("conceptId").GetGuid();
        await Body(await client.PostAsJsonAsync("/api/v1/evidence/observations", new { conceptId = concept, aspect = "Untrusted label", signalKind = "Scenario", sourceKind = "Attempt", sourceId = Guid.NewGuid(), assistance = "None", conditions = "Manual claim" }));
        var unknown = await Body(await client.GetAsync($"/api/v1/evidence/knowledge/{concept}")); Assert.Equal(0, unknown.GetProperty("familyCount").GetInt32());
        var correctAnswer = await Correct(item);
        var accepted = await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "attempts", new ItemCommand(Guid.NewGuid(), correctAnswer), default)); var attemptId = accepted.GetProperty("outcomeId").GetGuid();
        var observations = (await Body(await client.GetAsync($"/api/v1/evidence/observations?conceptId={concept}&includeInactive=true&limit=100"))).GetProperty("items"); var observation = observations.EnumerateArray().Single(x => x.GetProperty("sourceId").GetGuid() == attemptId);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/evidence/observations/{Id(observation)}/status") { Content = JsonContent.Create(new { status = "Withdrawn" }) }; request.Headers.TryAddWithoutValidation("If-Match", $"\"{Token(observation)}\""); await Body(await client.SendAsync(request));
        var excluded = await Body(await client.GetAsync($"/api/v1/evidence/knowledge/{concept}")); Assert.Equal(0, excluded.GetProperty("familyCount").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/learning/attempts/{attemptId}")).StatusCode);
    }
    [Fact]
    public async Task Goal_and_enrollment_mutations_are_owner_scoped_and_version_guarded()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); using var other = await Client(factory); var concept = await Concept("value-reference-fixture");
        var input = new GoalInput("Work on assignments", [concept]); var goal = await Body(await client.PostAsJsonAsync("/api/v1/learning/goals", input));
        Assert.Equal(HttpStatusCode.NotFound, (await Command(other, $"goals/{Id(goal)}", input, Token(goal), "PUT")).StatusCode);
        var changed = await Body(await Command(client, $"goals/{Id(goal)}", input with { Intention = "Work on value semantics" }, Token(goal), "PUT"));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Command(client, $"goals/{Id(goal)}", input, Token(goal), "PUT")).StatusCode);
        Assert.NotEqual(Token(goal), Token(changed));
        var roadmap = (await Body(await client.GetAsync("/api/v1/learning/roadmaps?limit=100"))).GetProperty("items")[0]; var enrollment = await Body(await client.PostAsJsonAsync("/api/v1/learning/roadmap-enrollments", new { operationId = Guid.NewGuid(), roadmapVersionId = Id(roadmap) }));
        Assert.Equal(HttpStatusCode.NotFound, (await Command(other, $"roadmap-enrollments/{Id(enrollment)}", new { operationId = Guid.NewGuid(), paused = true }, Token(enrollment), "PUT")).StatusCode);
    }
    [Fact]
    public async Task Assisted_answers_and_answer_aware_retries_preserve_original_and_do_not_meet_roadmap_requirement()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); var session = await Start(factory, client); var item = Item(session);
        session = (await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "assistance", new ItemCommand(Guid.NewGuid(), Assistance: "Hint"), default))).GetProperty("session");
        var correctAnswer = await Correct(item);
        var submitted = await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "attempts", new ItemCommand(Guid.NewGuid(), correctAnswer), default)); session = submitted.GetProperty("session");
        var retried = await Change(factory, client, (r, account) => r.ItemAction(account, Id(session), Id(item), Version(session), "attempts", new ItemCommand(Guid.NewGuid(), correctAnswer, PreviousAttemptId: submitted.GetProperty("outcomeId").GetGuid()), default));
        var feedback = Item(retried.GetProperty("session")).GetProperty("feedback"); Assert.Equal(2, feedback.GetArrayLength()); Assert.False(feedback[0].GetProperty("answerAware").GetBoolean()); Assert.True(feedback[1].GetProperty("answerAware").GetBoolean()); Assert.True(feedback[0].GetProperty("assisted").GetBoolean());
        var evidence = await Body(await client.GetAsync($"/api/v1/evidence/knowledge/{item.GetProperty("conceptId").GetGuid()}")); Assert.Equal(0, evidence.GetProperty("familyCount").GetInt32()); Assert.Equal(0, evidence.GetProperty("qualifyingFamilies").GetInt32());
        await using var scope = factory.Services.CreateAsyncScope();
        var owner = Owner(client); var sessionId = Id(session);
        var history = await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<KnowledgeContribution>()
            .Where(x => x.OwnerId == owner && x.SessionId == sessionId).ToListAsync();
        Assert.Equal(2, history.Count);
        Assert.Single(history.Select(x => x.FamilyId).Distinct());
        Assert.Contains(history, x => x.Assisted && !x.AnswerAware);
        Assert.Contains(history, x => x.AnswerAware);
    }
}
