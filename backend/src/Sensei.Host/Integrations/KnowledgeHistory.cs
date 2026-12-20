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
    private sealed record RecentPractice(Guid Id, Guid RunId, Guid ConceptId, DateTimeOffset ReceivedAt, double Score, string? Title);

    internal static async Task<(KnowledgeActivity[] Changes, ILookup<Guid, PracticeEvidence> Evidence)> Read(
        SenseiDbContext db, Guid owner, Guid? attempt, CancellationToken ct, Guid? session = null, bool includeAllConcepts = false)
    {
        var practice = await db.Set<KnowledgeChange>().Where(x => x.OwnerId == owner && (attempt == null || x.AttemptId == attempt) && (session == null || x.SessionId == session))
            .OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).Take(20)
            .Select(x => new { x.Id, x.SessionId, x.ReceivedAt, x.ImpactsJson }).ToArrayAsync(ct);
        var activity = new List<KnowledgeActivity>();
        var pending = new List<(KnowledgeActivity Activity, KnowledgeImpact[] Impacts)>();
        static KnowledgeImpact[] Parse(string json) => JsonSerializer.Deserialize<KnowledgeImpact[]>(json, KnowledgeChange.Json) ?? [];
        foreach (var x in practice)
            pending.Add((new(x.Id, "practice", "Learning practice", x.ReceivedAt, $"/practice/sessions/{x.SessionId}", []), Parse(x.ImpactsJson)));

        RecentPractice[] results = [];
        if (attempt is null && session is null)
        {
            var checks = await db.Set<CodeQuizAssessment>().Where(x => x.OwnerId == owner)
                .OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).Take(20)
                .Select(x => new { x.Id, x.Title, x.ReceivedAt, x.ImpactJson }).ToArrayAsync(ct);
            foreach (var x in checks)
                pending.Add((new(x.Id, "codeCheck", x.Title, x.ReceivedAt, $"/practice/code-checks?check={x.Id}", []), Parse(x.ImpactJson)));

            results = await db.Database.SqlQuery<RecentPractice>($"""
                SELECT e.id AS "Id", e.run_id AS "RunId", e.concept_id AS "ConceptId",
                       e.received_at AS "ReceivedAt", e.score AS "Score", r.definition_json ->> 'title' AS "Title"
                FROM learning.practice_evidence e
                JOIN learning.practice_runs r ON r.id = e.run_id AND r.owner_id = e.owner_id
                WHERE e.owner_id = {owner}
                ORDER BY e.received_at DESC, e.id DESC LIMIT 20
                """).ToArrayAsync(ct);
        }

        var recentConcepts = results.Select(x => x.ConceptId).Distinct().ToArray();
        var ids = pending.SelectMany(x => x.Impacts).Select(x => x.ConceptId).Union(recentConcepts).ToArray();
        var names = ids.Length == 0 ? new Dictionary<Guid, string>() : await db.Set<Concept>()
            .Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        foreach (var (item, impacts) in pending)
            activity.Add(item with { Impacts = impacts.Select(x => new KnowledgeActivityImpact(x.ConceptId,
                names.GetValueOrDefault(x.ConceptId, "Topic"), x.Before, x.After, x.Score, x.Applied)).ToArray() });

        PracticeEvidence[] inputs = [];
        if (results.Length > 0)
        {
            // Before the oldest visible event only the latest result per family can count.
            // Keep each later timestamp so that simultaneous results share the same before/after estimates.
            var cutoff = results[^1].ReceivedAt;
            inputs = await db.Set<PracticeEvidence>().FromSql($"""
                SELECT DISTINCT ON (concept_id, family, bucket) *
                FROM (SELECT *, CASE WHEN received_at >= {cutoff} THEN received_at END AS bucket
                      FROM learning.practice_evidence
                WHERE owner_id = {owner} AND ({includeAllConcepts} OR concept_id = ANY({recentConcepts}))) AS evidence
                ORDER BY concept_id, family, bucket, received_at DESC, id DESC
                """).AsNoTracking().Select(x => new PracticeEvidence { Id = x.Id, ConceptId = x.ConceptId, Family = x.Family,
                    Score = x.Score, Weight = x.Weight, ReceivedAt = x.ReceivedAt }).ToArrayAsync(ct);
        }
        var byConcept = inputs.ToLookup(x => x.ConceptId);
        foreach (var x in results)
        {
            var rows = byConcept[x.ConceptId];
            activity.Add(new(x.Id, "practice", x.Title ?? "New practice case", x.ReceivedAt, $"/practice/runs/{x.RunId}",
                [new(x.ConceptId, names.GetValueOrDefault(x.ConceptId, "Topic"),
                    PracticeEstimatePolicy.Estimate(rows.Where(p => p.ReceivedAt < x.ReceivedAt)),
                    PracticeEstimatePolicy.Estimate(rows.Where(p => p.ReceivedAt <= x.ReceivedAt)), x.Score, true)]));
        }
        return (activity.OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).Take(20).ToArray(), byConcept);
    }

    public static void MapKnowledgeHistory(this WebApplication app) => app.MapGet("/api/v1/learning/knowledge-changes",
        async (HttpContext c, Guid? attemptId, Guid? sessionId, SenseiDbContext db, TransactionRunner tx) => await tx.RunConsistentAsync(async () =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok((await Read(db, c.OwnerId(), attemptId, c.RequestAborted, sessionId)).Changes);
        }, c.RequestAborted)).RequireAuthorization().WithName("GetKnowledgeChanges").WithTags("Learning");
}
