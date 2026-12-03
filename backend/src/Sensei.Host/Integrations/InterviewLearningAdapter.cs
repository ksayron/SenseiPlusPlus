using Sensei.Modules.Interviews.Application;
using Sensei.Modules.Learning.Application;

namespace Sensei.Host.Integrations;

// Composition belongs to Host. Interviews never references another module's assemblies or writes learning evidence.
public sealed class InterviewLearningAdapter(LearningRuntime learning) : IInterviewLearningResources
{
    public async Task<IReadOnlyList<InterviewLearningLink>> FindAsync(IReadOnlyList<string> topics, CancellationToken ct)
    {
        var available = await learning.Topics(null, null, ct);
        var result = new List<InterviewLearningLink>();
        foreach (var topic in topics)
        {
            var terms = topic switch
            {
                "async" => new[] { "async", "await", "асинхрон" },
                "collections" => ["collection", "коллекц", "dictionary"],
                "dependency-injection" => ["dependency", "внедрение", "lifetime"],
                "sql" => ["sql", "database", "баз данн", "transaction"],
                "http" => ["http", "api", "idempot"],
                "testing" => ["test", "тест"],
                _ => [topic]
            };
            var matches = available.Where(t => t.MaterialVersions.Length > 0 || t.AvailableFamilies > 0)
                .Where(t => terms.Any(term => (t.Concept.Key + " " + t.Concept.Name).Contains(term, StringComparison.OrdinalIgnoreCase))).Take(2);
            result.AddRange(matches.Select(t => new InterviewLearningLink(topic, t.Concept.Name, $"/learn/topics/{t.Concept.Id}")));
        }
        return result.DistinctBy(x => x.Url).Take(8).ToArray();
    }
}
