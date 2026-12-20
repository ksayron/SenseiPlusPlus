namespace Sensei.PracticeLab;

using System.Text.Json;

static class DemoTests
{
    public static void Run()
    {
        Edge[] edges = [new("source","out","broker"), new("broker","out","handler"),
            new("handler","refund","ledger"), new("handler","notice","mail"), new("handler","ack","broker")];
        Solution Make(string action, bool late = true)
        {
            Rule[] processing = [new("refund", action), new("notice", "send")];
            Rule ack = new("always","ack");
            return new(edges, late ? [..processing, ack] : [ack, ..processing]);
        }
        void Require(bool check, string label) {
            if (!check) throw new InvalidOperationException(label);
            Console.WriteLine("PASS: " + label);
        }
        var initial = Simulation.Run(Make("write"), 92, false);
        Require(!initial.Passed && initial.Correct == 19 && initial.Duplicates.Length == 1 && initial.Lost.Length == 0, "initial deterministic failure");
        var id = initial.Duplicates[0];
        var keyTimeline = initial.Events.Where(e=>e.Id==id && e.Kind!="rule").Select(e=>e.Kind);
        Require(keyTimeline.SequenceEqual(new[] {"publish","delivery","effect","crash","retry","delivery","duplicate","ack"}), "golden incident trace");
        Require(initial.Events.Select(e=>e.OperationType).Distinct().Order().SequenceEqual(new[] {"notice","refund"}) &&
            initial.Events.GroupBy(e=>e.Id).All(g=>g.Select(e=>e.OperationType).Distinct().Count()==1), "stable operation type across retries");
        var first = JsonSerializer.Serialize(initial);
        Require(first == JsonSerializer.Serialize(Simulation.Run(Make("write"), 92, false)), "same seed exact replay");
        foreach(var action in new[]{"atomic","upsert"}) {
            var valid = Simulation.Run(Make(action),92,true);
            Require(valid.Passed && valid.Cases.Length==3 && valid.Cases.All(x=>x.Passed && x.Correct==20),"valid solution "+action);
        }
        var tooSoon = Simulation.Run(Make("atomic",late:false), 92, true);
        Require(!tooSoon.Passed && tooSoon.Seed==195 && tooSoon.Correct==19 && tooSoon.Lost.Length==1, "hidden before-write case defeats early ACK");
        Require(tooSoon.Events.SequenceEqual(Simulation.Run(Make("atomic",late:false),tooSoon.Seed,false).Events), "counterexample reproduces by returned seed");
        var miswired = Simulation.Run(Make("write") with {Edges=[..edges.SkipLast(2),new("handler","notice","ledger"),edges[^1]]},92,false);
        Require(!miswired.Passed && miswired.Wrong.Length==6,"wrong destination detected by operation ID");
        var catalogue = new Catalogue(AppContext.BaseDirectory);
        Require(catalogue.TryGet("ticket", out var ticket) && !catalogue.TryGet("../refund", out _), "allowlisted mission ids");
        var repair = ticket.Starter() with { Rules = [new("ticket", "atomic"), new("notice", "send"), new("always", "ack")] };
        Require(Simulation.Run(ticket.Starter(), 92, false, ticket).Correct == 11 && Simulation.Run(repair, 92, true, ticket).Correct == 12, "independent ticket fixture");
        var unplugged = Simulation.Run(Make("atomic") with {Edges=[..edges.SkipLast(1)]},92,false);
        Require(!unplugged.Passed && unplugged.Events.Count(e=>e.Kind=="retry")==20,"unacknowledged queue does not win with correct effects");
        Require(!Simulation.IsValid(new([edges[0],edges[0]],[]))&&!Simulation.IsValid(new(edges,[new("always","arbitrary")])),"scope: disallow duplicate source-port and freeform actions");
    }
}
