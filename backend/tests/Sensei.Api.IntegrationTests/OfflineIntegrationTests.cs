using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Learning.Api;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Evidence.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class OfflineIntegrationTests(PostgreSqlFixture fixture)
{
    private static async Task<JsonElement> Body(HttpResponseMessage response) { response.EnsureSuccessStatusCode(); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
    private async Task<HttpClient> Client(SenseiWebApplicationFactory factory)
    {
        await using (var scope = factory.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<LearningFixtures>().Seed();
        var client = factory.CreateClient();
        var user = await Body(await client.PostAsJsonAsync("/api/v1/identity/users", new { email = $"offline-{Guid.NewGuid():N}@example.test", displayName = "Offline test", uiLocale = "en", answerLanguage = "en", timeZone = "UTC" }));
        client.DefaultRequestHeaders.Add("X-Owner-Id", user.GetProperty("id").GetString());
        return client;
    }
    private static SyncOperationRequest Op(Guid device, int sequence, string kind, Guid target, object payload, int? version = null, params Guid[] dependencies) =>
        new(Guid.NewGuid(), 1, device, sequence, new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero), kind, target, version is { } v ? HttpContract.VersionToken(v) : null, JsonSerializer.SerializeToElement(payload, ContentJson.Options), dependencies);
    // Seed historical offline operations through their application service. The public v1
    // write protocol is retired; snapshots, cursors and device reads still use the real HTTP host.
    private static async Task<JsonElement[]> ApplyHistoricalOperations(SenseiWebApplicationFactory factory, HttpClient client, Guid device, params SyncOperationRequest[] operations)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var commands = operations.Select(o => new SyncCommand(o.OperationId, o.SchemaVersion, o.DeviceId, o.ClientSequence, o.RecordedAt,
            o.Kind, o.TargetId, o.BaseVersionToken is null ? null : HttpContract.RequireVersion('"' + o.BaseVersionToken + '"'), o.Payload, o.DependsOn)).ToArray();
        var receipts = await scope.ServiceProvider.GetRequiredService<LearningRuntime>().Push(Owner(client), device, commands, default);
        return receipts.Select(r => JsonSerializer.SerializeToElement(r, ContentJson.Options)).ToArray();
    }
    private static async Task<OfflinePack> Pack(HttpClient client) => (await client.GetFromJsonAsync<OfflinePack>("/api/v1/learning/offline-packs/personal-library", ContentJson.Options))!;
    private static Guid Owner(HttpClient client) => Guid.Parse(client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());

    [Fact]
    public async Task Download_replay_revalidates_answers_and_commits_receipts_with_evidence()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory);
        var device = Guid.NewGuid(); await Body(await client.PostAsJsonAsync("/api/v1/sync/devices", new DeviceRequest(device)));
        var pack = await Pack(client); Assert.Equal(pack.Manifest.Sha256, LearningRuntime.Hash(pack.Content));
        var content = ContentJson.Read<OfflinePackContent>(pack.Content);
        var objective = content.Exercises.First(x => x.Type == ExerciseType.Prediction && x.PackVersionId is null && content.Exercises.Any(f => f.Type == ExerciseType.Flashcard && f.PrimaryConceptId == x.PrimaryConceptId));
        var flash = content.Exercises.First(x => x.Type == ExerciseType.Flashcard && x.PrimaryConceptId == objective.PrimaryConceptId && x.FamilyId != objective.FamilyId);
        var session = Guid.NewGuid(); var item = Guid.NewGuid(); var card = Guid.NewGuid(); var attempt = Guid.NewGuid(); var review = Guid.NewGuid();
        var create = Op(device, 1, "session.create", session, new OfflineSessionInput(pack.Manifest.Sha256, new SessionSetup(3, ReturnContext: "/practice"), [new(item, objective.Id), new(card, flash.Id)]));
        var hint = Op(device, 2, "session.command", session, new OfflineItemAction("assistance", item, new(Guid.Empty, Assistance: "Hint")), 1, create.OperationId);
        var answer = Op(device, 3, "session.command", session, new OfflineItemAction("attempts", item, new(Guid.Empty, ContentJson.Read<EvaluationDefinition>(objective.EvaluationJson).Accepted[0], "Saved offline", AttemptId: attempt)), 2, hint.OperationId);
        var advance = Op(device, 4, "session.command", session, new OfflineItemAction("advance", null, new(Guid.Empty)), 3, answer.OperationId);
        var reveal = Op(device, 5, "session.command", session, new OfflineItemAction("assistance", card, new(Guid.Empty, Assistance: "Reveal")), 4, advance.OperationId);
        var selfReview = Op(device, 6, "session.command", session, new OfflineItemAction("self-reviews", card, new(Guid.Empty, Rating: "Recalled", AttemptId: review)), 5, reveal.OperationId);
        var operations = new[] { create, hint, answer, advance, reveal, selfReview };
        Assert.All(await ApplyHistoricalOperations(factory, client, device, operations), r => Assert.Equal("accepted", r.GetProperty("status").GetString()));
        Assert.All(await ApplyHistoricalOperations(factory, client, device, operations), r => Assert.Equal("accepted", r.GetProperty("status").GetString()));
        var changed = answer with { Payload = JsonSerializer.SerializeToElement(new OfflineItemAction("attempts", item, new(Guid.Empty, Note: "Changed payload")), ContentJson.Options) };
        Assert.Equal("operation_content_changed", (await ApplyHistoricalOperations(factory, client, device, changed))[0].GetProperty("code").GetString());
        await using var scope = factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); var owner = Owner(client);
        Assert.Equal(2, await db.Set<LearningAttempt>().CountAsync(x => x.OwnerId == owner));
        Assert.Equal(6, await db.Set<SyncOperationReceipt>().CountAsync(x => x.OwnerId == owner));
        var stored = await db.Set<LearningAttempt>().SingleAsync(x => x.Id == attempt); Assert.True(stored.Assisted); Assert.Equal("Saved offline", stored.Note); Assert.True(stored.ReceivedAt.Year < 2099);
        Assert.Equal(1, (await db.Set<ExerciseResult>().SingleAsync(x => x.AttemptId == attempt)).Score);
        Assert.All(await db.Set<LearningEvent>().Where(x => x.OwnerId == owner).ToArrayAsync(), e => { Assert.Equal("offline", e.Origin); Assert.Equal(device.ToString(), e.DeviceId); Assert.Equal(2099, e.ClientRecordedAt!.Value.Year); });
        var pull = await Body(await client.GetAsync("/api/v1/sync/pull")); Assert.Single(pull.GetProperty("snapshot").GetProperty("sessions").EnumerateArray());
        var cursor = pull.GetProperty("cursor").GetString(); var unchanged = await Body(await client.GetAsync("/api/v1/sync/pull?cursor=" + Uri.EscapeDataString(cursor!))); Assert.Equal(JsonValueKind.Null, unchanged.GetProperty("snapshot").ValueKind);
    }

    [Fact]
    public async Task Independent_device_sessions_survive_and_self_review_uses_one_server_allowance()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory);
        var pack = await Pack(client); var content = ContentJson.Read<OfflinePackContent>(pack.Content); var flash = content.Exercises.First(x => x.Type == ExerciseType.Flashcard && content.Exercises.Any(e => e.Type != ExerciseType.Flashcard && e.PrimaryConceptId == x.PrimaryConceptId));
        var objective = content.Exercises.First(x => x.Type != ExerciseType.Flashcard && x.PrimaryConceptId == flash.PrimaryConceptId && x.FamilyId != flash.FamilyId);
        foreach (var device in new[] { Guid.NewGuid(), Guid.NewGuid() })
        {
            await Body(await client.PostAsJsonAsync("/api/v1/sync/devices", new DeviceRequest(device)));
            var session = Guid.NewGuid(); var item = Guid.NewGuid();
            var create = Op(device, 1, "session.create", session, new OfflineSessionInput(pack.Manifest.Sha256, new SessionSetup(3), [new(item, flash.Id), new(Guid.NewGuid(), objective.Id)]));
            var reveal = Op(device, 2, "session.command", session, new OfflineItemAction("assistance", item, new(Guid.Empty, Assistance: "Reveal")), 1, create.OperationId);
            var review = Op(device, 3, "session.command", session, new OfflineItemAction("self-reviews", item, new(Guid.Empty, Rating: "Recalled", AttemptId: Guid.NewGuid())), 2, reveal.OperationId);
            Assert.All(await ApplyHistoricalOperations(factory, client, device, create, reveal, review), r => Assert.Equal("accepted", r.GetProperty("status").GetString()));
        }
        await using var scope = factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); var owner = Owner(client);
        Assert.Equal(2, await db.Set<LearningSession>().CountAsync(x => x.OwnerId == owner));
        Assert.Equal(2, await db.Set<LearningSession>().CountAsync(x => x.OwnerId == owner && x.State == SessionState.Active));
        Assert.Equal(1, await db.Set<KnowledgeContribution>().CountAsync(x => x.OwnerId == owner && x.Admitted));
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<LearningRuntime>().Reviews(owner, default));
    }

    [Fact]
    public async Task Conflicts_tombstones_dependency_deferral_and_owner_cursor_reset_preserve_history()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory); using var other = await Client(factory);
        var device = Guid.NewGuid(); await Body(await client.PostAsJsonAsync("/api/v1/sync/devices", new DeviceRequest(device)));
        var content = ContentJson.Read<OfflinePackContent>((await Pack(client)).Content); var concept = content.Topics[0].Concept.Id;
        var goal = Guid.NewGuid(); var create = Op(device, 1, "goal.save", goal, new GoalInput("Learn offline", [concept]));
        Assert.Equal("accepted", (await ApplyHistoricalOperations(factory, client, device, create))[0].GetProperty("status").GetString());
        var archive = Op(device, 2, "goal.archive", goal, new { }, 1); await ApplyHistoricalOperations(factory, client, device, archive);
        var stale = Op(device, 3, "goal.save", goal, new GoalInput("Stale resurrection", [concept]), 1);
        var dependent = Op(device, 4, "goal.save", Guid.NewGuid(), new GoalInput("Dependent", [concept]), null, stale.OperationId);
        var receipts = await ApplyHistoricalOperations(factory, client, device, stale, dependent); Assert.Equal("conflict", receipts[0].GetProperty("status").GetString()); Assert.Equal("deferred", receipts[1].GetProperty("status").GetString());
        var assessment = Op(device, 5, "profile.assessment", concept, new PreferenceInput(concept, "Unfamiliar")); await ApplyHistoricalOperations(factory, client, device, assessment);
        var assessmentConflict = Op(device, 6, "profile.assessment", concept, new PreferenceInput(concept, "Confident")); Assert.Equal("conflict", (await ApplyHistoricalOperations(factory, client, device, assessmentConflict))[0].GetProperty("status").GetString());
        var interest = Op(device, 7, "profile.interest", concept, new PreferenceInput(concept, Interested: true)); await ApplyHistoricalOperations(factory, client, device, interest);
        var remove = Op(device, 8, "profile.interest", concept, new PreferenceInput(concept, Interested: false), 1); await ApplyHistoricalOperations(factory, client, device, remove);
        var staleInterest = Op(device, 9, "profile.interest", concept, new PreferenceInput(concept, Interested: true), 1); Assert.Equal("conflict", (await ApplyHistoricalOperations(factory, client, device, staleInterest))[0].GetProperty("status").GetString());
        var pull = await Body(await client.GetAsync("/api/v1/sync/snapshot")); var snapshot = pull.GetProperty("snapshot");
        Assert.True(snapshot.GetProperty("goals")[0].GetProperty("archived").GetBoolean()); Assert.False(snapshot.GetProperty("preferences")[0].GetProperty("interested").GetBoolean());
        var otherPull = await Body(await other.GetAsync("/api/v1/sync/pull?cursor=" + Uri.EscapeDataString(pull.GetProperty("cursor").GetString()!)));
        Assert.True(otherPull.GetProperty("resetRequired").GetBoolean()); Assert.Empty(otherPull.GetProperty("snapshot").GetProperty("goals").EnumerateArray());
        await Assert.ThrowsAsync<Sensei.BuildingBlocks.Application.ResourceNotFoundException>(() => ApplyHistoricalOperations(factory, other, device, create));
        using var foreignPush = await other.PostAsJsonAsync("/api/v1/sync/push", new PushRequest(device, [create]), ContentJson.Options);
        Assert.Equal(System.Net.HttpStatusCode.Gone, foreignPush.StatusCode);
        Assert.Equal("practice_schema_retired", (await foreignPush.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var reset = await Body(await client.GetAsync("/api/v1/sync/pull?cursor=expired")); Assert.True(reset.GetProperty("resetRequired").GetBoolean()); Assert.True(reset.GetProperty("snapshot").GetProperty("goals")[0].GetProperty("archived").GetBoolean());
    }

    [Fact]
    public async Task Ordered_feed_pages_retain_versions_and_tombstones_without_lost_commit_entries()
    {
        using var factory = fixture.CreateFactory(); using var client = await Client(factory);
        var device = Guid.NewGuid(); await Body(await client.PostAsJsonAsync("/api/v1/sync/devices", new DeviceRequest(device)));
        var initial = await Body(await client.GetAsync("/api/v1/sync/snapshot")); var cursor = initial.GetProperty("cursor").GetString()!;
        var concept = ContentJson.Read<OfflinePackContent>((await Pack(client)).Content).Topics[0].Concept.Id;
        var goal = Guid.NewGuid(); await ApplyHistoricalOperations(factory, client, device, Op(device, 1, "goal.save", goal, new GoalInput("First revision", [concept])));
        var first = await Body(await client.GetAsync("/api/v1/sync/snapshot"));
        await ApplyHistoricalOperations(factory, client, device, Op(device, 2, "goal.save", goal, new GoalInput("Second revision", [concept]), 1));
        await Body(await client.GetAsync("/api/v1/sync/snapshot"));
        var page = await Body(await client.GetAsync("/api/v1/sync/pull?cursor=" + Uri.EscapeDataString(cursor)));
        Assert.False(page.GetProperty("resetRequired").GetBoolean()); Assert.True(page.GetProperty("hasMore").GetBoolean());
        Assert.Equal("First revision", page.GetProperty("snapshot").GetProperty("goals")[0].GetProperty("intention").GetString());
        Assert.Equal(first.GetProperty("sequence").GetInt64(), page.GetProperty("changes")[0].GetProperty("sequence").GetInt64());
        cursor = page.GetProperty("cursor").GetString()!;
        page = await Body(await client.GetAsync("/api/v1/sync/pull?cursor=" + Uri.EscapeDataString(cursor)));
        Assert.False(page.GetProperty("hasMore").GetBoolean()); Assert.Equal("Second revision", page.GetProperty("snapshot").GetProperty("goals")[0].GetProperty("intention").GetString());
        cursor = page.GetProperty("cursor").GetString()!;
        await ApplyHistoricalOperations(factory, client, device, Op(device, 3, "goal.archive", goal, new { }, 2));
        page = await Body(await client.GetAsync("/api/v1/sync/pull?cursor=" + Uri.EscapeDataString(cursor)));
        Assert.Contains(page.GetProperty("changes")[0].GetProperty("tombstones").EnumerateArray(), x => x.GetProperty("kind").GetString() == "goal" && x.GetProperty("id").GetGuid() == goal);
    }
}
