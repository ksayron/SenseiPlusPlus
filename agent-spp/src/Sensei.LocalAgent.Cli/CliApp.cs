using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

public sealed class CliApp(SubmissionService synchronization, TextWriter output)
{
    public const string Help = """
        Sensei++ local code-understanding agent
        auth login --server URL [--allow-insecure-loopback]
        auth status | auth logout
        work-auth login --server URL [--allow-insecure-loopback]
        work-auth status | work-auth logout
        work-model preview --project ID --repository ID
        work-model preview --pass ID
        work-model run --pass ID --confirm-recipient REVISION [--retry-unknown]
        work-model status --pass ID
        Work model probe sends fixed synthetic text only; no repository source is read.
        concepts
        work-knowledge connect --server URL --request JSON [--allow-insecure-loopback]
        work-knowledge poll|refresh|submit --review ID
        work-knowledge assess --review ID --family ID --evidence JSON --lead-report JSON
                              [--revision NUMBER --replaces REPORT_ID]
        review-rules-demo --repository PATH --rules EXPORTED_JSON [--context RELATIVE_PATH]
                                      Offline rule snapshot demo; no model call or code sending
        review-rules-demo-provide --pass ID --request ID --file UTF8_TEXT_FILE
        ui [--repository PATH] [--port PORT] [--no-browser]
                                      Open the local React quiz client in a browser
        bridge                        Versioned JSON-lines IDE adapter over stdio
        linux-init                    Initialize private Linux x64 storage once before first use
        Global: --state-dir DIR (outside repositories; Windows DPAPI or Linux AES-GCM)
        Code checks inspect staged changes only after explicit preview and confirmation.
        """;
    public async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (args.FirstOrDefault() is not ("auth" or "concepts")) throw new AgentException("unknown_command");
        await new SyncCommands(synchronization, output).Run(args, ct);
        return 0;
    }
}
