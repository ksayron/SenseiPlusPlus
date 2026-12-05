using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

public sealed class CliApp(SubmissionService synchronization, TextWriter output)
{
    public const string Help = """
        Sensei++ local code-understanding agent
        auth login --server URL [--allow-insecure-loopback]
        auth status | auth logout
        concepts
        review-rules-demo --repository PATH --rules EXPORTED_JSON [--context RELATIVE_PATH]
                                      Offline rule snapshot demo; no model call or code sending
        review-rules-demo-provide --pass ID --request ID --file UTF8_TEXT_FILE
        bridge                        Versioned JSON-lines IDE adapter over stdio
        Global: --state-dir DIR (outside repositories; Windows DPAPI protected)
        Code checks inspect staged changes only after explicit preview and confirmation.
        """;
    public async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (args.FirstOrDefault() is not ("auth" or "concepts")) throw new AgentException("unknown_command");
        await new SyncCommands(synchronization, output).Run(args, ct);
        return 0;
    }
}
