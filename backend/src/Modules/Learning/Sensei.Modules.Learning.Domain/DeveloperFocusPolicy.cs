namespace Sensei.Modules.Learning.Domain;

public static class DeveloperFocusPolicy
{
    public static Guid[] RecommendationScope(IEnumerable<Guid> available, IEnumerable<ConceptRelation> relations)
    {
        var parents = relations.Where(r => r.Kind == RelationKind.PartOf).ToLookup(r => r.SourceId, r => r.TargetId);
        var scope = available.ToHashSet();
        var pending = new Queue<Guid>(scope);
        while (pending.TryDequeue(out var concept))
            foreach (var parent in parents[concept])
                if (scope.Add(parent)) pending.Enqueue(parent);
        return scope.ToArray();
    }

    public static HashSet<Guid> MatchingConcepts(DeveloperFocus? focus, IEnumerable<Concept> concepts, IEnumerable<ConceptRelation> relations, IEnumerable<MaterialLocalization>? materials = null)
    {
        var active = concepts.Where(c => c.IsActive).ToArray();
        var matches = active.Where(c => Matches(focus, c.Key + " " + c.Name + " " + c.Description)).Select(c => c.Id).ToHashSet();
        var activeIds = active.Select(c => c.Id).ToHashSet();
        if (focus is not null && materials is not null)
            foreach (var material in materials.Where(m => activeIds.Contains(m.ConceptId)))
                if (ContentJson.Read<ContentBlock[]>(material.BlocksJson).Any(b => Matches(focus, (b.Language ?? "") + " " + b.Text))) matches.Add(material.ConceptId);
        var containment = relations.Where(r => r.Kind == RelationKind.PartOf && activeIds.Contains(r.SourceId) && activeIds.Contains(r.TargetId)).ToArray();
        bool changed;
        do
        {
            changed = false;
            foreach (var edge in containment)
                if (matches.Contains(edge.TargetId)) changed |= matches.Add(edge.SourceId);
        } while (changed);
        return matches;
    }

    public static bool Matches(DeveloperFocus? focus, string text)
    {
        if (focus is null) return false;
        text = text.Replace("C#", "csharp", StringComparison.OrdinalIgnoreCase).Replace(".NET", "csharp", StringComparison.OrdinalIgnoreCase);
        var tokens = (DeveloperSpecializations.MatchingTerms(focus.Specialization) + "," + focus.Stack).ToLowerInvariant()
            .Split([',', ';', '/', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x is "c#" or ".net" or "dotnet" ? "csharp" : x is "js" ? "javascript" : x is "ts" ? "typescript" : x);
        return tokens.Where(x => x.Length >= 2).Any(x => text.Contains(x, StringComparison.OrdinalIgnoreCase));
    }
}
