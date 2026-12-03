using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class ContentPublicationIntegrationTests(PostgreSqlFixture fixture)
{
    private static LearningPackDefinition Definition()
    {
        var key = "test-pack-" + Guid.NewGuid().ToString("N");
        return FirstLearningPack.Load() with { Key = key, ConceptKey = key };
    }
    private static async Task<HttpClient> Client(SenseiWebApplicationFactory factory)
    {
        var client = factory.CreateClient();
        var created = await client.PostAsJsonAsync("/api/v1/identity/users", new { email = $"pack-{Guid.NewGuid():N}@example.test", displayName = "Content test", uiLocale = "en", answerLanguage = "en", timeZone = "UTC" });
        created.EnsureSuccessStatusCode();
        var owner = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        client.DefaultRequestHeaders.Add("X-Owner-Id", owner.ToString());
        return client;
    }
    private static async Task Publish(SenseiWebApplicationFactory factory, LearningPackDefinition definition)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<LearningPublication>();
        var pack = await service.Install(definition);
        // Disposable test data: this is not human approval of the distributed pack.
        await service.Review(pack.Id, pack.ContentDigest, "Synthetic test reviewer", "Fixture-only review to exercise the publication gate.");
        await service.Publish(pack.Id, pack.ContentDigest);
    }

    [Fact]
    public async Task Reading_only_publication_is_gated_and_creates_no_exercise_records()
    {
        using var factory = fixture.CreateFactory();
        using var client = await Client(factory);
        var definition = Definition() with { Scenarios = [] };
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<LearningPublication>();
        var draft = await service.Install(definition);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/learning/materials/{definition.VersionId("lesson")}")).StatusCode);
        await service.Review(draft.Id, draft.ContentDigest, "Synthetic reading reviewer", "Fixture verifies the reading-only publication boundary.");
        await service.Publish(draft.Id, draft.ContentDigest);
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.Empty(await db.Set<ExerciseVersion>().Where(x => x.PackVersionId == draft.Id).ToArrayAsync());
        Assert.Empty(await db.Set<ScenarioVersion>().Where(x => x.PackVersionId == draft.Id).ToArrayAsync());
        Assert.Empty(await db.Set<RubricVersion>().Where(x => x.PackVersionId == draft.Id).ToArrayAsync());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/learning/materials/{definition.VersionId("lesson")}")).StatusCode);
        var preview = await client.PostAsJsonAsync("/api/v1/learning/session-previews", new SessionSetup(3, draft.ConceptId), ContentJson.Options);
        preview.EnsureSuccessStatusCode();
        Assert.Equal(0, (await preview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("actualCount").GetInt32());
    }

    [Fact]
    public async Task Reading_discovery_keeps_both_languages_and_only_current_published_revisions()
    {
        using var factory = fixture.CreateFactory();
        using var client = await Client(factory);
        var first = Definition() with { Scenarios = [] };
        await Publish(factory, first);
        var next = first with { Revision = 2, Title = "Updated reading" };
        var russian = first with { Key = first.Key + "-ru", Locale = "ru", Title = "Русская версия" };
        await Publish(factory, next);
        await Publish(factory, russian);
        // A newer draft must not replace either published language.
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LearningPublication>().Install(next with { Revision = 3 });
        var topic = (await scope.ServiceProvider.GetRequiredService<LearningRuntime>().Topics(first.ConceptKey, null, default)).Single();
        Assert.Equal(2, topic.MaterialVersions.Length);
        Assert.Contains(next.VersionId("lesson"), topic.MaterialVersions);
        Assert.Contains(russian.VersionId("lesson"), topic.MaterialVersions);
        Assert.DoesNotContain(first.VersionId("lesson"), topic.MaterialVersions);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/learning/materials/{first.VersionId("lesson")}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/learning/materials/{russian.VersionId("lesson")}")).StatusCode);
    }

    [Fact]
    public async Task Draft_is_idempotent_hidden_and_cannot_be_published_or_replaced_without_review()
    {
        using var factory = fixture.CreateFactory();
        using var client = await Client(factory);
        var definition = Definition();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<LearningPublication>();
        var draft = await service.Install(definition);
        Assert.Equal(draft.Id, (await service.Install(definition)).Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Install(definition with { Title = "Unreviewed replacement" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Publish(draft.Id, draft.ContentDigest));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Review(draft.Id, new string('0', 64), "Fixture reviewer", "Fixture notes"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/learning/packs/{draft.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/learning/materials/{definition.VersionId("lesson")}")).StatusCode);
        var topics = await client.GetStringAsync("/api/v1/learning/topics?limit=100");
        Assert.DoesNotContain(definition.ConceptKey, topics);
        var preview = await client.PostAsJsonAsync("/api/v1/learning/session-previews", new SessionSetup(3, draft.ConceptId), ContentJson.Options);
        preview.EnsureSuccessStatusCode();
        Assert.Equal(0, (await preview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("actualCount").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/v1/learning/packs/{draft.Id}/publish", new { })).StatusCode);
    }

    [Fact]
    public async Task Published_content_pins_attempt_rubric_and_survives_a_new_pack_revision()
    {
        using var factory = fixture.CreateFactory();
        using var client = await Client(factory);
        var definition = Definition();
        await Publish(factory, definition);
        Guid concept;
        await using (var scope = factory.Services.CreateAsyncScope())
            concept = (await scope.ServiceProvider.GetRequiredService<LearningPublication>().Inspect(definition.VersionId("pack"))).ConceptId;
        var preview = await client.PostAsJsonAsync("/api/v1/learning/session-previews", new SessionSetup(5, concept), ContentJson.Options);
        preview.EnsureSuccessStatusCode();
        Assert.Equal(4, (await preview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("actualCount").GetInt32());
        var start = await client.PostAsJsonAsync("/api/v1/learning/sessions", new { operationId = Guid.NewGuid(), setup = new SessionSetup(3, concept, Types: [ExerciseType.Ordering]) }, ContentJson.Options);
        start.EnsureSuccessStatusCode();
        var raw = await start.Content.ReadAsStringAsync();
        Assert.DoesNotContain("acceptedAlternatives", raw);
        Assert.DoesNotContain("ownership-order", raw);
        var session = JsonDocument.Parse(raw).RootElement.GetProperty("session").Clone();
        var item = session.GetProperty("items")[0];
        var sessionId = session.GetProperty("id").GetGuid();
        var itemId = item.GetProperty("id").GetGuid();
        using var submission = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/learning/sessions/{sessionId}/items/{itemId}/attempts")
        {
            Content = JsonContent.Create(new ItemCommand(Guid.NewGuid(), new Answer(["create", "resolve", "await", "dispose"]), "My explanation remains ungraded."), options: ContentJson.Options)
        };
        submission.Headers.TryAddWithoutValidation("If-Match", "\"" + session.GetProperty("versionToken").GetString() + "\"");
        var saved = await client.SendAsync(submission); saved.EnsureSuccessStatusCode();
        var feedback = (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("session").GetProperty("items")[0].GetProperty("feedback")[0];
        var attemptId = feedback.GetProperty("attemptId").GetGuid();
        Assert.Equal(definition.VersionId("rubric:scope-order"), feedback.GetProperty("rubricVersionId").GetGuid());
        var before = await client.GetStringAsync($"/api/v1/learning/attempts/{attemptId}/rubric");
        var next = definition with { Revision = 2, Title = "A separately reviewed second revision" };
        await Publish(factory, next);
        Assert.Equal(before, await client.GetStringAsync($"/api/v1/learning/attempts/{attemptId}/rubric"));
        using var other = await Client(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/learning/attempts/{attemptId}/rubric")).StatusCode);
        await using var final = factory.Services.CreateAsyncScope();
        var db = final.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var attempt = await db.Set<LearningAttempt>().SingleAsync(x => x.Id == attemptId);
        Assert.Equal(definition.VersionId("scenario:scope-order"), attempt.ScenarioVersionId);
        Assert.Equal(definition.VersionId("rubric:scope-order"), attempt.RubricVersionId);
        var replacement = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE learning.exercise_versions SET prompt_json = '[]'::jsonb WHERE id = {attempt.ExerciseVersionId}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, replacement.SqlState);
    }

    [Fact]
    public async Task Database_rejects_publication_bypass_and_mutation_of_reviewed_dependencies()
    {
        using var factory = fixture.CreateFactory();
        var definition = Definition();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<LearningPublication>();
        var draft = await service.Install(definition);
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var bypass = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE learning.pack_versions SET state = 'Published' WHERE id = {draft.Id}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, bypass.SqlState);
        await service.Review(draft.Id, draft.ContentDigest, "Synthetic test reviewer", "Fixture-only source and rubric review.");
        var mutation = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE learning.reference_versions SET summary = 'Changed after review' WHERE pack_version_id = {draft.Id}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, mutation.SqlState);
        var extra = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO learning.reference_versions (id,pack_version_id,key,title,url,section,source_version,checked_on,summary) VALUES ({Guid.NewGuid()}, {draft.Id}, 'extra-source', 'Extra source', 'https://example.test/source', 'Section', 'v1', CURRENT_DATE, 'Added after review')"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, extra.SqlState);
    }

    [Fact]
    public async Task Changed_variants_are_reachable_without_counting_one_family_twice()
    {
        using var factory = fixture.CreateFactory();
        using var client = await Client(factory);
        var owner = Guid.Parse(client.DefaultRequestHeaders.GetValues("X-Owner-Id").Single());
        var definition = Definition();
        await Publish(factory, definition);
        await using var scope = factory.Services.CreateAsyncScope();
        var publication = scope.ServiceProvider.GetRequiredService<LearningPublication>();
        var pack = await publication.Inspect(definition.VersionId("pack"));
        var runtime = scope.ServiceProvider.GetRequiredService<LearningRuntime>();
        var versions = new List<Guid>();
        for (var index = 0; index < 2; index++)
        {
            var started = await runtime.Start(owner, Guid.NewGuid(), new SessionSetup(3, pack.ConceptId, Types: [ExerciseType.Prediction]), default);
            var view = await runtime.Session(owner, started.SessionId, default);
            var item = Assert.Single(view.Items);
            versions.Add(item.ExerciseVersionId);
            var authored = definition.Scenarios.Single(x => definition.VersionId("exercise:" + x.Key) == item.ExerciseVersionId);
            await runtime.ItemAction(owner, view.Session.Id, item.Id, view.Session.Version, "attempts", new ItemCommand(Guid.NewGuid(), authored.Evaluation.Accepted[0]), default);
        }
        Assert.NotEqual(versions[0], versions[1]);
        Assert.Equal(1, Assert.Single(await runtime.Knowledge(owner, pack.ConceptId, default)).FamilyCount);
    }

    [Fact]
    public void First_pack_has_grounded_rubrics_valid_objective_answers_and_explicit_self_review()
    {
        var definition = FirstLearningPack.Load();
        definition.Validate(new DateOnly(2026, 11, 5));
        Assert.Equal(definition.Digest, ContentJson.Read<LearningPackDefinition>(ContentJson.Write(definition)).Digest);
        Assert.Equal(5, definition.Scenarios.Length);
        Assert.Equal(4, definition.Scenarios.Select(x => x.Family).Distinct().Count());
        Assert.Single(definition.Scenarios, x => x.Type == ExerciseType.Flashcard);
        foreach (var scenario in definition.Scenarios.Where(x => x.Type != ExerciseType.Flashcard))
            foreach (var answer in scenario.Evaluation.Accepted) Assert.Equal(1, Evaluator.Evaluate(definition.Exercise(scenario, Guid.NewGuid()), answer));
        var broken = definition with { References = [] };
        Assert.Throws<ArgumentException>(() => broken.Validate(new DateOnly(2026, 11, 5)));
    }
}
