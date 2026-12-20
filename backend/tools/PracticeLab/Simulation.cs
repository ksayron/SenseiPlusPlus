namespace Sensei.PracticeLab;

static class Simulation
{
    public static bool IsValid(Solution? plan, Mission? mission = null) => plan?.Edges is { } edges && edges.Length <= (mission ?? Catalogue.Default).Ports.Length && plan.Rules is { Length: <= 12 } rules
        && edges.All(e => e is not null && (mission ?? Catalogue.Default).Ports.Any(p => p.From == e.From && p.PortId == e.Port) && (mission ?? Catalogue.Default).Nodes.Any(n => n.Id == e.To && n.Input))
        && edges.Select(e => (e.From, e.Port)).Distinct().Count() == edges.Length
        && rules.All(r => r is not null && (mission ?? Catalogue.Default).Conditions.Any(c => c.Id == r.Condition) && (mission ?? Catalogue.Default).Actions.Any(a => a.Id == r.Action));

    public static Output Run(Solution solution, int seed, bool grade, Mission? mission = null)
    {
        mission ??= Catalogue.Default;
        var primary = Messaging.Run(solution, mission, seed);
        if (!grade) return primary;
        int[] seeds = [seed, ..mission.GradeSeedOffsets.Select(offset => unchecked(seed + offset))];
        Output[] outcomes = [primary, ..seeds.Skip(1).Select(s => Messaging.Run(solution, mission, s))];
        var first = outcomes.FirstOrDefault(o => !o.Passed) ?? primary;
        return first with { Passed = outcomes.All(o => o.Passed), Cases = outcomes.Select(o => new Trial(o.Seed, o.Passed, o.Correct)).ToArray() };
    }

}
