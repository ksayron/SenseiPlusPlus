using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class CurriculumIntegrationTests(PostgreSqlFixture fixture)
{
    private static CurriculumBundle SyntheticBundle()
    {
        var source = EngineeringCurriculum.Load();
        var prefix = "ct-" + Guid.NewGuid().ToString("N")[..8] + "-";
        return new(source.Definition with
        {
            Key = prefix + source.Definition.Key,
            Stages = source.Definition.Stages.Select(s => s with
            {
                PackKey = prefix + s.PackKey, Prerequisites = s.Prerequisites.Select(p => prefix + p).ToArray()
            }).ToArray()
        }, source.Packs.Select(p => p with { Key = prefix + p.Key, ConceptKey = prefix + p.ConceptKey }).ToArray());
    }

    [Fact]
    public void Authored_curriculum_has_valid_content_prerequisites_and_answer_contracts()
    {
        var bundle = EngineeringCurriculum.Load();
        bundle.Validate(new DateOnly(2026, 11, 17));
        Assert.Equal(23, bundle.Packs.Length);
        Assert.Equal(138, bundle.Packs.Sum(p => p.Scenarios.Length));
        Assert.Contains(bundle.Packs, p => p.Difficulty == ConceptDifficulty.Beginner);
        Assert.Contains(bundle.Packs, p => p.Difficulty == ConceptDifficulty.Advanced);
        foreach (var pack in bundle.Packs)
        {
            Assert.Equal(Enum.GetValues<ExerciseType>().Order(), pack.Scenarios.Select(s => s.Type).Order());
            foreach (var scenario in pack.Scenarios.Where(s => s.Type != ExerciseType.Flashcard))
            {
                var exercise = pack.Exercise(scenario, Guid.NewGuid());
                foreach (var accepted in scenario.Evaluation.Accepted) Assert.Equal(1, Evaluator.Evaluate(exercise, accepted));
                if (scenario.Type == ExerciseType.Prediction)
                {
                    var correct = scenario.Evaluation.Accepted[0].Selected.Single();
                    foreach (var wrong in scenario.Interaction.Choices.Where(c => c.Id != correct))
                        Assert.Equal(0, Evaluator.Evaluate(exercise, new Answer([wrong.Id])));
                }
            }
        }
        Assert.Contains(bundle.Packs.SelectMany(p => p.Scenarios), s => s.Type == ExerciseType.BugSpotting && s.Evaluation.Accepted.Any(a => a.NoIssue));
    }

    [Fact]
    public void Difficulty_extension_preserves_the_existing_immutable_pack_digest()
    {
        var legacy = FirstLearningPack.Load();
        Assert.Equal("A75D70A587C3D589ABED38868258EEBC26ED514052AA3A9523757CE1EACD57F6", legacy.Digest);
        Assert.DoesNotContain("difficulty", ContentJson.Write(legacy));
        Assert.All(legacy.Scenarios, s => Assert.Equal(ConceptDifficulty.Intermediate, legacy.Exercise(s, Guid.NewGuid()).Difficulty));
    }

    [Fact]
    public void Demo_revision_retains_the_entire_original_catalog_and_builds_a_beginner_chain()
    {
        var original = EngineeringCurriculum.Load(1);
        Assert.Equal("486F0AA57118E39BEF74B10BB5ED9DB53F7F0FF43AFF35C691236FC7AFF58C58", original.Digest);
        var current = EngineeringCurriculum.Load();
        var demo = EngineeringCurriculum.LoadBeginnerDemo();
        demo.Validate(new(2026, 11, 17));
        Assert.Equal(current.Packs.Take(5).Select(p => p.Digest), demo.Packs.Select(p => p.Digest));
        Assert.NotEqual(current.RoadmapId, demo.RoadmapId);
        Assert.Equal(new[] { "cse-first-program", "cse-expressions-values", "cse-decisions-loops", "cse-methods-results", "cse-values-null" },
            current.Packs.Take(5).Select(p => p.Key));
        Assert.Empty(current.Definition.Stages[0].Prerequisites);
        for (var i = 1; i < 5; i++) Assert.Equal(new[] { current.Packs[i - 1].Key }, current.Definition.Stages[i].Prerequisites);
        foreach (var key in new[] { "cse-first-program", "cse-values-null", "cse-async-cancellation", "cse-messaging-idempotency" })
        {
            var before = original.Packs.Single(p => p.Key == key);
            var after = current.Packs.Single(p => p.Key == key);
            Assert.Equal(2, after.Revision);
            Assert.NotEqual(before.VersionId("pack"), after.VersionId("pack"));
            Assert.NotEqual(before.Digest, after.Digest);
            Assert.Equal(before.ConceptKey, after.ConceptKey);
        }
    }

    [Fact]
    public async Task Published_revision_updates_topic_metadata_but_a_draft_or_older_publication_does_not()
    {
        using var factory = fixture.CreateFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var publication = scope.ServiceProvider.GetRequiredService<LearningPublication>();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var key = "revision-topic-" + Guid.NewGuid().ToString("N");
        var original = EngineeringCurriculum.Load(1).Packs[0] with { Key = key, ConceptKey = key };
        var old = await publication.Install(original);
        await publication.Review(old.Id, old.ContentDigest, "Synthetic revision fixture", "Test-only review of a renamed copy; no approval of distributed originals.");
        await publication.Publish(old.Id, old.ContentDigest);
        var updated = EngineeringCurriculum.Load().Packs[0] with { Key = key, ConceptKey = key };
        var draft = await publication.Install(updated);
        Assert.Equal(original.ConceptName, (await db.Set<Concept>().SingleAsync(c => c.Id == old.ConceptId)).Name);
        await publication.Review(draft.Id, draft.ContentDigest, "Synthetic revision fixture", "Test-only review of the corrected copy's title and discovery metadata.");
        await publication.Publish(draft.Id, draft.ContentDigest);
        var latestName = updated.ConceptName;
        Assert.Equal(latestName, (await db.Set<Concept>().SingleAsync(c => c.Id == old.ConceptId)).Name);
        // Publishing a lower revision later must not roll the discovery title back.
        var future = updated with { Revision = 4, ConceptName = "Future published title" };
        var futurePack = await publication.Install(future);
        await publication.Review(futurePack.Id, futurePack.ContentDigest, "Synthetic revision fixture", "Test-only out-of-order publication scenario.");
        await publication.Publish(futurePack.Id, futurePack.ContentDigest);
        var middle = updated with { Revision = 3, ConceptName = "Older title published later" };
        var middlePack = await publication.Install(middle);
        await publication.Review(middlePack.Id, middlePack.ContentDigest, "Synthetic revision fixture", "Test-only out-of-order publication scenario.");
        await publication.Publish(middlePack.Id, middlePack.ContentDigest);
        Assert.Equal(future.ConceptName, (await db.Set<Concept>().SingleAsync(c => c.Id == old.ConceptId)).Name);
        Assert.Equal(original.Digest, (await publication.Inspect(old.Id)).ContentDigest);
    }

    [Fact]
    public void Curriculum_rejects_forward_dependencies_and_binds_content_into_its_identity()
    {
        var bundle = EngineeringCurriculum.Load();
        var stages = bundle.Definition.Stages.ToArray();
        stages[0] = stages[0] with { Prerequisites = [stages[^1].PackKey] };
        Assert.Throws<ArgumentException>(() => (bundle with { Definition = bundle.Definition with { Stages = stages } }).Validate(new(2026, 11, 16)));
        var changed = bundle.Packs.ToArray();
        changed[0] = changed[0] with { Title = "A changed authored lesson" };
        Assert.NotEqual(bundle.Digest, (bundle with { Packs = changed }).Digest);
        Assert.NotEqual(bundle.RoadmapId, (bundle with { Packs = changed }).RoadmapId);
    }

    [Fact]
    public async Task Draft_install_is_resumable_hidden_and_cannot_activate_a_learner_roadmap()
    {
        using var factory = fixture.CreateFactory();
        var bundle = SyntheticBundle();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<LearningCurriculum>();
        var first = await service.Install(bundle);
        var second = await service.Install(bundle);
        Assert.Equal(first.Select(p => p.Id), second.Select(p => p.Id));
        Assert.All(second, p => Assert.Equal(PublicationState.Draft, p.State));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Activate(bundle, bundle.Digest));
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<RoadmapVersion>().AnyAsync(r => r.Id == bundle.RoadmapId));
        var ids = first.Select(p => p.Id).ToArray();
        Assert.Equal(138, await db.Set<ExerciseVersion>().CountAsync(e => e.PackVersionId != null && ids.Contains(e.PackVersionId.Value)));
        var beginner = await db.Set<Concept>().SingleAsync(c => c.Id == first[0].ConceptId);
        Assert.Equal(ConceptDifficulty.Beginner, beginner.Difficulty);
    }

    [Fact]
    public async Task Only_exact_published_packs_activate_an_idempotent_roadmap_with_available_families()
    {
        using var factory = fixture.CreateFactory();
        var bundle = SyntheticBundle();
        await using var scope = factory.Services.CreateAsyncScope();
        var curriculum = scope.ServiceProvider.GetRequiredService<LearningCurriculum>();
        var publication = scope.ServiceProvider.GetRequiredService<LearningPublication>();
        var installed = await curriculum.Install(bundle);
        // Synthetic keys in a disposable database: no review of the distributed originals is asserted.
        foreach (var pack in installed)
        {
            await publication.Review(pack.Id, pack.ContentDigest, "Synthetic curriculum test", "Fixture-only publication to exercise the exact review gate and learner integration.");
            await publication.Publish(pack.Id, pack.ContentDigest);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => curriculum.Activate(bundle, new string('0', 64)));
        var roadmap = await curriculum.Activate(bundle, bundle.Digest);
        Assert.Equal(roadmap.Id, (await curriculum.Activate(bundle, bundle.Digest)).Id);
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.Equal(23, await db.Set<RoadmapStage>().CountAsync(s => s.RoadmapVersionId == roadmap.Id));
        var conceptIds = installed.Select(p => p.ConceptId).ToArray();
        Assert.Equal(bundle.Definition.Stages.Sum(s => s.Prerequisites.Length), await db.Set<ConceptRelation>().CountAsync(r => r.Kind == RelationKind.Prerequisite && conceptIds.Contains(r.SourceId) && conceptIds.Contains(r.TargetId)));

        using var client = factory.CreateClient();
        var created = await client.PostAsJsonAsync("/api/v1/identity/users", new { email = $"curriculum-{Guid.NewGuid():N}@example.test", displayName = "Curriculum fixture", uiLocale = "en", answerLanguage = "en", timeZone = "UTC" });
        created.EnsureSuccessStatusCode();
        var owner = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        client.DefaultRequestHeaders.Add("X-Owner-Id", owner.ToString());
        foreach (var conceptId in new[] { installed[0].ConceptId, installed[^1].ConceptId })
        {
            // Test the curriculum's selectable families independently of the retired client protocol.
            var selection = await scope.ServiceProvider.GetRequiredService<LearningRuntime>().Preview(owner, new SessionSetup(5, conceptId), default);
            Assert.Equal(5, selection.ActualCount);
            using var retired = await client.PostAsJsonAsync("/api/v1/learning/session-previews", new SessionSetup(5, conceptId), ContentJson.Options);
            Assert.Equal(HttpStatusCode.Gone, retired.StatusCode);
            Assert.Equal("practice_schema_retired", (await retired.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
        var map = await client.GetAsync($"/api/v1/learning/roadmaps/{roadmap.Id}");
        Assert.Equal(HttpStatusCode.OK, map.StatusCode);
        var view = await map.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(23, view.GetProperty("stages").GetArrayLength());
        Assert.All(view.GetProperty("stages").EnumerateArray(), s => Assert.True(s.GetProperty("availableFamilies").GetInt32() >= 3));
    }
}
