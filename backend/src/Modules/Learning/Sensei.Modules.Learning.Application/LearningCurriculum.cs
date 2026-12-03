using System.Security.Cryptography;
using System.Text;
using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public sealed record CurriculumStageDefinition(string PackKey, int Revision, string Track, string[] Prerequisites);
public sealed record CurriculumDefinition(string Key, int Revision, string Title, string Locale, string Description, CurriculumStageDefinition[] Stages);
public sealed record CurriculumBundle(CurriculumDefinition Definition, LearningPackDefinition[] Packs)
{
    // Bind the roadmap to the ordered content digests, not only editable stage labels.
    public string Digest => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ContentJson.Write(new
    {
        Definition, Packs = Packs.Select(p => new { p.Key, p.Revision, p.Digest }).ToArray()
    }))));
    public Guid RoadmapId => LearningPackDefinition.Identity($"curriculum:{Definition.Key}:{Definition.Revision}:{Digest}");

    public void Validate(DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(Definition.Key) || Definition.Revision < 1 || string.IsNullOrWhiteSpace(Definition.Title)
            || string.IsNullOrWhiteSpace(Definition.Description) || string.IsNullOrWhiteSpace(Definition.Locale)
            || Definition.Stages is not { Length: > 0 } || Packs.Length != Definition.Stages.Length)
            throw new ArgumentException("An ordered curriculum and its exact pack definitions are required.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var concepts = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < Packs.Length; index++)
        {
            var stage = Definition.Stages[index];
            var pack = Packs[index];
            pack.Validate(today);
            if (stage.PackKey != pack.Key || stage.Revision != pack.Revision || pack.Locale != Definition.Locale
                || string.IsNullOrWhiteSpace(stage.Track) || stage.Prerequisites is null
                || stage.Prerequisites.Distinct().Count() != stage.Prerequisites.Length
                || stage.Prerequisites.Any(p => !seen.Contains(p)) || !seen.Add(pack.Key) || !concepts.Add(pack.ConceptKey))
                throw new ArgumentException("Curriculum packs must be unique, ordered after prerequisites and match their manifest and locale.");
            var objectiveFamilies = pack.Scenarios.Where(s => s.Type != ExerciseType.Flashcard).Select(s => s.Family).Distinct().Count();
            if (objectiveFamilies < 3) throw new ArgumentException("Each curriculum stage needs three objective scenario families for its evidence requirement.");
        }
    }
}

public static class EngineeringCurriculum
{
    private static string Read(string name)
    {
        using var stream = typeof(EngineeringCurriculum).Assembly.GetManifestResourceStream(
            "Sensei.Modules.Learning.Application.Content.Curriculum." + name)
            ?? throw new InvalidOperationException($"Missing bundled curriculum resource: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static CurriculumBundle Load(int revision = 2) => LoadManifest($"catalog.v{revision}.json");
    public static CurriculumBundle LoadBeginnerDemo() => LoadManifest("beginner-demo.v1.json");

    private static CurriculumBundle LoadManifest(string name)
    {
        var definition = ContentJson.Read<CurriculumDefinition>(Read(name));
        return new(definition, definition.Stages.Select(s => ContentJson.Read<LearningPackDefinition>(Read($"{s.PackKey}.v{s.Revision}.json"))).ToArray());
    }
}

/// <summary>Maintainer-only installation and publication-gated roadmap activation.</summary>
public sealed class LearningCurriculum(ILearningStore store, ITransactionRunner tx, LearningPublication publication, TimeProvider clock)
{
    public async Task<LearningPackVersion[]> Install(CurriculumBundle bundle, CancellationToken ct = default)
    {
        bundle.Validate(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        var installed = new List<LearningPackVersion>();
        // Each immutable pack is an idempotent transaction; interruption is safely resumable.
        foreach (var pack in bundle.Packs) installed.Add(await publication.Install(pack, ct));
        return installed.ToArray();
    }

    public Task<RoadmapVersion> Activate(CurriculumBundle bundle, string digest, CancellationToken ct = default) => tx.RunAsync(async () =>
    {
        bundle.Validate(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        if (!string.Equals(bundle.Digest, digest, StringComparison.Ordinal)) throw new InvalidOperationException("Activation requires the exact validated curriculum digest.");
        await tx.LockAsync("learning:curated-catalogue", ct);
        await tx.LockAsync($"learning:curriculum:{bundle.RoadmapId}", ct);
        var concepts = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var definition in bundle.Packs)
        {
            var pack = (await store.Read<LearningPackVersion>(p => p.Id == definition.VersionId("pack"), ct)).SingleOrDefault();
            if (pack is null || pack.State != PublicationState.Published || pack.ContentDigest != definition.Digest)
                throw new InvalidOperationException($"Publish the exact human-reviewed revision of {definition.Key} before activating this roadmap.");
            concepts.Add(definition.Key, pack.ConceptId);
        }
        var existing = (await store.Read<RoadmapVersion>(r => r.Id == bundle.RoadmapId, ct)).SingleOrDefault();
        if (existing is not null) return existing;
        var roadmap = new RoadmapVersion { Id = bundle.RoadmapId, Title = bundle.Definition.Title,
            Description = bundle.Definition.Description, Locale = bundle.Definition.Locale };
        store.Add(roadmap);
        var relations = (await store.Read<ConceptRelation>(_ => true, ct)).ToList();
        for (var position = 0; position < bundle.Definition.Stages.Length; position++)
        {
            var stage = bundle.Definition.Stages[position];
            var definition = bundle.Packs[position];
            store.Add(new RoadmapStage { Id = LearningPackDefinition.Identity($"curriculum-stage:{roadmap.Id}:{definition.Key}"),
                RoadmapVersionId = roadmap.Id, ConceptId = concepts[definition.Key], Position = position,
                Title = $"{position + 1:00} · {stage.Track} · {definition.Title}", MinimumFamilies = 3, MinimumSessions = 2, MinimumCorrectness = .8 });
            foreach (var prerequisite in stage.Prerequisites)
            {
                // Prerequisite edges point from prerequisite to dependent, as in the existing catalogue.
                var source = concepts[prerequisite]; var target = concepts[definition.Key];
                if (relations.Any(r => r.Kind == RelationKind.Prerequisite && r.SourceId == source && r.TargetId == target)) continue;
                var relation = ConceptRelation.Create(source, target, RelationKind.Prerequisite, relations);
                relations.Add(relation); store.Add(relation);
            }
        }
        return roadmap;
    }, ct);
}
