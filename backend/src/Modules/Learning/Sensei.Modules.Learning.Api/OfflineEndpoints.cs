using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sensei.BuildingBlocks.Api;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Api;

public sealed record DeviceRequest(Guid DeviceId);
public sealed record SyncOperationRequest(Guid OperationId, int SchemaVersion, Guid DeviceId, long ClientSequence, DateTimeOffset RecordedAt, string Kind, Guid TargetId, string? BaseVersionToken, JsonElement Payload, Guid[]? DependsOn);
public sealed record PushRequest(Guid DeviceId, SyncOperationRequest[] Operations);
public sealed record SyncReceiptResource(Guid OperationId, string Status, string? Code, Guid? OutcomeId, string? VersionToken);
public sealed record PushResource(SyncReceiptResource[] Receipts);
public sealed record OfflineSnapshotResource(SessionResource[] Sessions, GoalResource[] Goals, RoadmapResource[] Roadmaps, KnowledgeResource[] Knowledge, LearningPreference[] Preferences, ReviewDue[] Reviews, LearningEvent[] Activity, Guid[] DeletedConceptIds);
public sealed record SyncChangeResource(long Sequence, string Kind, OfflineSnapshotResource Snapshot, SyncTombstone[] Tombstones);
public sealed record SyncPageResource(string Cursor, bool ResetRequired, DateTimeOffset ServerTime, OfflineSnapshotResource? Snapshot, long Sequence, bool HasMore, SyncChangeResource[] Changes);
public static class OfflineEndpoints
{
    public static IEndpointRouteBuilder MapOfflineLearning(this IEndpointRouteBuilder endpoints)
    {
        var sync = endpoints.MapGroup("/api/v1/sync").RequireAuthorization().WithTags("Offline synchronization");
        sync.MapPost("/devices", async (DeviceRequest body, HttpContext c, LearningRuntime runtime, CancellationToken ct) =>
        {
            await runtime.RegisterDevice(c.OwnerId(), body.DeviceId, ct);
            return Results.Ok(new { body.DeviceId });
        }).WithName("RegisterOfflineDevice").Produces<DeviceRequest>();
        sync.MapPost("/push", async (PushRequest body, HttpContext c, LearningRuntime runtime, CancellationToken ct) =>
        {
            if (body.Operations is null || body.Operations.Length > 50) throw new ArgumentException("Use at most 50 operations.");
            var commands = body.Operations.Select(o => new SyncCommand(o.OperationId, o.SchemaVersion, o.DeviceId, o.ClientSequence, o.RecordedAt, o.Kind, o.TargetId, ReadVersion(o.BaseVersionToken), o.Payload, o.DependsOn)).ToArray();
            var receipts = await runtime.Push(c.OwnerId(), body.DeviceId, commands, ct);
            return Results.Ok(new PushResource(receipts.Select(x => new SyncReceiptResource(x.OperationId, x.Status, x.Code, x.OutcomeId, x.Version is { } v ? HttpContract.VersionToken(v) : null)).ToArray()));
        }).WithName("PushOfflineOperations").Produces<PushResource>();
        sync.MapGet("/pull", async (string? cursor, HttpContext c, LearningRuntime runtime, CancellationToken ct) => Page(await runtime.Pull(c.OwnerId(), cursor, false, ct))).WithName("PullOfflineChanges").Produces<SyncPageResource>();
        sync.MapGet("/snapshot", async (HttpContext c, LearningRuntime runtime, CancellationToken ct) => Page(await runtime.Pull(c.OwnerId(), null, true, ct))).WithName("GetOfflineSnapshot").Produces<SyncPageResource>();
        var packs = endpoints.MapGroup("/api/v1/learning/offline-packs").RequireAuthorization().WithTags("Offline learning packs");
        packs.MapGet("/", async (HttpContext c, LearningRuntime runtime, CancellationToken ct) => Results.Ok(new { items = new[] { (await runtime.DownloadPack(c.OwnerId(), ct)).Manifest }, nextCursor = (string?)null })).WithName("ListOfflinePacks");
        packs.MapGet("/personal-library", async (HttpContext c, LearningRuntime runtime, CancellationToken ct) => Results.Ok(await runtime.DownloadPack(c.OwnerId(), ct))).WithName("DownloadOfflinePack").Produces<OfflinePack>();
        return endpoints;
    }
    private static int? ReadVersion(string? token)
    {
        if (token is null) return null;
        try { return HttpContract.RequireVersion('"' + token + '"'); }
        catch (ApiContractException) { return int.MinValue; }
    }
    private static IResult Page(SyncPage page)
    {
        var resource = page.Snapshot is not { } s ? null : new OfflineSnapshotResource(
            s.Sessions.Select(LearningRuntimeEndpoints.Map).ToArray(), s.Goals.Select(LearningRuntimeEndpoints.Map).ToArray(),
            s.Roadmaps.Select(v => new RoadmapResource(v.Roadmap, v.Enrollment is null ? null : LearningRuntimeEndpoints.Map(v.Enrollment), v.Stages.Select(x => new StageResource(x.Stage, x.Traversal, x.EvidenceStatus, x.Evidence is null ? null : LearningRuntimeEndpoints.Map(x.Evidence), x.AvailableFamilies)).ToArray())).ToArray(),
            s.Knowledge.Select(LearningRuntimeEndpoints.Map).ToArray(), s.Preferences, s.Reviews, s.Activity, s.DeletedConceptIds);
        return Results.Ok(new SyncPageResource(page.Cursor, page.ResetRequired, page.ServerTime, resource, page.Sequence, page.HasMore, resource is null ? [] : [new(page.Sequence, "snapshot", resource, page.Tombstones)]));
    }
}
