using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public sealed record OfflineRoadmap(RoadmapVersion Roadmap, RoadmapStage[] Stages);
public sealed record OfflineConcept(Guid Id, string Key, string Name, string Description, string Locale, ConceptDifficulty Difficulty, bool IsActive, DateTimeOffset CreatedAt, int Version);
public sealed record OfflineTopic(OfflineConcept Concept, ConceptRelation[] Relations, Guid[] MaterialVersions, int AvailableFamilies);
public sealed record OfflineAsset(string Url, string ContentType, string Base64, string Sha256);
public sealed record OfflineMaterialIdentity(Guid MaterialVersionId, string TranslationGroup);
public sealed record OfflinePackContent(OfflineTopic[] Topics, MaterialLocalization[] Materials, ExerciseVersion[] Exercises, ExerciseConcept[] ExerciseConcepts, OfflineRoadmap[] Roadmaps, OfflineAsset[]? Assets = null, OfflineMaterialIdentity[]? MaterialTranslations = null);
public sealed record LearningPackManifest(string PackId, string Version, string Locale, int SchemaVersion, string MinimumClientVersion, string PolicyVersion, string ReviewPolicyVersion, int[] ReviewIntervals, long Size, string Sha256, Guid[] ExerciseVersions, Guid[] MaterialVersions);
public sealed record OfflinePack(LearningPackManifest Manifest, string Content);
public sealed record OfflineSessionItem(Guid Id, Guid ExerciseVersionId);
public sealed record OfflineSessionInput(string PackDigest, SessionSetup Setup, OfflineSessionItem[] Items);
public sealed record SyncCommand(Guid OperationId, int SchemaVersion, Guid DeviceId, long ClientSequence, DateTimeOffset RecordedAt, string Kind, Guid TargetId, int? BaseVersion, JsonElement Payload, Guid[]? DependsOn = null);
public sealed record SyncResult(Guid OperationId, string Status, string? Code = null, Guid? OutcomeId = null, int? Version = null);
public sealed record PreferenceInput(Guid ConceptId, string? SelfAssessment = null, bool? Interested = null);
public sealed record OfflineSnapshot(SessionView[] Sessions, GoalView[] Goals, RoadmapView[] Roadmaps, KnowledgeSnapshot[] Knowledge, LearningPreference[] Preferences, ReviewDue[] Reviews, LearningEvent[] Activity, Guid[] DeletedConceptIds);
public sealed record SyncTombstone(string Kind, Guid Id);
public sealed record SyncPage(string Cursor, bool ResetRequired, OfflineSnapshot? Snapshot, DateTimeOffset ServerTime, long Sequence, bool HasMore, SyncTombstone[] Tombstones);

public sealed partial class LearningRuntime
{
    private SyncCommand? offlineOperation;
    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    private Task OwnerLock(Guid owner, CancellationToken ct) => tx.LockAsync($"learning:owner:{owner}", ct);

    public Task RegisterDevice(Guid owner, Guid device, CancellationToken ct) => tx.RunAsync(async () =>
    {
        if (device == Guid.Empty) throw new ArgumentException("A device ID is required.");
        await OwnerLock(owner, ct);
        var existing = (await store.Read<OfflineDevice>(x => x.Id == device, ct)).SingleOrDefault();
        if (existing is not null && existing.OwnerId != owner) throw new InvalidOperationException("Device belongs to another owner.");
        if (existing is null) store.Add(new OfflineDevice { Id = device, OwnerId = owner, RegisteredAt = clock.GetUtcNow() });
        return true;
    }, ct);

    public Task<OfflinePack> DownloadPack(Guid owner, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await OwnerLock(owner, ct);
        await tx.LockAsync("learning:curated-catalogue", ct);
        var topics = await Topics(null, null, ct);
        var conceptIds = topics.Select(x => x.Concept.Id).ToArray();
        var published = (await store.Read<LearningPackVersion>(x => x.State == PublicationState.Published, ct)).Select(x => x.Id).ToArray();
        var exercises = (await store.Read<ExerciseVersion>(x => x.Available && x.SchemaVersion == 1 && conceptIds.Contains(x.PrimaryConceptId) && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value)), ct)).OrderBy(x => x.Id).ToArray();
        foreach (var exercise in exercises) ContentValidation.Exercise(exercise);
        var materials = (await store.Read<MaterialLocalization>(x => x.Available && conceptIds.Contains(x.ConceptId) && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value)), ct)).OrderBy(x => x.Id)
            .Select(x => new MaterialLocalization { Id = x.Id, MaterialId = x.MaterialId, PackVersionId = x.PackVersionId, ConceptId = x.ConceptId, Locale = x.Locale, SchemaVersion = x.SchemaVersion, Available = x.Available,
                // This authored fixture intentionally has no image. Keep its explanatory fallback offline,
                // while real illustrations still require complete, checksum-verified packaged assets.
                BlocksJson = ContentJson.Write(ContentJson.Read<ContentBlock[]>(x.BlocksJson).Select(b => b.Kind == "image" && b.Url == "https://example.invalid/sensei-fixture-unavailable.svg" ? new ContentBlock("paragraph", "Illustration unavailable: " + b.Alt) : b).ToArray()) }).ToArray();
        var exerciseIds = exercises.Select(x => x.Id).ToArray();
        var links = (await store.Read<ExerciseConcept>(x => exerciseIds.Contains(x.ExerciseVersionId), ct)).OrderBy(x => x.Id).ToArray();
        var roadmaps = new List<OfflineRoadmap>();
        foreach (var roadmap in (await store.Read<RoadmapVersion>(x => x.Available, ct)).OrderBy(x => x.Id))
            roadmaps.Add(new(roadmap, (await store.Read<RoadmapStage>(x => x.RoadmapVersionId == roadmap.Id, ct)).OrderBy(x => x.Position).ToArray()));
        var offlineTopics = topics.Select(t => new OfflineTopic(new(t.Concept.Id, t.Concept.Key, t.Concept.Name, t.Concept.Description, t.Concept.Locale, t.Concept.Difficulty, t.Concept.IsActive, t.Concept.CreatedAt, t.Concept.Version), t.Relations, t.MaterialVersions, t.AvailableFamilies)).ToArray();
        var assets = new List<OfflineAsset>();
        var blocks = materials.SelectMany(x => ContentJson.Read<ContentBlock[]>(x.BlocksJson)).Concat(exercises.SelectMany(x => ContentJson.Read<ContentBlock[]>(x.PromptJson)));
        foreach (var url in blocks.Where(x => x.Kind == "image").Select(x => x.Url).Distinct())
        {
            // Only explicitly packaged authored assets; downloading arbitrary URLs here would introduce SSRF.
            var source = offlinePolicy.Assets.SingleOrDefault(x => x.Url == url) ?? throw new ArgumentException("An offline image must have a packaged asset.");
            if (source.ContentType is not ("image/png" or "image/jpeg" or "image/webp" or "image/avif")) throw new ArgumentException("Unsupported offline image.");
            var bytes = Convert.FromBase64String(source.Base64);
            assets.Add(new(source.Url, source.ContentType, source.Base64, Convert.ToHexStringLower(SHA256.HashData(bytes))));
        }
        var packs = await store.Read<LearningPackVersion>(_ => true, ct);
        var identities = materials.Select(material => new OfflineMaterialIdentity(material.Id, ReadingMaterialIdentity.For(material, packs.SingleOrDefault(pack => pack.Id == material.PackVersionId)))).ToArray();
        var content = ContentJson.Write(new OfflinePackContent(offlineTopics, materials, exercises, links, roadmaps.ToArray(), assets.ToArray(), identities));
        var digest = Hash(content);
        if (!(await store.Read<OfflinePackGrant>(x => x.OwnerId == owner && x.Digest == digest, ct)).Any())
            store.Add(new OfflinePackGrant { OwnerId = owner, Digest = digest, ContentJson = content, IssuedAt = clock.GetUtcNow() });
        return new OfflinePack(new("personal-library", digest, "en", 1, "0.1.0", SelectionPolicy.Version, offlinePolicy.Version, offlinePolicy.ReviewIntervals, Encoding.UTF8.GetByteCount(content), digest, exerciseIds, materials.Select(x => x.Id).ToArray()), content);
    }, ct);

    public async Task<SyncResult[]> Push(Guid owner, Guid device, SyncCommand[] operations, CancellationToken ct)
    {
        if (operations is null || operations.Length > 50) throw new ArgumentException("Use a batch of at most 50 operations.");
        await Required<OfflineDevice>(x => x.OwnerId == owner && x.Id == device, ct);
        var results = new List<SyncResult>();
        foreach (var operation in operations)
        {
            if (operation.DeviceId != device || operation.OperationId == Guid.Empty || operation.SchemaVersion != 1 || operation.ClientSequence < 1 || operation.TargetId == Guid.Empty)
            { results.Add(new(operation.OperationId, "rejected", "invalid_operation")); continue; }
            var digest = Hash(Canonical(ContentJson.Write(operation)));
            try
            {
                results.Add(await tx.RunAsync(async () =>
                {
                    await OwnerLock(owner, ct);
                    var previous = (await store.Read<SyncOperationReceipt>(x => x.OwnerId == owner && x.OperationId == operation.OperationId, ct)).SingleOrDefault();
                    if (previous is not null) return previous.Digest == digest ? ContentJson.Read<SyncResult>(previous.ResultJson) : new(operation.OperationId, "conflict", "operation_content_changed");
                    foreach (var dependency in operation.DependsOn ?? [])
                    {
                        var receipt = (await store.Read<SyncOperationReceipt>(x => x.OwnerId == owner && x.OperationId == dependency, ct)).SingleOrDefault();
                        if (receipt is null || ContentJson.Read<SyncResult>(receipt.ResultJson).Status != "accepted") return new(operation.OperationId, "deferred", "dependency_pending");
                    }
                    var result = await ApplyOffline(owner, operation, ct);
                    store.Add(new SyncOperationReceipt { OwnerId = owner, OperationId = operation.OperationId, Digest = digest, ResultJson = ContentJson.Write(result) });
                    return result;
                }, ct));
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ResourceNotFoundException or ConcurrencyConflictException or DuplicateResourceException or ResourceInUseException or JsonException)
            {
                // A failed domain transaction is rolled back before persisting its safe rejection receipt.
                var result = new SyncResult(operation.OperationId, error is ConcurrencyConflictException or InvalidOperationException or DuplicateResourceException ? "conflict" : "rejected", error is ResourceNotFoundException ? "deleted_or_unavailable" : error is ConcurrencyConflictException ? "version_conflict" : "operation_not_allowed");
                results.Add(await tx.RunAsync(async () =>
                {
                    await OwnerLock(owner, ct);
                    var receipt = (await store.Read<SyncOperationReceipt>(x => x.OwnerId == owner && x.OperationId == operation.OperationId, ct)).SingleOrDefault();
                    if (receipt is not null) return receipt.Digest == digest ? ContentJson.Read<SyncResult>(receipt.ResultJson) : new(operation.OperationId, "conflict", "operation_content_changed");
                    store.Add(new SyncOperationReceipt { OwnerId = owner, OperationId = operation.OperationId, Digest = digest, ResultJson = ContentJson.Write(result) });
                    return result;
                }, ct));
            }
        }
        return results.ToArray();
    }

    private async Task<SyncResult> ApplyOffline(Guid owner, SyncCommand operation, CancellationToken ct)
    {
        offlineOperation = operation;
        T Payload<T>() => operation.Payload.Deserialize<T>(ContentJson.Options) ?? throw new ArgumentException("Missing payload.");
        int Version() => operation.BaseVersion is >= 1 ? operation.BaseVersion.Value : throw new ArgumentException("A base version is required.");
        var id = operation.TargetId;
        switch (operation.Kind)
        {
            case "session.create":
            {
                var input = Payload<OfflineSessionInput>();
                var grant = await Required<OfflinePackGrant>(x => x.OwnerId == owner && x.Digest == input.PackDigest, ct);
                var pack = ContentJson.Read<OfflinePackContent>(grant.ContentJson);
                var setup = input.Setup ?? throw new ArgumentException("Session setup is required.");
                if (setup.Count is not (3 or 5 or 10) || setup.FeedbackPolicy != "Immediate" || string.IsNullOrWhiteSpace(setup.Locale) || input.Items is null || input.Items.Length < 1 || input.Items.Length > setup.Count || input.Items.Any(x => x is null || x.Id == Guid.Empty) || input.Items.Select(x => x.Id).Distinct().Count() != input.Items.Length) throw new ArgumentException("Invalid offline session.");
                var selected = input.Items.Select(item => pack.Exercises.SingleOrDefault(x => x.Id == item.ExerciseVersionId) ?? throw new ArgumentException("Exercise was not downloaded.")).ToArray();
                if (selected.Select(x => x.FamilyId).Distinct().Count() != selected.Length) throw new ArgumentException("Duplicate exercise family.");
                HashSet<Guid> GrantedScope(Guid root)
                {
                    if (!pack.Topics.Any(x => x.Concept.Id == root)) throw new ArgumentException("Topic was not downloaded.");
                    var result = new HashSet<Guid> { root };
                    var relations = pack.Topics.SelectMany(x => x.Relations).Where(x => x.Kind == RelationKind.PartOf).ToArray();
                    var changed = true;
                    while (changed) { changed = false; foreach (var edge in relations) if (result.Contains(edge.TargetId) && result.Add(edge.SourceId)) changed = true; }
                    return result;
                }
                var scope = setup.ConceptId is { } root ? GrantedScope(root) : null;
                if (setup.RoadmapStageId is { } stageId)
                {
                    var stage = pack.Roadmaps.SelectMany(x => x.Stages).SingleOrDefault(x => x.Id == stageId) ?? throw new ArgumentException("Stage was not downloaded.");
                    scope = GrantedScope(stage.ConceptId);
                    if (setup.EnrollmentId is { } enrollmentId) await Required<RoadmapEnrollment>(x => x.OwnerId == owner && x.Id == enrollmentId && x.RoadmapVersionId == stage.RoadmapVersionId, ct);
                }
                foreach (var exercise in selected)
                {
                    if (scope is not null && !scope.Contains(exercise.PrimaryConceptId) || setup.Types is { Length: > 0 } && !setup.Types.Contains(exercise.Type)) throw new ArgumentException("Exercise outside session scope.");
                }
                if (!PracticeNavigation.IsReturnContext(setup.ReturnContext)) throw new ArgumentException("Invalid return context.");
                store.Add(new LearningSession { Id = id, OwnerId = owner, ConceptId = setup.ConceptId, RoadmapStageId = setup.RoadmapStageId, EnrollmentId = setup.EnrollmentId, RequestedCount = setup.Count, ActualCount = input.Items.Length, ReturnContext = setup.ReturnContext, CreatedAt = clock.GetUtcNow(), UpdatedAt = clock.GetUtcNow() });
                for (var index = 0; index < input.Items.Length; index++) store.Add(new SessionItem { Id = input.Items[index].Id, OwnerId = owner, SessionId = id, ExerciseVersionId = input.Items[index].ExerciseVersionId, Position = index });
                if (setup.EnrollmentId is { } e && setup.RoadmapStageId is { } s) await Traverse(owner, e, s, "Practiced", ct);
                Event(owner, operation.OperationId, "Started", id);
                return new(operation.OperationId, "accepted", OutcomeId: id, Version: 1);
            }
            case "session.command":
            {
                var command = Payload<OfflineItemAction>();
                CommandOutcome outcome;
                if (command.Action == "draft") outcome = await SaveDraft(owner, id, command.ItemId!.Value, Version(), operation.OperationId, new(command.Command.Answer, command.Command.Note), ct);
                else if (command.ItemId is { } item) outcome = await ItemAction(owner, id, item, Version(), command.Action, command.Command with { OperationId = operation.OperationId }, ct);
                else outcome = await Lifecycle(owner, id, Version(), operation.OperationId, command.Action, ct);
                // Device times are provenance only. Scheduling and cooldown use server receipt time.
                return new(operation.OperationId, "accepted", OutcomeId: outcome.OutcomeId, Version: outcome.ReceiptVersion);
            }
            case "goal.save":
            {
                var existing = (await store.Read<LearningGoal>(x => x.OwnerId == owner && x.Id == id, ct)).SingleOrDefault();
                if (operation.BaseVersion is not null && existing is null) throw new ResourceNotFoundException();
                if (existing is not null && operation.BaseVersion is null) throw new InvalidOperationException("Goal already exists.");
                var goal = await SaveGoal(owner, existing?.Id, existing is null ? null : Version(), Payload<GoalInput>(), ct, id);
                return new(operation.OperationId, "accepted", OutcomeId: goal.Id, Version: goal.Version);
            }
            case "goal.archive":
            {
                var goal = await ArchiveGoal(owner, id, Version(), ct);
                return new(operation.OperationId, "accepted", OutcomeId: id, Version: goal.Version);
            }
            case "roadmap.enroll":
            {
                var input = Payload<OfflineEnrollment>();
                await Required<RoadmapVersion>(x => x.Id == input.RoadmapVersionId && x.Available, ct);
                if ((await store.Read<RoadmapEnrollment>(x => x.OwnerId == owner && x.RoadmapVersionId == input.RoadmapVersionId, ct)).Any()) throw new InvalidOperationException("Roadmap already enrolled.");
                var stage = (await store.Read<RoadmapStage>(x => x.RoadmapVersionId == input.RoadmapVersionId, ct)).OrderBy(x => x.Position).FirstOrDefault();
                store.Add(new RoadmapEnrollment { Id = id, OwnerId = owner, RoadmapVersionId = input.RoadmapVersionId, CurrentStageId = stage?.Id });
                return new(operation.OperationId, "accepted", OutcomeId: id, Version: 1);
            }
            case "roadmap.update":
            {
                var input = Payload<OfflineEnrollmentUpdate>();
                if (input.Traversal == "Practiced") throw new ArgumentException("Practice must originate from a session.");
                var outcome = await UpdateEnrollment(owner, id, Version(), operation.OperationId, input.Paused, input.StageId, input.Traversal, ct);
                return new(operation.OperationId, "accepted", OutcomeId: id, Version: outcome.ReceiptVersion);
            }
            case "profile.assessment":
            case "profile.interest":
            {
                var input = Payload<PreferenceInput>();
                if (input.ConceptId != id) throw new ArgumentException("Concept mismatch.");
                await Required<Concept>(x => x.Id == id && x.IsActive, ct);
                var preference = (await store.Read<LearningPreference>(x => x.OwnerId == owner && x.ConceptId == id, ct)).SingleOrDefault();
                if (preference is null) { preference = new() { OwnerId = owner, ConceptId = id }; store.Add(preference); }
                if (operation.Kind == "profile.assessment")
                {
                    VersionPrecondition.RequireCurrent(preference.AssessmentVersion, operation.BaseVersion ?? 0);
                    if (input.SelfAssessment is not ("Unfamiliar" or "PartlyFamiliar" or "Confident")) throw new ArgumentException("Invalid self-assessment.");
                    preference.SelfAssessment = input.SelfAssessment; preference.AssessmentVersion++;
                    return new(operation.OperationId, "accepted", OutcomeId: id, Version: preference.AssessmentVersion);
                }
                if (input.Interested is null) throw new ArgumentException("Interest is required.");
                // Retain removals as tombstones: stale additions cannot restore a removed interest.
                VersionPrecondition.RequireCurrent(preference.InterestVersion, operation.BaseVersion ?? 0);
                preference.Interested = input.Interested.Value; preference.InterestVersion++;
                return new(operation.OperationId, "accepted", OutcomeId: id, Version: preference.InterestVersion);
            }
            case "material.view":
                await MaterialView(owner, operation.OperationId, id, ct);
                return new(operation.OperationId, "accepted", OutcomeId: id);
            default: throw new ArgumentException("Unsupported offline command.");
        }
    }

    public async Task<ReviewDue[]> Reviews(Guid owner, CancellationToken ct)
    {
        var attempts = await store.Read<LearningAttempt>(x => x.OwnerId == owner, ct);
        var results = (await store.Read<ExerciseResult>(x => x.OwnerId == owner, ct)).ToDictionary(x => x.AttemptId);
        var ids = attempts.Select(x => x.ExerciseVersionId).ToArray();
        var links = await store.Read<ExerciseConcept>(x => ids.Contains(x.ExerciseVersionId), ct);
        return links.GroupBy(x => x.ConceptId).Select(g =>
        {
            var versions = g.Select(x => x.ExerciseVersionId).ToHashSet();
            return offlinePolicy.Schedule(g.Key, attempts.Where(x => versions.Contains(x.ExerciseVersionId) && results.ContainsKey(x.Id)).Select(x => new ReviewObservation(x.SessionId, results[x.Id].Score, x.Assisted, x.AnswerAware, x.ReceivedAt)));
        }).OfType<ReviewDue>().ToArray();
    }

    public Task<SyncPage> Pull(Guid owner, string? cursor, bool snapshot, CancellationToken ct) => tx.RunConsistentAsync(async () =>
    {
        await OwnerLock(owner, ct);
        var head = (await store.Read<SyncHead>(x => x.Id == owner, ct)).SingleOrDefault();
        if (head is null) { head = new SyncHead { Id = owner }; store.Add(head); }
        var sessions = new List<SessionView>();
        foreach (var session in (await store.Read<LearningSession>(x => x.OwnerId == owner, ct)).OrderBy(x => x.Id)) sessions.Add(await Session(owner, session.Id, ct));
        var roadmaps = new List<RoadmapView>();
        foreach (var roadmap in (await store.Read<RoadmapVersion>(x => x.Available, ct)).OrderBy(x => x.Id)) roadmaps.Add(await Roadmap(owner, roadmap.Id, ct));
        var data = new OfflineSnapshot(sessions.ToArray(), await Goals(owner, ct), roadmaps.ToArray(), await Knowledge(owner, null, ct), (await store.Read<LearningPreference>(x => x.OwnerId == owner, ct)).OrderBy(x => x.ConceptId).ToArray(), await Reviews(owner, ct), (await store.Read<LearningEvent>(x => x.OwnerId == owner, ct)).OrderBy(x => x.ReceivedAt).ThenBy(x => x.Id).ToArray(), (await store.Read<Concept>(x => !x.IsActive, ct)).Select(x => x.Id).Order().ToArray());
        var json = ContentJson.Write(data);
        var digest = Hash(json);
        var changes = (await store.Read<SyncChange>(x => x.OwnerId == owner, ct)).OrderBy(x => x.Sequence).ToList();
        if (digest != head.Digest || changes.Count == 0)
        {
            head.Sequence++; head.Digest = digest; head.SnapshotJson = json;
            var change = new SyncChange { OwnerId = owner, Sequence = head.Sequence, Digest = digest, SnapshotJson = json };
            store.Add(change); changes.Add(change);
        }
        // A small retained, owner-ordered feed of complete projections is sufficient for the personal v1.
        // Cursors older than this window must use a snapshot; receipts are never expired with the feed.
        foreach (var old in changes.Where(x => x.Sequence <= head.Sequence - 100).ToArray()) { store.Remove(old); changes.Remove(old); }
        var known = cursor is null ? null : changes.FirstOrDefault(x => Cursor(owner, x.Sequence, x.Digest) == cursor);
        var reset = cursor is not null && known is null;
        var selected = snapshot || cursor is null || reset ? changes.Last() : changes.FirstOrDefault(x => x.Sequence > known!.Sequence);
        var selectedData = selected is null ? null : selected.Sequence == head.Sequence ? data : ContentJson.Read<OfflineSnapshot>(selected.SnapshotJson);
        var sequence = selected?.Sequence ?? head.Sequence;
        var tombstones = selectedData is null ? [] : selectedData.DeletedConceptIds.Select(x => new SyncTombstone("concept", x))
            .Concat(selectedData.Goals.Where(x => x.Goal.Archived).Select(x => new SyncTombstone("goal", x.Goal.Id)))
            .Concat(selectedData.Preferences.Where(x => !x.Interested && x.InterestVersion > 0).Select(x => new SyncTombstone("interest", x.ConceptId))).ToArray();
        return new SyncPage(Cursor(owner, sequence, selected?.Digest ?? head.Digest), reset && !snapshot, selectedData, clock.GetUtcNow(), sequence, sequence < head.Sequence, tombstones);
    }, ct);

    private static string Cursor(Guid owner, long sequence, string digest) => Convert.ToBase64String(Encoding.UTF8.GetBytes($"sync-v1:{owner}:{sequence}:{digest}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
public sealed record OfflineItemAction(string Action, Guid? ItemId, ItemCommand Command);
public sealed record OfflineEnrollment(Guid RoadmapVersionId);
public sealed record OfflineEnrollmentUpdate(bool Paused, Guid? StageId, string? Traversal);
