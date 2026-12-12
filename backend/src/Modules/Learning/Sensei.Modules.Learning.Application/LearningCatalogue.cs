using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public sealed record CataloguePack(Guid Id, string Key, int Revision, string Locale, Guid ConceptId, PublicationState State, DateTimeOffset? WithdrawnAt);
public sealed record CatalogueMaterial(Guid Id, Guid MaterialId, Guid ConceptId, Guid? PackVersionId, string Locale, string? Title, string Summary, int BlockCount);
public sealed record CatalogueFamily(Guid PrimaryConceptId, Guid FamilyId);
public sealed record LearningCatalogueData(Concept[] Concepts, CataloguePack[] Packs, CatalogueMaterial[] Materials,
    MaterialConcept[] Links, ConceptRelation[] Relations, CatalogueFamily[] Families)
{
    public TopicView[] Topics(string? search = null, Guid? parent = null)
    {
        var packs = Packs.ToLookup(x => x.ConceptId);
        var relations = Relations.SelectMany(r => new[] { (Concept: r.SourceId, Relation: r), (Concept: r.TargetId, Relation: r) }).ToLookup(x => x.Concept, x => x.Relation);
        var links = Links.ToLookup(x => x.MaterialId, x => x.ConceptId);
        var materials = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var material in Materials)
            foreach (var concept in links[material.MaterialId].Append(material.ConceptId).Distinct())
            {
                if (!materials.TryGetValue(concept, out var ids)) materials[concept] = ids = [];
                ids.Add(material.Id);
            }
        var families = Families.ToLookup(x => x.PrimaryConceptId, x => x.FamilyId);
        var children = parent is null ? null : Relations.Where(r => r.Kind == RelationKind.PartOf && r.TargetId == parent).Select(r => r.SourceId).ToHashSet();
        return Concepts.Where(c => !packs[c.Id].Any() || packs[c.Id].Any(p => p.State == PublicationState.Published))
            .Where(c => string.IsNullOrWhiteSpace(search) || c.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || c.Key.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Where(c => children is null || children.Contains(c.Id)).OrderBy(c => c.Key).ThenBy(c => c.Id)
            .Select(c => new TopicView(c, relations[c.Id].ToArray(), materials.GetValueOrDefault(c.Id)?.ToArray() ?? [], families[c.Id].Distinct().Count())).ToArray();
    }

    public ReadingCard[] Cards(MaterialReading[] states, Guid? concept = null)
    {
        var byConcept = Concepts.ToDictionary(c => c.Id);
        var links = Links.ToLookup(x => x.MaterialId, x => x.ConceptId);
        var packs = Packs.ToDictionary(x => x.Id);
        var readings = states.ToDictionary(x => x.MaterialVersionId);
        var cards = new List<ReadingCard>();
        foreach (var material in Materials.Where(m => byConcept.ContainsKey(m.ConceptId)))
        {
            var related = links[material.MaterialId].Append(material.ConceptId).Distinct().Where(byConcept.ContainsKey)
                .Select(id => byConcept[id]).Select(c => new MaterialConceptInfo(c.Id, c.Key, c.Name, c.Description)).ToArray();
            if (concept is not null && !related.Any(c => c.Id == concept)) continue;
            var state = readings.GetValueOrDefault(material.Id);
            var pack = material.PackVersionId is { } id && packs.TryGetValue(id, out var value)
                ? new LearningPackVersion { Id = value.Id, Key = value.Key, Revision = value.Revision } : null;
            var identity = ReadingMaterialIdentity.For(new MaterialLocalization { Id = material.Id, MaterialId = material.MaterialId, PackVersionId = material.PackVersionId }, pack);
            cards.Add(new(material.Id, material.Title ?? related.FirstOrDefault()?.Name ?? "Material", material.Summary, material.Locale, related,
                state is null ? new(null, false, false, 0, 0) : new(state.LastOpenedAt, state.IsRead, state.IsBookmarked, state.BlockIndex, state.Version), identity, material.MaterialId, material.BlockCount));
        }
        return cards.OrderBy(x => x.Title).ThenBy(x => x.Id).ToArray();
    }
}

public sealed record ReadingCatalogueView(TopicView[] Topics, ReadingCard[] Materials);

public sealed partial class LearningRuntime
{
    public async Task<ReadingCatalogueView> ReadingCatalogue(Guid owner, CancellationToken ct)
    {
        var catalogue = await store.Catalogue(ct);
        var states = await store.Read<MaterialReading>(x => x.OwnerId == owner, ct);
        return new(catalogue.Topics(), catalogue.Cards(states));
    }
}
