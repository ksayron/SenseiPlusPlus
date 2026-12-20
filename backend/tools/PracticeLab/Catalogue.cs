namespace Sensei.PracticeLab;

using System.Text.Json;

record Node(string Id, string Title, string Icon, int X, int Y, string Color, bool Input, string Role);
record Port(string From, string PortId, string Title, int Y, string To, string Kind);
record Choice(string Id, string Title, string Kind);
record MessageType(string Id, string Title, string Shape, string Color);
record Operation(string Id, string Type, string Destination);
record Roles(string Source, string Broker, string Handler, string Ledger, string Mail, string WriteType, string NoticeType, string WritePort, string NoticePort);
record Failure(string Type, int BeforeParity, int DeliveryLimit);
record Assertions(bool RequireAck);
record Mission(string Id, int Revision, string Title, string Brief, string Category, Node[] Nodes, Port[] Ports,
    Choice[] Conditions, Choice[] Actions, MessageType[] Types, Rule[] Rules, int Seed,
    Operation[] Operations, Roles Roles, Failure Failure, Assertions Assertions, int[] GradeSeedOffsets)
{
    public object Public() => new { Id, Revision, Title, Brief, Category, Nodes,
        Ports = Ports.Select(p => new { p.From, Port = p.PortId, p.Title, p.Y, p.To, p.Kind }),
        Conditions, Actions, Types, Rules, Seed, CaseCount = GradeSeedOffsets.Length + 1, Total = Operations.Length };
    public Solution Starter() => new(Ports.Select(p => new Edge(p.From, p.PortId, p.To)).ToArray(), Rules);
}
sealed class Catalogue
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string,Mission> entries;
    public static Mission Default { get; } = Read(AppContext.BaseDirectory, "refund");
    public Catalogue(string root)
    {
        var allowed = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(root,"missions","index.json")), Json);
        if (allowed is not { Length: > 0 and <= 16 } || !allowed.All(Safe) || !allowed.Contains("refund"))
            throw new InvalidDataException("Invalid mission index.");
        entries = allowed.ToDictionary(id => id, id => Read(root,id), StringComparer.Ordinal);
    }
    public bool TryGet(string? id, out Mission mission) => entries.TryGetValue(id ?? "refund", out mission!);
    private static bool Safe(string? id) => id is { Length: > 0 and <= 40 } &&
        id.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-');
    private static bool Hex(string? color) => color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);
    private static bool Unique<T>(IEnumerable<T> values) => values.Distinct().Count() == values.Count();
    private static Mission Read(string root,string id)
    {
        var m = JsonSerializer.Deserialize<Mission>(File.ReadAllText(Path.Combine(root,"missions",id+".json")), Json)
            ?? throw new InvalidDataException("Invalid mission manifest.");
        var roles = m.Roles;
        var nodes = m.Nodes;
        bool NodeExists(string key, string kind) => nodes.Any(n => n.Id == key && n.Role == kind);
        bool PortExists(string from, string port, string to, string kind) =>
            m.Ports.Any(p => p.From == from && p.PortId == port && p.To == to && p.Kind == kind);
        if (m.Id != id || !Safe(m.Id) || m.Revision < 1 || nodes is not { Length: >= 5 and <= 12 } ||
            !Unique(nodes.Select(n => n.Id)) || !nodes.All(n => Safe(n.Id) && Hex(n.Color) &&
                n.Role is "producer" or "broker" or "handler" or "receiver" && n.X is >= 0 and <= 4096 && n.Y is >= 0 and <= 4096) ||
            !NodeExists(roles.Source,"producer") || !NodeExists(roles.Broker,"broker") || !NodeExists(roles.Handler,"handler") ||
            !NodeExists(roles.Ledger,"receiver") || !NodeExists(roles.Mail,"receiver") || roles.Ledger == roles.Mail)
            throw new InvalidDataException($"Invalid mission nodes: {id}");
        if (m.Ports is not { Length: >= 5 and <= 32 } || !Unique(m.Ports.Select(p => (p.From,p.PortId))) ||
            !m.Ports.All(p => Safe(p.PortId) && nodes.Any(n => n.Id==p.From) && nodes.Any(n => n.Id==p.To && n.Input) &&
                p.Y is >= 0 and <= 4096 && p.Kind is "ack" or "regular") ||
            !PortExists(roles.Source,"out",roles.Broker,"regular") || !PortExists(roles.Broker,"out",roles.Handler,"regular") ||
            !PortExists(roles.Handler,roles.WritePort,roles.Ledger,"regular") || !PortExists(roles.Handler,roles.NoticePort,roles.Mail,"regular") ||
            !PortExists(roles.Handler,"ack",roles.Broker,"ack"))
            throw new InvalidDataException($"Invalid mission ports: {id}");
        string[] knownConditions = ["always",roles.WriteType,roles.NoticeType];
        string[] knownActions = ["write","atomic","upsert","send","ack"];
        if (!Safe(roles.WriteType) || !Safe(roles.NoticeType) || !Unique(knownConditions) ||
            m.Types.Length != 2 || !Unique(m.Types.Select(t => t.Id)) ||
            !m.Types.All(t => t.Id != "always" && knownConditions.Contains(t.Id) && Hex(t.Color) && t.Shape is "circle" or "diamond") ||
            !Unique(m.Conditions.Select(c => c.Id)) || !m.Conditions.All(c => knownConditions.Contains(c.Id)) ||
            !Unique(m.Actions.Select(a => a.Id)) || !m.Actions.All(a => knownActions.Contains(a.Id) && a.Kind == (a.Id == "ack" ? "ack" : "regular")) ||
            !Simulation.IsValid(m.Starter(),m))
            throw new InvalidDataException($"Invalid mission palette: {id}");
        if (m.Operations is not { Length: > 0 and <= 64 } || !Unique(m.Operations.Select(o => o.Id)) ||
            !m.Operations.All(o => Safe(o.Id) && (o.Type == roles.WriteType && o.Destination == roles.Ledger ||
                o.Type == roles.NoticeType && o.Destination == roles.Mail)) ||
            m.Failure.BeforeParity is < 0 or > 1 || m.Failure.DeliveryLimit is < 1 or > 4 ||
            !m.Operations.Any(o => o.Type == m.Failure.Type) || m.GradeSeedOffsets is not { Length: > 0 and <= 8 } ||
            !Unique(m.GradeSeedOffsets) || m.GradeSeedOffsets.Contains(0))
            throw new InvalidDataException($"Invalid mission workload: {id}");
        return m;
    }
}
