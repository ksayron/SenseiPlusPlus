using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public sealed record ReadingNode(string Key, string Name, string Description, string? Parent, string[] Prerequisites, string Kind = "concept");
public sealed record ReadingMaterialAssociation(string PackKey, string[] ConceptKeys);
public sealed record ReadingSourceGap(string ConceptKey, string Locale, string Reason);
public sealed record ReadingBundle(ReadingNode[] Nodes, LearningPackDefinition[] Packs,
    ReadingMaterialAssociation[]? Associations = null, ReadingSourceGap[]? SourceGaps = null)
{
    public void Validate(DateOnly today)
    {
        var keys = Nodes.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        if (keys.Count != Nodes.Length || Nodes.Length == 0) throw new ArgumentException("Reading topics must have unique keys.");
        foreach (var node in Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Name) || string.IsNullOrWhiteSpace(node.Description)
                || node.Parent is not null && (!keys.Contains(node.Parent) || node.Parent == node.Key)
                || node.Prerequisites.Any(x => !keys.Contains(x) || x == node.Key)
                || node.Kind is not ("section" or "concept"))
                throw new ArgumentException("Reading links must resolve to distinct topics.");
            var seen = new HashSet<string> { node.Key };
            for (var parent = node.Parent; parent is not null; parent = Nodes.Single(x => x.Key == parent).Parent)
                if (!seen.Add(parent)) throw new ArgumentException("Reading hierarchy contains a cycle.");
        }
        if (Packs.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != Packs.Length)
            throw new ArgumentException("Reading pack keys must be unique.");
        var definitions = Packs.ToDictionary(x => x.Key, StringComparer.Ordinal);
        var associations = Associations ?? [];
        var gaps = SourceGaps ?? [];
        if (associations.Select(x => x.PackKey).Distinct(StringComparer.Ordinal).Count() != associations.Length
            || associations.Any(x => !definitions.TryGetValue(x.PackKey, out var definition)
                || x.ConceptKeys is not { Length: > 0 and <= 32 }
                || x.ConceptKeys.Distinct(StringComparer.Ordinal).Count() != x.ConceptKeys.Length
                || !x.ConceptKeys.Contains(definition.ConceptKey)
                || x.ConceptKeys.Any(key => !Nodes.Any(n => n.Key == key && n.Kind == "concept"))))
            throw new ArgumentException("Material associations must reference distinct concepts and include the primary concept.");
        if (gaps.Select(x => (x.ConceptKey, x.Locale)).Distinct().Count() != gaps.Length
            || gaps.Any(x => x.Locale is not ("ru" or "en") || string.IsNullOrWhiteSpace(x.Reason)
                || !Nodes.Any(n => n.Key == x.ConceptKey && n.Kind == "concept")))
            throw new ArgumentException("Source gaps require a real concept, locale and reason.");
        foreach (var node in Nodes)
        {
            var linkedPacks = associations.Where(x => x.ConceptKeys.Contains(node.Key)).Select(x => x.PackKey).ToHashSet();
            var locales = Packs.Where(x => x.ConceptKey == node.Key || linkedPacks.Contains(x.Key)).Select(x => x.Locale).ToHashSet();
            var missing = gaps.Where(x => x.ConceptKey == node.Key).Select(x => x.Locale).ToHashSet();
            if (node.Kind == "concept" && (!locales.Concat(missing).ToHashSet().SetEquals(["ru", "en"]) || locales.Overlaps(missing))
                || node.Kind == "section" && (locales.Count != 0 || missing.Count != 0))
                throw new ArgumentException("Each concept needs verified RU/EN materials or explicit source gaps; sections are navigation only.");
        }
        foreach (var pack in Packs)
        {
            pack.Validate(today);
            if (pack.Scenarios.Length != 0 || !keys.Contains(pack.ConceptKey) || pack.Locale is not ("ru" or "en"))
                throw new ArgumentException("This library contains Russian and English reading materials without exercises.");
        }
    }
}

public static class ReadingLibrary
{
    public static string[] RetiredKeys()
    {
        using var stream = typeof(ReadingLibrary).Assembly.GetManifestResourceStream("Sensei.Modules.Learning.Application.Content.Reading.retired-keys.json")!;
        using var reader = new StreamReader(stream);
        return ContentJson.Read<string[]>(reader.ReadToEnd());
    }
    public static ReadingBundle Load()
    {
        T Read<T>(string name)
        {
            using var stream = typeof(ReadingLibrary).Assembly.GetManifestResourceStream("Sensei.Modules.Learning.Application.Content.Reading." + name)
                ?? throw new InvalidOperationException("Missing reading resource: " + name);
            using var reader = new StreamReader(stream);
            return ContentJson.Read<T>(reader.ReadToEnd());
        }
        return new(Read<ReadingNode[]>("catalog.json"), Read<LearningPackDefinition[]>("packs.json"),
            Read<ReadingMaterialAssociation[]>("associations.json"), Read<ReadingSourceGap[]>("source-gaps.json"));
    }
}

public sealed class ReadingLibraryInstaller(ILearningStore store, ITransactionRunner tx, LearningPublication publication, LearningRuntime runtime, TimeProvider clock)
{
    public async Task Install(ReadingBundle bundle, CancellationToken ct = default)
    {
        bundle.Validate(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        await tx.RunAsync(async () =>
        {
            await tx.LockAsync("learning:curated-catalogue", ct);
            foreach (var node in bundle.Nodes)
            {
                var existing = (await store.Read<Concept>(x => x.Key == node.Key, ct)).SingleOrDefault();
                if (existing is null)
                    store.Add(Concept.Create(node.Key, node.Name, node.Description, "en", ConceptDifficulty.Beginner, clock.GetUtcNow()));
                else if (existing.Name != node.Name || existing.Description != node.Description)
                    existing.Update(node.Name, node.Description, "en", existing.Difficulty, existing.Version);
            }
            return true;
        }, ct);
        foreach (var pack in bundle.Packs) await publication.Install(pack, ct);
        var concepts = (await store.Read<Concept>(_ => true, ct)).ToDictionary(x => x.Key, x => x.Id);
        // Associations are additive. Reinstalling the catalogue must preserve
        // staff-authored links, bookmarks, localization IDs and knowledge.
        await tx.RunAsync(async () =>
        {
            await tx.LockAsync("learning:curated-catalogue", ct);
            var definitions = bundle.Packs.ToDictionary(x => x.Key, StringComparer.Ordinal);
            var localizations = (await store.Read<MaterialLocalization>(_ => true, ct)).ToDictionary(x => x.Id);
            var linked = (await store.Read<MaterialConcept>(_ => true, ct)).Select(x => (x.MaterialId, x.ConceptId)).ToHashSet();
            foreach (var association in bundle.Associations ?? [])
            {
                var material = localizations[definitions[association.PackKey].VersionId("lesson")].MaterialId;
                foreach (var key in association.ConceptKeys)
                    if (linked.Add((material, concepts[key])))
                        store.Add(new MaterialConcept { MaterialId = material, ConceptId = concepts[key] });
            }
            return true;
        }, ct);
        var relations = (await store.Read<ConceptRelation>(_ => true, ct)).ToList();
        var owned = bundle.Nodes.Select(x => concepts[x.Key]).ToHashSet();
        var desired = bundle.Nodes.SelectMany(node => node.Prerequisites.Select(key => (Source: concepts[key], Target: concepts[node.Key], Kind: RelationKind.Prerequisite))
            .Concat(node.Parent is null ? [] : [(concepts[node.Key], concepts[node.Parent], RelationKind.PartOf)])).ToHashSet();
        await tx.RunAsync(async () =>
        {
            await tx.LockAsync("learning:graph", ct);
            foreach (var obsolete in relations.Where(r => owned.Contains(r.SourceId) && owned.Contains(r.TargetId)
                && r.Kind is RelationKind.PartOf or RelationKind.Prerequisite && !desired.Contains((r.SourceId, r.TargetId, r.Kind))).ToArray())
            {
                store.Remove(obsolete);
                relations.Remove(obsolete);
            }
            return true;
        }, ct);
        foreach (var node in bundle.Nodes)
        {
            var links = node.Prerequisites.Select(key => (Source: concepts[key], Target: concepts[node.Key], Kind: RelationKind.Prerequisite)).ToList();
            if (node.Parent is not null) links.Add((concepts[node.Key], concepts[node.Parent], RelationKind.PartOf));
            foreach (var link in links)
                if (!relations.Any(r => r.SourceId == link.Source && r.TargetId == link.Target && r.Kind == link.Kind))
                    relations.Add(await runtime.AddRelation(link.Source, link.Target, link.Kind, ct));
        }
    }
}
