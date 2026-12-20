namespace Sensei.PracticeLab;

static class Assessment
{
    public static Output Evaluate(Operation[] workload, Dictionary<string,List<(string Node, string Kind)>> effects, List<Trace> events, Assertions assertions, int seed)
    {
        var duplicates = new List<string>(); var lost = new List<string>(); var wrong = new List<string>();
        var correct = 0;
        foreach (var op in workload) {
            if (!effects.TryGetValue(op.Id, out var rows)) { lost.Add(op.Id); continue; }
            var allRight = rows.All(row => row.Node == op.Destination && row.Kind == op.Type);
            if (rows.Count > 1) duplicates.Add(op.Id);
            if (!allRight) wrong.Add(op.Id);
            if (rows.Count == 1 && allRight) correct++;
        }
        // Missing ACK can appear to work if an idempotent receiver suppressed all replay effects.
        // The broker must also be empty at the end of the bounded run.
        var acknowledged = events.Where(e => e.Kind == "ack").Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        return new(correct == workload.Length && (!assertions.RequireAck || acknowledged.Count == workload.Length), seed, correct,
            duplicates.ToArray(), lost.ToArray(), wrong.ToArray(), events, []);
    }
}

