using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class MaterialReadingIntegrationTests(PostgreSqlFixture fixture)
{
    [Fact]
    public void Registered_translations_share_identity_without_merging_other_articles()
    {
        var definitions = ReadingLibrary.Load().Packs;
        var english = definitions.First(pack => pack.Locale == "en");
        var russian = definitions.Single(pack => pack.Locale == "ru" && pack.ConceptKey == english.ConceptKey);
        (MaterialLocalization Material, LearningPackVersion Pack) Resource(LearningPackDefinition definition)
        {
            var pack = new LearningPackVersion { Id = definition.VersionId("pack"), Key = definition.Key, Revision = definition.Revision };
            return (new MaterialLocalization { Id = definition.VersionId("lesson"), PackVersionId = pack.Id }, pack);
        }
        var en = Resource(english); var ru = Resource(russian);
        Assert.Equal(ReadingMaterialIdentity.For(en.Material, en.Pack), ReadingMaterialIdentity.For(ru.Material, ru.Pack));
        var anotherArticle = new MaterialLocalization { ConceptId = en.Material.ConceptId, PackVersionId = en.Pack.Id };
        Assert.NotEqual(ReadingMaterialIdentity.For(en.Material, en.Pack), ReadingMaterialIdentity.For(anotherArticle, en.Pack));
        Assert.NotEqual(ReadingMaterialIdentity.For(new MaterialLocalization(), null), ReadingMaterialIdentity.For(new MaterialLocalization(), null));
    }
    private async Task<(Guid Owner, Concept First, Concept Second, MaterialLocalization Article, MaterialLocalization Alternative)> Seed()
    {
        using var factory = fixture.CreateFactory(); await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var user = UserAccount.Create($"reading-{Guid.NewGuid():N}@test.local", "Reader", "en", "en", "UTC", DateTimeOffset.UtcNow);
        var first = Concept.Create($"reading-{Guid.NewGuid():N}", "Cancellation", "Passing cancellation through asynchronous operations.", "en", ConceptDifficulty.Beginner, DateTimeOffset.UtcNow);
        var second = Concept.Create($"reading-{Guid.NewGuid():N}", "Async operations", "Asynchronous control flow.", "en", ConceptDifficulty.Beginner, DateTimeOffset.UtcNow);
        MaterialLocalization Material(string title) => new() { ConceptId = first.Id, BlocksJson = ContentJson.Write(new ContentBlock[] { new("heading", title), new("paragraph", "A specific explanation."), new("code", "await SaveAsync(token);", "csharp") }) };
        var article = Material("Cancellation in practice"); var alternative = Material("Another explanation");
        db.AddRange(user, first, second, article, alternative); await db.SaveChangesAsync();
        return (user.Id, first, second, article, alternative);
    }
    private static HttpClient Client(SenseiWebApplicationFactory factory, Guid owner, string role = "Editor")
    {
        var client = factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Owner-Id", owner.ToString()); client.DefaultRequestHeaders.Add("X-Test-Staff-Role", role); return client;
    }
    private static async Task<JsonElement> Body(HttpResponseMessage response) { response.EnsureSuccessStatusCode(); return await response.Content.ReadFromJsonAsync<JsonElement>(); }

    [Fact]
    public async Task Compact_profile_matches_full_history_across_retries_ties_and_the_twenty_event_boundary()
    {
        var data = await Seed();
        var other = await Seed();
        using var factory = fixture.CreateFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var evidence = new List<PracticeEvidence>();
        var start = DateTimeOffset.FromUnixTimeSeconds(1700000000);
        for (var i = 0; i < 51; i++)
        {
            var run = new PracticeRun { OwnerId = i == 50 ? other.Owner : data.Owner,
                CreatedAt = start.AddSeconds(i / 3), DefinitionJson = """{"title":"Saved title"}""" };
            var result = new PracticeEvidence { OwnerId = run.OwnerId, RunId = run.Id, ReceivedAt = run.CreatedAt,
                ConceptId = i == 0 ? data.Second.Id : data.First.Id, Family = $"case-{i % 23}",
                Weight = i % 2 == 0 ? 1 : .5, Score = i % 3 == 0 ? 0 : 1 };
            db.AddRange(run, result);
            if (result.OwnerId == data.Owner) evidence.Add(result);
        }
        await db.SaveChangesAsync();
        using var client = Client(factory, data.Owner);
        var full = await Body(await client.GetAsync("/api/v1/profile"));
        var home = await Body(await client.GetAsync("/api/v1/profile?view=dashboard"));
        var header = await Body(await client.GetAsync("/api/v1/profile?view=header"));
        Assert.Equal(full.GetProperty("account").GetRawText(), header.GetProperty("account").GetRawText());
        Assert.Single(header.EnumerateObject());
        Assert.False(home.TryGetProperty("topics", out _));
        Assert.Equal(2, home.GetProperty("statistics").GetProperty("assessedTopics").GetInt32());
        foreach (var field in new[] { "assessedTopics", "codeChecks" })
            Assert.Equal(full.GetProperty("statistics").GetProperty(field).GetInt32(), home.GetProperty("statistics").GetProperty(field).GetInt32());
        foreach (var group in evidence.GroupBy(x => x.ConceptId))
        {
            var topic = full.GetProperty("topics").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == group.Key);
            Assert.Equal(PracticeEstimatePolicy.Estimate(group), topic.GetProperty("estimate").GetDouble());
            Assert.Equal(PracticeEstimatePolicy.Counted(group).Length, topic.GetProperty("learningFamilies").GetInt32());
        }
        var changes = home.GetProperty("recentChanges");
        Assert.Equal(20, changes.GetArrayLength());
        Assert.Equal(full.GetProperty("recentChanges").GetRawText(), changes.GetRawText());
        foreach (var change in changes.EnumerateArray())
        {
            Assert.Equal("Saved title", change.GetProperty("title").GetString());
            var result = evidence.Single(x => x.Id == change.GetProperty("id").GetGuid());
            var history = evidence.Where(x => x.ConceptId == result.ConceptId);
            var impact = change.GetProperty("impacts")[0];
            Assert.Equal(PracticeEstimatePolicy.Estimate(history.Where(x => x.ReceivedAt < result.ReceivedAt)), impact.GetProperty("before").GetDouble());
            Assert.Equal(PracticeEstimatePolicy.Estimate(history.Where(x => x.ReceivedAt <= result.ReceivedAt)), impact.GetProperty("after").GetDouble());
        }
    }

    [Fact]
    public async Task Reading_state_is_owner_bound_persistent_and_does_not_create_knowledge()
    {
        var data = await Seed(); using var factory = fixture.CreateFactory(); using var client = Client(factory, data.Owner);
        var path = $"/api/v1/learning/reading-materials/{data.Article.Id}";
        var initial = await Body(await client.GetAsync(path)); Assert.Equal(0, initial.GetProperty("material").GetProperty("reading").GetProperty("version").GetInt32());
        var open = new { operationId = Guid.NewGuid(), materialVersionId = data.Article.Id };
        await Body(await client.PostAsJsonAsync("/api/v1/learning/material-views", open));
        await Body(await client.PostAsJsonAsync("/api/v1/learning/material-views", open));
        var opened = (await Body(await client.GetAsync(path))).GetProperty("material").GetProperty("reading");
        Assert.Equal(1, opened.GetProperty("version").GetInt32()); Assert.False(opened.GetProperty("isRead").GetBoolean());
        await Body(await client.PutAsJsonAsync(path + "/state", new ReadingChange("read", 1, true)));
        await Body(await client.PutAsJsonAsync(path + "/state", new ReadingChange("bookmark", 2, true)));
        await Body(await client.PutAsJsonAsync(path + "/state", new ReadingChange("position", 3, BlockIndex: 2)));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.PutAsJsonAsync(path + "/state", new ReadingChange("read", 1, false))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path + "/state", new ReadingChange("position", 4, BlockIndex: 300))).StatusCode);
        using var restarted = fixture.CreateFactory(); using var reader = Client(restarted, data.Owner);
        var saved = (await Body(await reader.GetAsync(path))).GetProperty("material").GetProperty("reading");
        Assert.True(saved.GetProperty("isRead").GetBoolean()); Assert.True(saved.GetProperty("isBookmarked").GetBoolean()); Assert.Equal(2, saved.GetProperty("blockIndex").GetInt32());
        var other = await Seed(); using var otherClient = Client(factory, other.Owner);
        var isolated = (await Body(await otherClient.GetAsync(path))).GetProperty("material").GetProperty("reading");
        Assert.Equal(0, isolated.GetProperty("version").GetInt32()); Assert.False(isolated.GetProperty("isRead").GetBoolean());
        var profile = await Body(await client.GetAsync("/api/v1/profile"));
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("topics").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == data.First.Id).GetProperty("estimate").ValueKind);
        await using var scope = factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.Equal(1, await db.Set<LearningEvent>().CountAsync(x => x.OwnerId == data.Owner && x.MaterialVersionId == data.Article.Id));
    }

    [Fact]
    public async Task Multiple_materials_and_shared_concepts_are_discoverable_without_learner_authoring()
    {
        var data = await Seed(); using var factory = fixture.CreateFactory(); using var editor = Client(factory, data.Owner);
        var path = $"/api/v1/learning/reading-materials/{data.Article.Id}/concepts";
        Assert.Equal(HttpStatusCode.OK, (await editor.PutAsJsonAsync(path, new { conceptIds = new[] { data.First.Id, data.Second.Id } })).StatusCode);
        var first = await Body(await editor.GetAsync($"/api/v1/learning/reading-materials/?conceptId={data.First.Id}")); Assert.Equal(2, first.GetArrayLength());
        var second = await Body(await editor.GetAsync($"/api/v1/learning/reading-materials/?conceptId={data.Second.Id}")); Assert.Single(second.EnumerateArray());
        Assert.Equal(2, second[0].GetProperty("concepts").GetArrayLength());
        var topic = await Body(await editor.GetAsync($"/api/v1/learning/topics/{data.Second.Id}")); Assert.Contains(data.Article.Id, topic.GetProperty("materialVersions").EnumerateArray().Select(x => x.GetGuid()));
        using var learner = Client(factory, data.Owner, "Learner");
        Assert.Equal(HttpStatusCode.Forbidden, (await learner.PutAsJsonAsync(path, new { conceptIds = new[] { data.First.Id } })).StatusCode);
    }

    [Fact]
    public async Task Localizations_share_a_database_material_and_concept_links_but_keep_their_text_and_reading()
    {
        var data = await Seed(); using var factory = fixture.CreateFactory();
        var russian = new MaterialLocalization { MaterialId = data.Article.MaterialId, ConceptId = data.First.Id, Locale = "ru", BlocksJson = ContentJson.Write(new ContentBlock[] { new("heading", "Русский перевод") }) };
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>(); db.Add(russian); await db.SaveChangesAsync();
            Assert.NotEqual(data.Article.MaterialId, data.Alternative.MaterialId);
            Assert.Equal(2, await db.Set<MaterialLocalization>().CountAsync(x => x.MaterialId == data.Article.MaterialId));
            Assert.Equal(1, await db.Set<LearningMaterial>().CountAsync(x => x.Id == data.Article.MaterialId));
        }
        using var editor = Client(factory, data.Owner);
        await Body(await editor.PutAsJsonAsync($"/api/v1/learning/reading-materials/{data.Article.Id}/concepts", new { conceptIds = new[] { data.First.Id, data.Second.Id } }));
        await Body(await editor.PutAsJsonAsync($"/api/v1/learning/reading-materials/{data.Article.Id}/state", new ReadingChange("bookmark", 0, true)));
        var enDetail = await Body(await editor.GetAsync($"/api/v1/learning/reading-materials/{data.Article.Id}"));
        var en = enDetail.GetProperty("material");
        var ruDetail = await Body(await editor.GetAsync($"/api/v1/learning/reading-materials/{russian.Id}"));
        var ru = ruDetail.GetProperty("material");
        Assert.Equal(en.GetProperty("materialId").GetGuid(), ru.GetProperty("materialId").GetGuid());
        Assert.Equal(en.GetProperty("translationGroup").GetString(), ru.GetProperty("translationGroup").GetString());
        Assert.Equal(2, ru.GetProperty("concepts").GetArrayLength());
        var catalogue = (await Body(await editor.GetAsync("/api/v1/learning/reading-catalogue"))).GetProperty("materials");
        var list = await Body(await editor.GetAsync($"/api/v1/learning/reading-materials/?conceptId={data.First.Id}"));
        foreach (var (detail, id, count) in new[] { (enDetail, data.Article.Id, 3), (ruDetail, russian.Id, 1) })
        {
            Assert.Equal(count, detail.GetProperty("blocks").GetArrayLength());
            Assert.Equal(count, detail.GetProperty("material").GetProperty("blockCount").GetInt32());
            foreach (var cards in new[] { catalogue, list })
            {
                var card = cards.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
                Assert.Equal(count, card.GetProperty("blockCount").GetInt32());
                Assert.False(card.TryGetProperty("blocks", out _));
                Assert.DoesNotContain("await SaveAsync(token);", card.GetRawText());
            }
        }
        Assert.False(ru.GetProperty("reading").GetProperty("isBookmarked").GetBoolean());
        Assert.Equal("Русский перевод", ruDetail.GetProperty("blocks")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Published_material_text_is_edited_in_place_and_saved_positions_remain_valid()
    {
        var data = await Seed(); using var factory = fixture.CreateFactory();
        var definition = ReadingLibrary.Load().Packs.First(x => x.Locale == "en") with { Key = $"text-edit-{Guid.NewGuid():N}", MaterialKey = $"text-edit-{Guid.NewGuid():N}" };
        var id = definition.VersionId("lesson"); Guid parent; int count;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<LearningPublication>();
            var draft = await service.Install(definition);
            await service.Review(draft.Id, draft.ContentDigest, "Test editor", "Synthetic fixture review.");
            await service.Publish(draft.Id, draft.ContentDigest);
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            parent = (await db.Set<MaterialLocalization>().SingleAsync(x => x.Id == id)).MaterialId;
            count = await db.Set<MaterialLocalization>().CountAsync(x => x.MaterialId == parent);
        }
        using var editor = Client(factory, data.Owner);
        var path = $"/api/v1/learning/reading-materials/{id}";
        await Body(await editor.PutAsJsonAsync(path + "/state", new ReadingChange("read", 0, true)));
        await Body(await editor.PutAsJsonAsync(path + "/state", new ReadingChange("bookmark", 1, true)));
        await Body(await editor.PutAsJsonAsync(path + "/state", new ReadingChange("position", 2, BlockIndex: 2)));
        var body = new { blocks = new ContentBlock[] { new("heading", "Updated article") } };
        using var learner = Client(factory, data.Owner, "Learner");
        Assert.Equal(HttpStatusCode.Forbidden, (await learner.PutAsJsonAsync(path + "/content", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await editor.PutAsJsonAsync(path + "/content", new { blocks = Array.Empty<ContentBlock>() })).StatusCode);
        await Body(await editor.PutAsJsonAsync(path + "/content", body));
        var detail = await Body(await editor.GetAsync(path));
        Assert.Equal(id, detail.GetProperty("material").GetProperty("id").GetGuid());
        Assert.Equal(parent, detail.GetProperty("material").GetProperty("materialId").GetGuid());
        Assert.Equal("Updated article", detail.GetProperty("blocks")[0].GetProperty("text").GetString());
        var reading = detail.GetProperty("material").GetProperty("reading");
        Assert.True(reading.GetProperty("isRead").GetBoolean()); Assert.True(reading.GetProperty("isBookmarked").GetBoolean());
        Assert.Equal(0, reading.GetProperty("blockIndex").GetInt32()); Assert.Equal(4, reading.GetProperty("version").GetInt32());
        await using var final = factory.Services.CreateAsyncScope(); var database = final.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.Equal(count, await database.Set<MaterialLocalization>().CountAsync(x => x.MaterialId == parent));
    }

    [Fact]
    public async Task Unpublished_and_unavailable_materials_stay_out_of_the_reading_catalogue()
    {
        var data = await Seed(); using var factory = fixture.CreateFactory();
        Guid draftId, withdrawnId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var pack = new LearningPackVersion { Id = Guid.NewGuid(), Key = $"draft-{Guid.NewGuid():N}", ConceptId = data.First.Id, Title = "Draft", Revision = 1, ContentDigest = new string('A', 64) };
            var draft = new MaterialLocalization { ConceptId = data.First.Id, PackVersionId = pack.Id, BlocksJson = data.Article.BlocksJson }; draftId = draft.Id;
            var withdrawnPack = new LearningPackVersion { Id = Guid.NewGuid(), Key = $"withdrawn-{Guid.NewGuid():N}", ConceptId = data.First.Id, Title = "Withdrawn", Revision = 1, ContentDigest = new string('B', 64), CreatedAt = DateTimeOffset.UtcNow.AddDays(-1) };
            var withdrawn = new MaterialLocalization { ConceptId = data.First.Id, PackVersionId = withdrawnPack.Id, BlocksJson = data.Article.BlocksJson }; withdrawnId = withdrawn.Id;
            db.AddRange(pack, draft, withdrawnPack, withdrawn); (await db.Set<MaterialLocalization>().SingleAsync(x => x.Id == data.Alternative.Id)).Available = false; await db.SaveChangesAsync();
            withdrawnPack.Review(withdrawnPack.ContentDigest, "Test editor", "Isolated publication-boundary fixture", DateTimeOffset.UtcNow.AddHours(-2));
            await db.SaveChangesAsync();
            withdrawnPack.Publish(withdrawnPack.ContentDigest, DateTimeOffset.UtcNow.AddHours(-1));
            await db.SaveChangesAsync();
            withdrawnPack.Withdraw(withdrawnPack.Version, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }
        using var reader = Client(factory, data.Owner);
        var materials = await Body(await reader.GetAsync($"/api/v1/learning/reading-materials/?conceptId={data.First.Id}")); Assert.Single(materials.EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync($"/api/v1/learning/reading-materials/{draftId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync($"/api/v1/learning/reading-materials/{withdrawnId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.PutAsJsonAsync($"/api/v1/learning/reading-materials/{withdrawnId}/state", new ReadingChange("read", 0, true))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.PutAsJsonAsync($"/api/v1/learning/reading-materials/{draftId}/state", new ReadingChange("read", 0, true))).StatusCode);
    }
}
