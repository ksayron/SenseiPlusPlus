using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public sealed record PublishedPack(Guid Id, string Key, int Revision, string Title, string Locale, Guid ConceptId,
    string ContentDigest, string Reviewer, DateTimeOffset ReviewedAt, DateTimeOffset PublishedAt);
public sealed record PublishedPackDetail(PublishedPack Pack, ReferenceVersion[] References, ScenarioIdentity[] Scenarios);
public sealed record ScenarioIdentity(Guid Id, Guid ExerciseVersionId, Guid RubricVersionId, string Title, int Position);
public sealed record PinnedRubric(Guid ScenarioVersionId, Guid RubricVersionId, Guid PackVersionId, RubricDefinition Rubric, ReferenceVersion[] References);

/// <summary>Trusted maintainer workflow. No learner-facing write route can review or publish content.</summary>
public sealed class LearningPublication(ILearningStore store, ITransactionRunner tx, TimeProvider clock)
{
    private async Task<LearningPackVersion> Required(Guid id, CancellationToken ct) =>
        (await store.Read<LearningPackVersion>(x => x.Id == id, ct)).SingleOrDefault() ?? throw new ResourceNotFoundException();

    public Task<LearningPackVersion> Install(LearningPackDefinition definition, CancellationToken ct = default) => tx.RunAsync(async () =>
    {
        definition.Validate(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        // Concept/family identities are shared by revisions, so installations share one catalogue lock.
        await tx.LockAsync("learning:curated-catalogue", ct);
        var id = definition.VersionId("pack");
        await tx.LockAsync($"learning:pack:{id}", ct);
        var existing = (await store.Read<LearningPackVersion>(x => x.Id == id, ct)).SingleOrDefault();
        if (existing is not null)
        {
            if (existing.ContentDigest != definition.Digest) throw new InvalidOperationException("This revision already exists with different content. Create a new revision.");
            return existing;
        }
        var concept = (await store.Read<Concept>(x => x.Key == definition.ConceptKey, ct)).SingleOrDefault();
        if (concept is null)
        {
            concept = Concept.Create(definition.ConceptKey, definition.ConceptName, definition.Description, definition.Locale, definition.Difficulty ?? ConceptDifficulty.Intermediate, clock.GetUtcNow());
            store.Add(concept);
        }
        var pack = new LearningPackVersion { Id = id, Key = definition.Key, Revision = definition.Revision, Title = definition.Title,
            Locale = definition.Locale, ConceptId = concept.Id, DefinitionJson = ContentJson.Write(definition), ContentDigest = definition.Digest, CreatedAt = clock.GetUtcNow() };
        store.Add(pack);
        var materialKey = definition.MaterialKey ?? ReadingMaterialIdentity.KeyForPack(definition.Key);
        var material = (await store.Read<LearningMaterial>(x => x.Key == materialKey, ct)).SingleOrDefault();
        if (material is null) { material = new LearningMaterial { Key = materialKey }; store.Add(material); }
        store.Add(new MaterialLocalization { Id = definition.VersionId("lesson"), MaterialId = material.Id, PackVersionId = id, ConceptId = concept.Id,
            Locale = definition.Locale, BlocksJson = ContentJson.Write(definition.Lesson) });
        foreach (var reference in definition.References)
            store.Add(new ReferenceVersion { Id = definition.VersionId("reference:" + reference.Key), PackVersionId = id,
                Key = reference.Key, Title = reference.Title, Url = reference.Url, Section = reference.Section,
                SourceVersion = reference.SourceVersion, CheckedOn = reference.CheckedOn, Summary = reference.Summary });
        var families = (await store.Read<ExerciseFamily>(_ => true, ct)).Select(x => x.Id).ToHashSet();
        for (var position = 0; position < definition.Scenarios.Length; position++)
        {
            var scenario = definition.Scenarios[position];
            var exercise = definition.Exercise(scenario, concept.Id);
            if (families.Add(exercise.FamilyId)) store.Add(new ExerciseFamily { Id = exercise.FamilyId, Key = definition.Key + ":" + scenario.Family });
            store.Add(exercise);
            store.Add(new ExerciseConcept { ExerciseVersionId = exercise.Id, ConceptId = concept.Id });
            var rubric = new RubricVersion { Id = definition.VersionId("rubric:" + scenario.Key), PackVersionId = id, Locale = definition.Locale, DefinitionJson = ContentJson.Write(scenario.Rubric) };
            store.Add(rubric);
            foreach (var key in scenario.Rubric.Criteria.SelectMany(x => x.ReferenceKeys).Distinct(StringComparer.Ordinal))
                store.Add(new RubricReference { Id = definition.VersionId($"rubric-reference:{scenario.Key}:{key}"), PackVersionId = id,
                    RubricVersionId = rubric.Id, ReferenceVersionId = definition.VersionId("reference:" + key) });
            store.Add(new ScenarioVersion { Id = definition.VersionId("scenario:" + scenario.Key), PackVersionId = id,
                ExerciseVersionId = exercise.Id, RubricVersionId = rubric.Id, Position = position, Title = scenario.Title });
        }
        return pack;
    }, ct);

    public async Task<LearningPackVersion> Inspect(Guid id, CancellationToken ct = default) => await Required(id, ct);

    public Task<LearningPackVersion> Review(Guid id, string digest, string reviewer, string notes, CancellationToken ct = default) => tx.RunAsync(async () =>
    {
        await tx.LockAsync($"learning:pack:{id}", ct);
        var pack = await Validated(id, ct);
        pack.Review(digest, reviewer, notes, clock.GetUtcNow());
        return pack;
    }, ct);

    public Task<LearningPackVersion> Publish(Guid id, string digest, CancellationToken ct = default, bool updateConceptMetadata = true) => tx.RunAsync(async () =>
    {
        await tx.LockAsync("learning:curated-catalogue", ct);
        await tx.LockAsync($"learning:pack:{id}", ct);
        var pack = await Validated(id, ct);
        pack.Publish(digest, clock.GetUtcNow());
        foreach (var localization in await store.Read<MaterialLocalization>(x => x.PackVersionId == pack.Id, ct))
            if (!(await store.Read<MaterialConcept>(x => x.MaterialId == localization.MaterialId && x.ConceptId == pack.ConceptId, ct)).Any())
                store.Add(new MaterialConcept { MaterialId = localization.MaterialId, ConceptId = pack.ConceptId });
        // A draft must not rename a published topic. Refresh shared discovery
        // metadata only when this becomes its highest published revision.
        var newer = await store.Read<LearningPackVersion>(p => p.ConceptId == pack.ConceptId && p.State == PublicationState.Published && p.Revision > pack.Revision, ct);
        if (updateConceptMetadata && newer.Length == 0)
        {
            var definition = ContentJson.Read<LearningPackDefinition>(pack.DefinitionJson);
            var concept = (await store.Read<Concept>(c => c.Id == pack.ConceptId, ct)).Single();
            var difficulty = definition.Difficulty ?? ConceptDifficulty.Intermediate;
            if (concept.Name != definition.ConceptName || concept.Description != definition.Description || concept.Locale != definition.Locale || concept.Difficulty != difficulty)
                concept.Update(definition.ConceptName, definition.Description, definition.Locale, difficulty, concept.Version);
        }
        return pack;
    }, ct);

    private async Task<LearningPackVersion> Validated(Guid id, CancellationToken ct)
    {
        var pack = await Required(id, ct);
        var definition = ContentJson.Read<LearningPackDefinition>(pack.DefinitionJson);
        definition.Validate(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        if (definition.Digest != pack.ContentDigest) throw new InvalidOperationException("The stored pack does not match its content digest.");
        var scenarios = await store.Read<ScenarioVersion>(x => x.PackVersionId == id, ct);
        var exercises = await store.Read<ExerciseVersion>(x => x.PackVersionId == id, ct);
        var materials = await store.Read<MaterialLocalization>(x => x.PackVersionId == id, ct);
        if (scenarios.Length != definition.Scenarios.Length || exercises.Length != scenarios.Length || materials.Length != 1 || !materials[0].Available || exercises.Any(x => !x.Available))
            throw new InvalidOperationException("The draft's installed content is incomplete or unavailable.");
        return pack;
    }

    private static PublishedPack Summary(LearningPackVersion p) => new(p.Id, p.Key, p.Revision, p.Title, p.Locale, p.ConceptId,
        p.ContentDigest, p.Reviewer!, p.ReviewedAt!.Value, p.PublishedAt!.Value);
    public async Task<PublishedPack[]> Published(CancellationToken ct) =>
        (await store.Read<LearningPackVersion>(x => x.State == PublicationState.Published && x.WithdrawnAt == null, ct)).OrderBy(x => x.Key).ThenByDescending(x => x.Revision).Select(Summary).ToArray();
    public async Task<PublishedPackDetail> Detail(Guid id, CancellationToken ct)
    {
        var pack = await Required(id, ct);
        if (pack.State != PublicationState.Published || pack.WithdrawnAt is not null) throw new ResourceNotFoundException();
        return new(Summary(pack), (await store.Read<ReferenceVersion>(x => x.PackVersionId == id, ct)).OrderBy(x => x.Key).ToArray(),
            (await store.Read<ScenarioVersion>(x => x.PackVersionId == id, ct)).OrderBy(x => x.Position).Select(x => new ScenarioIdentity(x.Id, x.ExerciseVersionId, x.RubricVersionId, x.Title, x.Position)).ToArray());
    }
    public async Task<PinnedRubric> ForAttempt(Guid owner, Guid attemptId, CancellationToken ct)
    {
        var attempt = (await store.Read<LearningAttempt>(x => x.OwnerId == owner && x.Id == attemptId, ct)).SingleOrDefault() ?? throw new ResourceNotFoundException();
        if (attempt.ScenarioVersionId is not { } scenarioId || attempt.RubricVersionId is not { } rubricId) throw new ResourceNotFoundException();
        var scenario = (await store.Read<ScenarioVersion>(x => x.Id == scenarioId && x.ExerciseVersionId == attempt.ExerciseVersionId && x.RubricVersionId == rubricId, ct)).Single();
        var rubric = (await store.Read<RubricVersion>(x => x.Id == rubricId, ct)).Single();
        var ids = (await store.Read<RubricReference>(x => x.RubricVersionId == rubricId, ct)).Select(x => x.ReferenceVersionId).ToArray();
        return new(scenarioId, rubricId, scenario.PackVersionId, ContentJson.Read<RubricDefinition>(rubric.DefinitionJson),
            (await store.Read<ReferenceVersion>(x => ids.Contains(x.Id), ct)).OrderBy(x => x.Key).ToArray());
    }
}
