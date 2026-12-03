using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public sealed record ReadingNode(string Key, string Name, string Description, string? Parent, string[] Prerequisites, string Kind = "concept");
public sealed record ReadingBundle(ReadingNode[] Nodes, LearningPackDefinition[] Packs)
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
        if (Packs.Select(x => (x.ConceptKey, x.Locale)).Distinct().Count() != Packs.Length)
            throw new ArgumentException("Use one reading series per concept and locale.");
        foreach (var node in Nodes)
        {
            var locales = Packs.Where(x => x.ConceptKey == node.Key).Select(x => x.Locale).ToHashSet();
            if (node.Kind == "concept" && !locales.SetEquals(["ru", "en"]) || node.Kind == "section" && locales.Count != 0)
                throw new ArgumentException("Every reading concept needs Russian and English versions; sections are navigation only.");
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
        return new(Read<ReadingNode[]>("catalog.json"), Read<LearningPackDefinition[]>("packs.json"));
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
