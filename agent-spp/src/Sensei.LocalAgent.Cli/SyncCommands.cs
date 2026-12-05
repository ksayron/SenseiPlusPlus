using System.Text.Json;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

public sealed class SyncCommands(SubmissionService service, TextWriter output)
{
    private void Json<T>(T value) => output.WriteLine(JsonSerializer.Serialize(value, AgentJson.Options));
    public async Task Run(string[] args, CancellationToken ct)
    {
        switch (args[0])
        {
            case "auth":
                if (args.Length == 2 && args[1] == "status") { var p = service.Profile(); Json(new { SignedIn = p is not null, p?.Issuer, p?.OwnerId, p?.DisplayName, p?.OrganizationId }); }
                else if (args.Length == 2 && args[1] == "logout") output.WriteLine(await service.Logout(ct) ? "signed_out" : "signed_out_local; remote_revocation_failed; revoke_in_web_connections");
                else if (args.Length is 4 or 5 && args[1] == "login" && args[2] == "--server" && (args.Length == 4 || args[4] == "--allow-insecure-loopback"))
                { await service.Login(args[3], args.Length == 5, ct); output.WriteLine("signed_in"); }
                else throw new AgentException("invalid_auth_arguments");
                break;
            case "concepts":
                if (args.Length != 1) throw new AgentException("invalid_concept_arguments");
                Json(await service.Concepts(ct)); break;
            default: throw new AgentException("unknown_command");
        }
    }
}
