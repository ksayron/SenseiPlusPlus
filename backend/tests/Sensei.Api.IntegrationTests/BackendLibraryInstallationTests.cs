using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class BackendLibraryInstallationTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task Expansion_is_additive_idempotent_and_shared_articles_keep_owner_state()
    {
        using var factory = fixture.CreateFactory();
        var bundle = ReadingLibrary.Load();
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ReadingLibraryInstaller>().Install(bundle);

        Guid owner, materialId, readingId, extraId;
        Dictionary<string, Guid> beforeConcepts;
        Dictionary<Guid, string> beforeMaterials;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            beforeConcepts = await db.Set<Concept>().ToDictionaryAsync(x => x.Key, x => x.Id);
            beforeMaterials = await db.Set<MaterialLocalization>().ToDictionaryAsync(x => x.Id, x => x.BlocksJson);
            var original = bundle.Packs.First();
            materialId = original.VersionId("lesson");
            var localized = await db.Set<MaterialLocalization>().SingleAsync(x => x.Id == materialId);
            var account = UserAccount.Create($"backend-library-{Guid.NewGuid():N}@test.local", "Library fixture", "ru", "ru", "UTC", DateTimeOffset.UtcNow);
            owner = account.Id;
            var extra = Concept.Create($"independent-{Guid.NewGuid():N}", "Independent staff concept", "Preserved additional association.", "en", ConceptDifficulty.Beginner, DateTimeOffset.UtcNow);
            extraId = extra.Id;
            var reading = new MaterialReading { OwnerId = owner, MaterialVersionId = materialId, IsRead = true, IsBookmarked = true, BlockIndex = 2, Version = 3 };
            readingId = reading.Id;
            db.AddRange(account, extra, reading,
                new MaterialConcept { MaterialId = localized.MaterialId, ConceptId = extraId },
                new KnowledgeState { OwnerId = owner, ConceptId = beforeConcepts[original.ConceptKey], Estimate = .625, UpdatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ReadingLibraryInstaller>().Install(bundle);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            foreach (var (key, id) in beforeConcepts)
                Assert.Equal(id, (await db.Set<Concept>().SingleAsync(x => x.Key == key)).Id);
            var materials = await db.Set<MaterialLocalization>().ToDictionaryAsync(x => x.Id, x => x.BlocksJson);
            Assert.Equal(beforeMaterials.Count, materials.Count);
            foreach (var (id, text) in beforeMaterials) Assert.Equal(text, materials[id]);
            var reading = await db.Set<MaterialReading>().SingleAsync(x => x.Id == readingId);
            Assert.True(reading.IsRead); Assert.True(reading.IsBookmarked); Assert.Equal(2, reading.BlockIndex); Assert.Equal(3, reading.Version);
            Assert.Equal(.625, (await db.Set<KnowledgeState>().SingleAsync(x => x.OwnerId == owner)).Estimate);
            Assert.True(await db.Set<MaterialConcept>().AnyAsync(x => x.ConceptId == extraId));

            // Publish renamed synthetic copies only, in the disposable test DB.
            var original = bundle.Packs.First(x => x.Key == "backend-reading-sql-joins-en");
            var definition = original with { Key = "synthetic-" + original.Key, MaterialKey = "synthetic:backend-sql-joins" };
            var publication = scope.ServiceProvider.GetRequiredService<LearningPublication>();
            var draft = await publication.Install(definition);
            await publication.Review(draft.Id, draft.ContentDigest, "Synthetic source fixture", "Exercises shared source discovery in a disposable database only.");
            await publication.Publish(draft.Id, draft.ContentDigest, updateConceptMetadata: false);
            var runtime = scope.ServiceProvider.GetRequiredService<LearningRuntime>();
            var linked = bundle.Associations!.Single(x => x.PackKey == original.Key).ConceptKeys;
            await runtime.LinkMaterialConcepts(definition.VersionId("lesson"), linked.Select(key => beforeConcepts[key]).ToArray(), default);
            foreach (var key in linked)
                Assert.Contains(await runtime.ReadingMaterials(owner, default, beforeConcepts[key]), card => card.Id == definition.VersionId("lesson"));
            Assert.Equal(.625, (await db.Set<KnowledgeState>().SingleAsync(x => x.OwnerId == owner)).Estimate);
        }
    }
}
