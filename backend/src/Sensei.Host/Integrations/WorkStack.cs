using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Modules.Evidence.Domain;

namespace Sensei.Host.Integrations;

public sealed record WorkTechnology(string Name, Guid[] CheckIds);

public static class WorkStack
{
    public static async Task<WorkTechnology[]> Read(SenseiDbContext db, Guid owner, CancellationToken ct)
    {
        var evidence = await (from contribution in db.Set<CodeQuizConceptContribution>().AsNoTracking()
            join observation in db.Set<EvidenceObservation>().AsNoTracking() on contribution.ObservationId equals observation.Id
            where contribution.OwnerId == owner && observation.OwnerId == owner && contribution.IsCurrent
            select new { contribution.StageFingerprint, observation.Status }).ToArrayAsync(ct);
        var excluded = evidence.GroupBy(x => x.StageFingerprint).Where(g => !g.Any(x => x.Status == EvidenceStatus.Active)).Select(g => g.Key).ToHashSet();
        // Work provenance is independent of answer scores. Include unscorable checks,
        // collapse repeat assessments of a stage, and exclude withdrawn/disputed evidence.
        var history = await db.Set<CodeQuizAssessment>().AsNoTracking().Where(x => x.OwnerId == owner).ToArrayAsync(ct);
        var checks = history.Where(x => !excluded.Contains(x.StageFingerprint)).GroupBy(x => x.StageFingerprint)
            .Select(g => g.OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id).First()).ToArray();
        return checks.SelectMany(check => WorkTechnologyPolicy.Detect(
                JsonSerializer.Deserialize<CodeQuizImport>(check.PayloadJson, CodeQuizContract.Json)!.Questions.Select(q => q.CodeReference))
                .Select(name => new { name, check.Id }))
            .GroupBy(x => x.name).OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(g => new WorkTechnology(g.Key, g.Select(x => x.Id).Distinct().Order().ToArray())).ToArray();
    }
}
