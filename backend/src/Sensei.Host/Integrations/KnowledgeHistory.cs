using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Integrations;

public sealed record KnowledgeActivityImpact(Guid ConceptId, string Name, double? Before, double? After, double? Score, bool Applied);
public sealed record KnowledgeActivity(Guid Id, string Kind, string Title, DateTimeOffset ReceivedAt, string Path, KnowledgeActivityImpact[] Impacts);

internal sealed class KnowledgeChangeOwnerMapping : IEntityTypeConfiguration<KnowledgeChange>
{
    public void Configure(EntityTypeBuilder<KnowledgeChange> b)
    {
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LearningAttempt>().WithMany().HasForeignKey(x => new { x.OwnerId, x.AttemptId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

public static class KnowledgeHistory
{
    public static async Task<KnowledgeActivity[]> Read(SenseiDbContext db, Guid owner, Guid? attempt, CancellationToken ct, Guid? session = null)
    {
        var names = await db.Set<Concept>().AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        KnowledgeActivityImpact[] Impacts(string json) => (JsonSerializer.Deserialize<KnowledgeImpact[]>(json, KnowledgeChange.Json) ?? [])
            .Select(x => new KnowledgeActivityImpact(x.ConceptId, names.GetValueOrDefault(x.ConceptId, "Topic"), x.Before, x.After, x.Score, x.Applied)).ToArray();
        var practice = await db.Set<KnowledgeChange>().AsNoTracking().Where(x => x.OwnerId == owner && (attempt == null || x.AttemptId == attempt) && (session == null || x.SessionId == session))
            .OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).Take(20).ToArrayAsync(ct);
        var activity = practice.Select(x => new KnowledgeActivity(x.Id, "practice", "Learning practice", x.ReceivedAt,
            $"/practice/sessions/{x.SessionId}", Impacts(x.ImpactsJson))).ToList();
        if (attempt is null && session is null)
        {
            var checks = await db.Set<CodeQuizAssessment>().AsNoTracking().Where(x => x.OwnerId == owner)
                .OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).Take(20).ToArrayAsync(ct);
            activity.AddRange(checks.Select(x => new KnowledgeActivity(x.Id, "codeCheck", x.Title, x.ReceivedAt,
                $"/practice/code-checks?check={x.Id}", Impacts(x.ImpactJson))));
        }
        if (attempt is null && session is null)
        {
            var results = await db.Set<PracticeEvidence>().AsNoTracking().Where(x => x.OwnerId == owner).OrderByDescending(x => x.ReceivedAt).Take(20).ToArrayAsync(ct);
            var allResults = await db.Set<PracticeEvidence>().AsNoTracking().Where(x => x.OwnerId == owner).ToArrayAsync(ct);
            activity.AddRange(results.Select(x => new KnowledgeActivity(x.Id, "practice", "New practice case", x.ReceivedAt, $"/practice/runs/{x.RunId}",
                [new(x.ConceptId, names.GetValueOrDefault(x.ConceptId, "Topic"), PracticeEstimatePolicy.Estimate(allResults.Where(p=>p.ConceptId==x.ConceptId && p.ReceivedAt<x.ReceivedAt)),
                PracticeEstimatePolicy.Estimate(allResults.Where(p=>p.ConceptId==x.ConceptId && p.ReceivedAt<=x.ReceivedAt)),x.Score,true)])));
        }
        return activity.OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).Take(20).ToArray();
    }

    public static void MapKnowledgeHistory(this WebApplication app) => app.MapGet("/api/v1/learning/knowledge-changes",
        async (HttpContext c, Guid? attemptId, Guid? sessionId, SenseiDbContext db, TransactionRunner tx) => await tx.RunConsistentAsync(async () =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await Read(db, c.OwnerId(), attemptId, c.RequestAborted, sessionId));
        }, c.RequestAborted)).RequireAuthorization().WithName("GetKnowledgeChanges").WithTags("Learning");
}
