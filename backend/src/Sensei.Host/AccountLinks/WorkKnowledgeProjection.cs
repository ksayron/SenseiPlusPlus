using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.AccountLinks;

public sealed record RetainedWorkConcept(Guid ConceptId, string Name, string Key, double? Value, long Version, Guid? ReportId);
public sealed record RetainedWorkTechnology(string Name, Guid[] ReportIds);
public static class WorkKnowledgeProjection
{
    public static async Task<RetainedWorkConcept[]> Concepts(SenseiDbContext db, Guid owner, CancellationToken ct)
    {
        var reports = await db.Set<PrivateKnowledgeReport>().AsNoTracking().Where(x => x.PersonalId == owner && x.State == "Applied").Select(x => x.Payload).ToArrayAsync(ct);
        var involved = reports.SelectMany(x => JsonSerializer.Deserialize<WorkKnowledgeReport>(x, WorkKnowledgeContract.Json)!.Concepts.Select(c => c.ConceptId)).Distinct().ToArray();
        var states = await db.Set<RetainedWorkKnowledge>().AsNoTracking().Where(x => x.PersonalId == owner && involved.Contains(x.ConceptId)).ToArrayAsync(ct);
        var concepts = await db.Set<Concept>().AsNoTracking().Where(x => involved.Contains(x.Id)).OrderBy(x => x.Name).ToArrayAsync(ct);
        return concepts.Select(x =>
        { var state = states.SingleOrDefault(s => s.ConceptId == x.Id); return new RetainedWorkConcept(x.Id, x.Name, x.Key, state?.Value, state?.Version ?? 0, state?.ReportId); }).ToArray();
    }
    public static RetainedWorkTechnology[] Technologies(IEnumerable<RetainedWorkConcept> concepts) => concepts
        .Select(c => new { concept = c, technology = Technology(c.Key) }).Where(x => x.technology is not null)
        .GroupBy(x => x.technology!).OrderBy(x => x.Key).Select(g => new RetainedWorkTechnology(g.Key,
            g.Where(x => x.concept.ReportId is not null).Select(x => x.concept.ReportId!.Value).Distinct().ToArray())).ToArray();
    // Public catalog namespaces only. Never infer names from corporate code or model-authored text.
    private static string? Technology(string key)
    {
        var root = key.Split('.', '/', ':', '-')[0].ToLowerInvariant();
        return root switch { "csharp" => "C#", "dotnet" => ".NET", "javascript" => "JavaScript", "typescript" => "TypeScript", "python" => "Python", "postgresql" => "PostgreSQL", "sql" => "SQL", "react" => "React", "go" => "Go", "git" => "Git", "docker" => "Docker", _ => null };
    }
}
