using System.Text.Json;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

public static class WorkModelCommands
{
    public static async Task Run(string[] args, FileAgentStore store, SubmissionService work, TextWriter output, CancellationToken ct)
    {
        var service = new WorkModelProbe(store, work, new WorkModelTransport());
        static Guid Id(string value) => Guid.TryParse(value, out var id) && id != Guid.Empty ? id : throw new AgentException("work_model_id_required");
        WorkProbeState state;
        if (args.Length == 6 && args[1] == "preview" && args[2] == "--project" && args[4] == "--repository")
            state = await service.Preview(Id(args[3]), Id(args[5]), null, ct);
        else if (args.Length == 4 && args[1] == "preview" && args[2] == "--pass")
            state = await service.Preview(Guid.Empty, Guid.Empty, Id(args[3]), ct);
        else if (args.Length is 6 or 7 && args[1] == "run" && args[2] == "--pass" && args[4] == "--confirm-recipient" &&
            int.TryParse(args[5], out var revision) && revision > 0 && (args.Length == 6 || args[6] == "--retry-unknown"))
            state = await service.Run(Id(args[3]), revision, args.Length == 7, ct);
        else if (args.Length == 4 && args[1] == "status" && args[2] == "--pass")
            state = await service.Status(Id(args[3]), ct);
        else throw new AgentException("invalid_work_model_arguments");
        output.WriteLine(JsonSerializer.Serialize(state, AgentJson.Options));
    }
}
