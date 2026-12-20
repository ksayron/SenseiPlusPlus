namespace Sensei.PracticeLab;

sealed class Scheduler
{
    public List<Trace> Events { get; } = [];
    private int tick;
    public Queue<(Operation Op, int Attempt)> Deliveries { get; } = new();
    public void Record(string id, int attempt, string from, string to, string kind, string detail, int rule, string port, string type) =>
        Events.Add(new(++tick, id, type, attempt == 0 ? "" : $"{id}/{attempt}", from, to, kind, rule, detail, port));
}
