using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.AccountLinks;

public sealed record RetainedWorkConcept(Guid ConceptId, string Name, string Key, double? Value, long Version, Guid? ReportId,
    bool Observed = false, Guid[]? ObservationReportIds = null);
public sealed record RetainedWorkTechnology(string Name, Guid[] ReportIds);
public static class WorkKnowledgeProjection
{
    public static async Task<RetainedWorkConcept[]> Concepts(SenseiDbContext db, Guid owner, CancellationToken ct)
    {
        var states = await db.Set<RetainedWorkKnowledge>().AsNoTracking().Where(x => x.PersonalId == owner).ToArrayAsync(ct);
        var saved = await db.Set<PrivateKnowledgeReport>().AsNoTracking().Where(x => x.PersonalId == owner &&
            (x.State == "Applied" || x.State == "HistoryOnly" || x.State == "Superseded") && x.Payload != "").ToArrayAsync(ct);
        var observations = saved.SelectMany(r => JsonSerializer.Deserialize<WorkKnowledgeReport>(r.Payload, WorkKnowledgeContract.Json)!.Concepts
            .Where(c => c.Evidence?.Any(e => e.Kind == "TechnologyObserved") == true).Select(c => new { c.ConceptId, r.Id })).ToArray();
        var involved = states.Select(x => x.ConceptId).Concat(observations.Select(x => x.ConceptId)).Distinct().ToArray();
        var concepts = await db.Set<Concept>().AsNoTracking().Where(x => involved.Contains(x.Id)).OrderBy(x => x.Name).ToArrayAsync(ct);
        return concepts.Select(x =>
        {
            var state = states.SingleOrDefault(s => s.ConceptId == x.Id);
            var source = observations.Where(o => o.ConceptId == x.Id).Select(o => o.Id).Distinct().ToArray();
            return new RetainedWorkConcept(x.Id, x.Name, x.Key, state?.Value, state?.Version ?? 0, state?.ReportId, source.Length > 0, source);
        }).ToArray();
    }
    public static RetainedWorkTechnology[] Technologies(IEnumerable<RetainedWorkConcept> concepts) => concepts
        .Select(c => new { concept = c, technology = Technology(c.Key) }).Where(x => x.technology is not null)
        .GroupBy(x => x.technology!).OrderBy(x => x.Key).Select(g => new RetainedWorkTechnology(g.Key,
            g.SelectMany(x => (x.concept.ReportId is { } id ? new[] { id } : []).Concat(x.concept.ObservationReportIds ?? [])).Distinct().ToArray())).ToArray();
    // Public catalog namespaces only. Never infer names from corporate code or model-authored text.
    private static string? Technology(string key)
    {
        var root = key.Split('.', '/', ':', '-')[0].ToLowerInvariant();
        return root switch { "csharp" => "C#", "dotnet" => ".NET", "javascript" => "JavaScript", "typescript" => "TypeScript", "python" => "Python", "postgresql" => "PostgreSQL", "sql" => "SQL", "react" => "React", "go" => "Go", "git" => "Git", "docker" => "Docker", _ => null };
    }
}
