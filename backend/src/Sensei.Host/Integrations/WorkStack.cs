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
        => (await Load(db, owner, false, ct)).Technologies;

    internal static Task<(WorkTechnology[] Technologies, Dictionary<Guid, int> ByConcept, int Count)> Profile(
        SenseiDbContext db, Guid owner, CancellationToken ct) => Load(db, owner, true, ct);

    private static async Task<(WorkTechnology[] Technologies, Dictionary<Guid, int> ByConcept, int Count)> Load(
        SenseiDbContext db, Guid owner, bool includeCounts, CancellationToken ct)
    {
        var evidence = await (from contribution in db.Set<CodeQuizConceptContribution>().AsNoTracking()
            join observation in db.Set<EvidenceObservation>().AsNoTracking() on contribution.ObservationId equals observation.Id
            where contribution.OwnerId == owner && observation.OwnerId == owner && contribution.IsCurrent
            select new { contribution.StageFingerprint, observation.Status }).ToArrayAsync(ct);
        var excluded = evidence.GroupBy(x => x.StageFingerprint).Where(g => !g.Any(x => x.Status == EvidenceStatus.Active)).Select(g => g.Key).ToHashSet();
        // Work provenance is independent of answer scores. Include unscorable checks,
        // collapse repeat assessments of a stage, and exclude withdrawn/disputed evidence.
        var history = db.Set<CodeQuizAssessment>().Where(x => x.OwnerId == owner)
            .OrderByDescending(x => x.ReceivedAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.StageFingerprint, x.PayloadJson });
        var byConcept = new Dictionary<Guid, int>();
        var technologies = new Dictionary<string, List<Guid>>(StringComparer.Ordinal);
        var count = 0;
        await foreach (var check in history.AsAsyncEnumerable().WithCancellation(ct))
        {
            count++;
            var latest = excluded.Add(check.StageFingerprint);
            if (!latest && !includeCounts) continue;
            var questions = JsonSerializer.Deserialize<CodeQuizImport>(check.PayloadJson, CodeQuizContract.Json)!.Questions;
            if (includeCounts)
                foreach (var id in questions.SelectMany(CodeQuizContract.Concepts).Distinct())
                    byConcept[id] = byConcept.GetValueOrDefault(id) + 1;
            if (!latest) continue;
            foreach (var name in WorkTechnologyPolicy.Detect(questions.Select(q => q.CodeReference)).Distinct())
            {
                if (!technologies.TryGetValue(name, out var ids)) technologies[name] = ids = [];
                ids.Add(check.Id);
            }
        }
        return (technologies.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new WorkTechnology(x.Key, x.Value.Order().ToArray())).ToArray(), byConcept, count);
    }
}
