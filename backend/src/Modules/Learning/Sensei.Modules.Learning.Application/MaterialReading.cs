using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public sealed record ReadingState(DateTimeOffset? LastOpenedAt, bool IsRead, bool IsBookmarked, int BlockIndex, int Version);
public sealed record MaterialConceptInfo(Guid Id, string Key, string Name, string Description);
public sealed record ReadingCard(Guid Id, string Title, string Summary, string Locale, MaterialConceptInfo[] Concepts, ReadingState Reading, string TranslationGroup, Guid MaterialId);
public sealed record ReadingDetail(ReadingCard Material, ContentBlock[] Blocks);
public sealed record ReadingChange(string Action, int Version, bool? Value = null, int? BlockIndex = null);

public sealed partial class LearningRuntime
{
    private static ReadingState ReadingSnapshot(MaterialReading? state) => state is null ? new(null, false, false, 0, 0)
        : new(state.LastOpenedAt, state.IsRead, state.IsBookmarked, state.BlockIndex, state.Version);

    public async Task<ReadingCard[]> ReadingMaterials(Guid owner, CancellationToken ct, Guid? concept = null)
    {
        var packs = await store.Read<LearningPackVersion>(_ => true, ct);
        var published = packs.Where(x => x.State == PublicationState.Published && x.WithdrawnAt == null)
            .GroupBy(x => new { x.Key, x.Locale }).Select(g => g.OrderByDescending(x => x.Revision).First().Id).ToHashSet();
        var concepts = await store.Read<Concept>(x => x.IsActive, ct);
        var active = concepts.Select(x => x.Id).ToHashSet();
        var materials = await store.Read<MaterialLocalization>(x => x.Available && active.Contains(x.ConceptId) && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value)), ct);
        var links = await store.Read<MaterialConcept>(_ => true, ct);
        var states = await store.Read<MaterialReading>(x => x.OwnerId == owner, ct);
        return materials.Select(material => Card(material, concepts, links, states.SingleOrDefault(x => x.MaterialVersionId == material.Id), packs.SingleOrDefault(x => x.Id == material.PackVersionId)))
            .Where(card => concept is null || card.Concepts.Any(c => c.Id == concept)).OrderBy(x => x.Title).ThenBy(x => x.Id).ToArray();
    }

    private static ReadingCard Card(MaterialLocalization material, Concept[] concepts, MaterialConcept[] links, MaterialReading? state, LearningPackVersion? pack)
    {
        var blocks = ContentJson.Read<ContentBlock[]>(material.BlocksJson);
        var ids = links.Where(x => x.MaterialId == material.MaterialId).Select(x => x.ConceptId).Append(material.ConceptId).ToHashSet();
        var related = concepts.Where(x => ids.Contains(x.Id)).Select(x => new MaterialConceptInfo(x.Id, x.Key, x.Name, x.Description)).ToArray();
        return new(material.Id, blocks.FirstOrDefault(x => x.Kind == "heading")?.Text ?? related.FirstOrDefault()?.Name ?? "Material",
            blocks.FirstOrDefault(x => x.Kind == "paragraph")?.Text ?? "", material.Locale, related, ReadingSnapshot(state), ReadingMaterialIdentity.For(material, pack), material.MaterialId);
    }

    public async Task<ReadingDetail> ReadingMaterial(Guid owner, Guid id, CancellationToken ct)
    {
        var material = await PublishedMaterial(id, ct, owner);
        var concepts = await store.Read<Concept>(x => x.IsActive, ct);
        var links = await store.Read<MaterialConcept>(x => x.MaterialId == material.MaterialId, ct);
        var state = (await store.Read<MaterialReading>(x => x.OwnerId == owner && x.MaterialVersionId == id, ct)).SingleOrDefault();
        if (material.SchemaVersion != 1) throw new ArgumentException("Unsupported material schema.");
        var blocks = ContentJson.Read<ContentBlock[]>(material.BlocksJson);
        ContentValidation.Blocks(blocks);
        var pack = material.PackVersionId is { } packId ? await Required<LearningPackVersion>(x => x.Id == packId, ct) : null;
        return new(Card(material, concepts, links, state, pack), blocks);
    }

    public Task<ReadingState> ChangeReading(Guid owner, Guid id, ReadingChange change, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync($"material-text:{id}", ct);
        var material = await PublishedMaterial(id, ct, owner);
        var length = ContentJson.Read<ContentBlock[]>(material.BlocksJson).Length;
        if (change.Action is not ("read" or "bookmark" or "position") || change.Version < 0 ||
            (change.Action is "read" or "bookmark" && change.Value is null) ||
            (change.Action == "position" && (change.BlockIndex is null || change.BlockIndex < 0 || change.BlockIndex >= length)))
            throw new ArgumentException("Invalid reading state.");
        await tx.LockAsync($"reading:{owner}:{id}", ct);
        var state = (await store.Read<MaterialReading>(x => x.OwnerId == owner && x.MaterialVersionId == id, ct)).SingleOrDefault();
        VersionPrecondition.RequireCurrent(state?.Version ?? 0, change.Version);
        if (state is null) { state = new MaterialReading { OwnerId = owner, MaterialVersionId = id, Version = 0 }; store.Add(state); }
        if (change.Action == "read") state.IsRead = change.Value!.Value;
        if (change.Action == "bookmark") state.IsBookmarked = change.Value!.Value;
        if (change.Action == "position") state.BlockIndex = change.BlockIndex!.Value;
        state.Version++;
        return ReadingSnapshot(state);
    }, ct);

    private async Task RecordReadingOpen(Guid owner, Guid material, CancellationToken ct)
    {
        await tx.LockAsync($"material-text:{material}", ct);
        await tx.LockAsync($"reading:{owner}:{material}", ct);
        var state = (await store.Read<MaterialReading>(x => x.OwnerId == owner && x.MaterialVersionId == material, ct)).SingleOrDefault();
        if (state is null) { state = new MaterialReading { OwnerId = owner, MaterialVersionId = material, Version = 0 }; store.Add(state); }
        state.LastOpenedAt = clock.GetUtcNow(); state.Version++;
    }

    public Task<Guid[]> LinkMaterialConcepts(Guid material, Guid[] ids, CancellationToken ct) => tx.RunAsync(async () =>
    {
        var resource = await Required<MaterialLocalization>(x => x.Id == material, ct);
        await tx.LockAsync($"material-concepts:{resource.MaterialId}", ct);
        if (ids is null || ids.Length > 32 || ids.Any(id => id == Guid.Empty)) throw new ArgumentException("Invalid material concepts.");
        var requested = ids.Append(resource.ConceptId).Distinct().ToArray();
        if ((await store.Read<Concept>(x => requested.Contains(x.Id) && x.IsActive, ct)).Length != requested.Length) throw new ArgumentException("Unknown concept.");
        var existing = await store.Read<MaterialConcept>(x => x.MaterialId == resource.MaterialId, ct);
        foreach (var link in existing.Where(x => !requested.Contains(x.ConceptId))) store.Remove(link);
        foreach (var id in requested.Where(id => existing.All(x => x.ConceptId != id))) store.Add(new MaterialConcept { MaterialId = resource.MaterialId, ConceptId = id });
        return requested;
    }, ct);

    public Task<Guid> UpdateMaterialText(Guid id, ContentBlock[] blocks, CancellationToken ct) => tx.RunAsync(async () =>
    {
        if (blocks is not { Length: > 0 and <= 2000 } || ContentJson.Write(blocks).Length > 2_000_000) throw new ArgumentException("Invalid material text.");
        ContentValidation.Blocks(blocks);
        await tx.LockAsync("learning:curated-catalogue", ct);
        await tx.LockAsync($"material-text:{id}", ct);
        var material = await Required<MaterialLocalization>(x => x.Id == id, ct);
        material.BlocksJson = ContentJson.Write(blocks);
        foreach (var reading in await store.Read<MaterialReading>(x => x.MaterialVersionId == id && x.BlockIndex >= blocks.Length, ct))
        {
            reading.BlockIndex = blocks.Length - 1; reading.Version++;
        }
        return material.Id;
    }, ct);
}
