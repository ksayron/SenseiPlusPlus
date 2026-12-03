using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Api;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Administration;

public sealed record DraftResource(Guid Id, LearningPackDefinition Definition, Guid? PublishedPackId, DateTimeOffset UpdatedAt, string VersionToken);
public sealed record DraftSummary(Guid Id, string Key, int Revision, string Title, string ConceptKey, string Locale, Guid? PublishedPackId, DateTimeOffset UpdatedAt, string VersionToken);
public sealed record PackSummary(Guid Id, string Key, int Revision, string Title, string Locale, Guid ConceptId, PublicationState State, bool Withdrawn, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt, string VersionToken);
public sealed record ContentValidationResult(bool Valid, string[] Errors, string Digest);
public sealed record ContentReference(Guid Id, string Name);
public sealed record ContentUsage(ContentReference[] Topics, int Materials, int Exercises, int Sessions, ContentReference[] RelatedTopics);

public sealed class AdminContent(SenseiDbContext db, ITransactionRunner tx, LearningPublication publication,
    LearningRuntime runtime, IStaffAudit audit, TimeProvider clock, OfflinePolicy offlinePolicy)
{
    private async Task<T> Required<T>(Guid id, CancellationToken ct) where T : class =>
        await db.Set<T>().FindAsync([id], ct) ?? throw new ResourceNotFoundException();
    private static void Current(int actual, int expected)
    { if (actual != expected) throw new ConcurrencyConflictException("Reload the changed resource before saving."); }
    private static DraftResource Map(AuthoringDraft d) => new(d.Id, ContentJson.Read<LearningPackDefinition>(d.DefinitionJson), d.PublishedPackId, d.UpdatedAt, HttpContract.VersionToken(d.Version));
    public static ConceptResource Topic(Concept c) => new(c.Id, c.Key, c.Name, c.Description, c.Locale, c.Difficulty, c.IsActive, c.CreatedAt, HttpContract.VersionToken(c.Version));

    public async Task<ConceptResource[]> Topics(string? search, string? state, CancellationToken ct)
    {
        var query = db.Set<Concept>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLowerInvariant(); query = query.Where(x => x.Name.ToLower().Contains(term) || x.Key.Contains(term)); }
        if (state is "active") query = query.Where(x => x.IsActive);
        else if (state is "archived") query = query.Where(x => !x.IsActive);
        else if (state is not (null or "" or "all")) throw new ArgumentException("Unknown topic state.");
        return (await query.OrderBy(x => x.Key).ToArrayAsync(ct)).Select(Topic).ToArray();
    }
    public Task<ConceptResource> SaveTopic(Guid? id, string key, string name, string description, string locale,
        ConceptDifficulty difficulty, int? version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync("learning:curated-catalogue", ct);
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(key) || !Regex.IsMatch(key, "^[a-z0-9][a-z0-9-]{1,100}$") || string.IsNullOrWhiteSpace(description) || string.IsNullOrWhiteSpace(locale) || !Enum.IsDefined(difficulty) || name.Length > 240 || key.Length > 160 || description.Length > 4000 || locale.Length > 32) throw new ArgumentException("Invalid topic fields.");
        Concept concept;
        if (id is { } value)
        {
            concept = await Required<Concept>(value, ct); Current(concept.Version, version!.Value);
            concept.Update(name, description, locale, difficulty, concept.Version);
        }
        else { concept = Concept.Create(key, name, description, locale, difficulty, clock.GetUtcNow()); db.Add(concept); }
        await audit.Record(id is null ? "TopicCreated" : "TopicUpdated", "Topic", concept.Id, concept.Name, "", ct);
        return Topic(concept);
    }, ct);
    public Task<ConceptResource> TopicAvailability(Guid id, int version, bool active, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync("learning:curated-catalogue", ct);
        var topic = await Required<Concept>(id, ct); Current(topic.Version, version);
        if (active) topic.Restore(version); else topic.Deactivate(version);
        await audit.Record(active ? "TopicRestored" : "TopicArchived", "Topic", id, topic.Name, "Existing sessions and earlier downloads remain usable.", ct);
        return Topic(topic);
    }, ct);
    public async Task<ConceptRelation[]> Relations(CancellationToken ct) => await db.Set<ConceptRelation>().AsNoTracking().ToArrayAsync(ct);
    public Task<ConceptRelation> AddRelation(Guid source, Guid target, RelationKind kind, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync("learning:curated-catalogue", ct);
        var relation = await runtime.AddRelation(source, target, kind, ct);
        await audit.Record("RelationCreated", "Relation", relation.Id, kind.ToString(), $"{source} → {target}", ct);
        return relation;
    }, ct);
    public Task<bool> DeleteRelation(Guid id, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync("learning:curated-catalogue", ct);
        var relation = await Required<ConceptRelation>(id, ct); db.Remove(relation);
        await audit.Record("RelationRemoved", "Relation", id, relation.Kind.ToString(), $"{relation.SourceId} → {relation.TargetId}", ct);
        return true;
    }, ct);
    public async Task<DraftSummary[]> Drafts(CancellationToken ct) => await db.Set<AuthoringDraft>().AsNoTracking().OrderByDescending(x => x.UpdatedAt)
        .Select(x => new DraftSummary(x.Id, x.Key, x.Revision, x.Title, x.ConceptKey, x.Locale, x.PublishedPackId, x.UpdatedAt, HttpContract.VersionToken(x.Version))).ToArrayAsync(ct);
    public async Task<DraftResource> Draft(Guid id, CancellationToken ct) => Map(await Required<AuthoringDraft>(id, ct));
    public async Task<PackSummary[]> Packs(CancellationToken ct) => (await db.Set<LearningPackVersion>().AsNoTracking().OrderBy(x => x.Key).ThenByDescending(x => x.Revision).ToArrayAsync(ct))
        .Select(x => new PackSummary(x.Id, x.Key, x.Revision, x.Title, x.Locale, x.ConceptId, x.State, x.WithdrawnAt is not null, x.CreatedAt, x.PublishedAt, HttpContract.VersionToken(x.Version))).ToArray();
    public async Task<LearningPackDefinition> Definition(Guid id, CancellationToken ct) => ContentJson.Read<LearningPackDefinition>((await Required<LearningPackVersion>(id, ct)).DefinitionJson);

    private static void Envelope(LearningPackDefinition d)
    {
        if (d is null || d.Key is null || !Regex.IsMatch(d.Key, "^[a-z0-9][a-z0-9-]{1,100}$") || string.IsNullOrWhiteSpace(d.ConceptKey) || d.ConceptKey.Length > 160 ||
            d.Title is null || d.Title.Length > 240 || string.IsNullOrWhiteSpace(d.Locale) || d.Locale.Length > 32 || ContentJson.Write(d).Length > 200_000)
            throw new ArgumentException("Drafts need a stable lowercase key, topic, locale, and title of at most 240 characters.");
        if (d.Lesson is null || d.Lesson.Any(x => x is null) || d.References is null || d.References.Any(x => x is null) ||
            d.Scenarios is null || d.Scenarios.Any(x => x is null || x.Prompt is null || x.Prompt.Any(b => b is null) ||
                x.Interaction is null || x.Interaction.Choices is null || x.Interaction.Choices.Any(c => c is null) ||
                x.Interaction.Counterparts?.Any(c => c is null) == true || x.Evaluation is null || x.Evaluation.Accepted is null ||
                x.Evaluation.Accepted.Any(a => a is null || a.Selected is null) || x.Hints is null || x.Rubric is null ||
                x.Rubric.Criteria is null || x.Rubric.Criteria.Any(c => c is null || c.ReferenceKeys is null) ||
                x.Rubric.AcceptedAlternatives is null || x.Rubric.Misconceptions is null))
            throw new ArgumentException("Draft content must contain complete editing structures. Text and lists may be empty until publication.");
    }
    private void ValidateDefinition(LearningPackDefinition definition)
    {
        definition.Validate(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        foreach (var block in definition.Lesson.Concat(definition.Scenarios.SelectMany(x => x.Prompt)))
        {
            if (block.Kind == "list" ? block.Items is not { Length: > 0 } || block.Items.Any(string.IsNullOrWhiteSpace) :
                block.Kind != "image" && string.IsNullOrWhiteSpace(block.Text)) throw new ArgumentException("Every lesson and prompt block must contain text or nonempty list items.");
            if (block.Kind == "image" && !offlinePolicy.Assets.Any(x => x.Url == block.Url))
                throw new ArgumentException("Images must use a configured offline asset. Ask the host operator to package this image before publishing.");
        }
        if (definition.Scenarios.SelectMany(x => x.Interaction.Choices.Concat(x.Interaction.Counterparts ?? [])).Any(x => string.IsNullOrWhiteSpace(x.Text)))
            throw new ArgumentException("Every answer choice and matching counterpart needs text.");
    }
    public Task<DraftResource> CreateDraft(LearningPackDefinition definition, Guid actor, CancellationToken ct) => tx.RunAsync(async () =>
    {
        Envelope(definition); await tx.LockAsync("learning:curated-catalogue", ct);
        if (!await db.Set<Concept>().AnyAsync(x => x.Key == definition.ConceptKey, ct)) throw new ArgumentException("Choose an existing topic.");
        var installed = await db.Set<LearningPackVersion>().Where(x => x.Key == definition.Key).Select(x => (int?)x.Revision).MaxAsync(ct) ?? 0;
        var authored = await db.Set<AuthoringDraft>().Where(x => x.Key == definition.Key).Select(x => (int?)x.Revision).MaxAsync(ct) ?? 0;
        definition = definition with { Revision = Math.Max(installed, authored) + 1 };
        var draft = new AuthoringDraft { Key = definition.Key, Revision = definition.Revision, Title = definition.Title, ConceptKey = definition.ConceptKey,
            Locale = definition.Locale, DefinitionJson = ContentJson.Write(definition), CreatedBy = actor, CreatedAt = clock.GetUtcNow(), UpdatedAt = clock.GetUtcNow() };
        db.Add(draft); await audit.Record("DraftCreated", "Draft", draft.Id, draft.Title, $"Revision {draft.Revision}", ct);
        return Map(draft);
    }, ct);
    public async Task<DraftResource> Revise(Guid pack, Guid actor, CancellationToken ct) => await CreateDraft(await Definition(pack, ct), actor, ct);
    public Task<DraftResource> SaveDraft(Guid id, int version, LearningPackDefinition definition, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync($"administration:draft:{id}", ct);
        var draft = await Required<AuthoringDraft>(id, ct); Current(draft.Version, version); Envelope(definition);
        if (draft.PublishedPackId is not null) throw new InvalidOperationException("Create a new revision to edit published content.");
        if (draft.Key != definition.Key || draft.Revision != definition.Revision) throw new ArgumentException("A draft's key and revision cannot change.");
        if (!await db.Set<Concept>().AnyAsync(x => x.Key == definition.ConceptKey, ct)) throw new ArgumentException("Choose an existing topic.");
        draft.Title = definition.Title; draft.ConceptKey = definition.ConceptKey; draft.Locale = definition.Locale;
        draft.DefinitionJson = ContentJson.Write(definition); draft.UpdatedAt = clock.GetUtcNow(); draft.Version++;
        await audit.Record("DraftUpdated", "Draft", id, draft.Title, $"Revision {draft.Revision}", ct);
        return Map(draft);
    }, ct);
    public Task<bool> DeleteDraft(Guid id, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync($"administration:draft:{id}", ct);
        var draft = await Required<AuthoringDraft>(id, ct); Current(draft.Version, version);
        if (draft.PublishedPackId is not null) throw new InvalidOperationException("Withdraw a published revision instead of deleting its history.");
        db.Remove(draft); await audit.Record("DraftDeleted", "Draft", id, draft.Title, "Unused authoring draft permanently deleted.", ct); return true;
    }, ct);
    public async Task<ContentValidationResult> Validate(Guid id, CancellationToken ct)
    {
        var definition = ContentJson.Read<LearningPackDefinition>((await Required<AuthoringDraft>(id, ct)).DefinitionJson);
        try { ValidateDefinition(definition); return new(true, [], definition.Digest); }
        catch (ArgumentException error) { return new(false, [error.Message], definition.Digest); }
    }
    public Task<DraftResource> Publish(Guid id, int version, string digest, string notes, string reviewer, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync("learning:curated-catalogue", ct); await tx.LockAsync($"administration:draft:{id}", ct);
        var draft = await Required<AuthoringDraft>(id, ct); Current(draft.Version, version);
        if (draft.PublishedPackId is not null) throw new InvalidOperationException("This draft has already been published.");
        var definition = ContentJson.Read<LearningPackDefinition>(draft.DefinitionJson);
        if (definition.Digest != digest) throw new ConcurrencyConflictException("Validate and review the current draft before publishing.");
        ValidateDefinition(definition);
        var pack = await publication.Install(definition, ct); await db.CommitAsync(ct);
        if (pack.State != PublicationState.Draft) throw new InvalidOperationException("This revision already has a review. Create a new revision.");
        await publication.Review(pack.Id, digest, reviewer, notes, ct); await db.CommitAsync(ct);
        // Topic metadata is edited explicitly in Topics, not as a side effect of publishing a material.
        if (pack.State == PublicationState.Reviewed) await publication.Publish(pack.Id, digest, ct, updateConceptMetadata: false);
        if (pack.WithdrawnAt is not null) throw new InvalidOperationException("Create a new revision of withdrawn content.");
        draft.PublishedPackId = pack.Id; draft.UpdatedAt = clock.GetUtcNow(); draft.Version++;
        await audit.Record("ContentPublished", "Pack", pack.Id, pack.Title, $"Revision {pack.Revision}; digest {digest}; {notes}", ct);
        return Map(draft);
    }, ct);
    public Task<PackSummary> Withdraw(Guid id, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync("learning:curated-catalogue", ct); await tx.LockAsync($"learning:pack:{id}", ct);
        var pack = await Required<LearningPackVersion>(id, ct); Current(pack.Version, version); pack.Withdraw(version, clock.GetUtcNow());
        foreach (var m in await db.Set<MaterialLocalization>().Where(x => x.PackVersionId == id).ToArrayAsync(ct)) m.Available = false;
        foreach (var e in await db.Set<ExerciseVersion>().Where(x => x.PackVersionId == id).ToArrayAsync(ct)) e.Available = false;
        await audit.Record("ContentWithdrawn", "Pack", id, pack.Title, "Historical revisions, existing sessions, and earlier downloads retained.", ct);
        return new PackSummary(pack.Id, pack.Key, pack.Revision, pack.Title, pack.Locale, pack.ConceptId, pack.State, true, pack.CreatedAt, pack.PublishedAt, HttpContract.VersionToken(pack.Version));
    }, ct);
    public async Task<ContentUsage> Usage(Guid id, bool topic, CancellationToken ct)
    {
        if (topic) await Required<Concept>(id, ct); else await Required<LearningPackVersion>(id, ct);
        var exercises = db.Set<ExerciseVersion>().Where(x => topic ? x.PrimaryConceptId == id : x.PackVersionId == id);
        var ids = await exercises.Select(x => x.Id).ToArrayAsync(ct);
        var topics = await exercises.Select(x => x.PrimaryConceptId).Distinct().ToArrayAsync(ct);
        if (topic) topics = [id];
        var references = await db.Set<Concept>().Where(x => topics.Contains(x.Id)).Select(x => new ContentReference(x.Id, x.Name)).ToArrayAsync(ct);
        var related = await db.Set<ConceptRelation>().Where(x => topics.Contains(x.SourceId) || topics.Contains(x.TargetId)).ToArrayAsync(ct);
        var relatedIds = related.SelectMany(x => new[] { x.SourceId, x.TargetId }).Except(topics).ToArray();
        return new(references, await db.Set<MaterialLocalization>().CountAsync(x => topic ? x.ConceptId == id : x.PackVersionId == id, ct), ids.Length,
            await db.Set<SessionItem>().Where(x => ids.Contains(x.ExerciseVersionId)).Select(x => x.SessionId).Distinct().CountAsync(ct),
            await db.Set<Concept>().Where(x => relatedIds.Contains(x.Id)).Select(x => new ContentReference(x.Id, x.Name)).ToArrayAsync(ct));
    }
}
