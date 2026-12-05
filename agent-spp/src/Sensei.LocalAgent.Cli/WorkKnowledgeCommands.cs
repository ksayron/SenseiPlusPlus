using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

public static class WorkKnowledgeCommands
{
    public static async Task Run(string[] args, FileAgentStore store, SubmissionService submissions, TextWriter output, CancellationToken ct)
    {
        string Required(string key)
        { var i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : throw new AgentException("missing_" + key.TrimStart('-')); }
        var service = new WorkKnowledgeConnectionService(store);
        var command = args.ElementAtOrDefault(1);
        if (command == "connect")
        {
            var input = JsonSerializer.Deserialize<WorkKnowledgeRequest>(await File.ReadAllTextAsync(Required("--request"), ct), WorkKnowledgeContract.Json)
                ?? throw new AgentException("invalid_knowledge_request");
            var connection = await service.Begin(Required("--server"), args.Contains("--allow-insecure-loopback"), input, ct);
            await output.WriteLineAsync(new Uri(new Uri(connection.Server), connection.Request.AuthorizationPath).AbsoluteUri);
            await output.WriteLineAsync("Open this URL with the linked Personal account, review the concepts and model recipient, then authorize. Run work-knowledge poll --review ID afterwards.");
            return;
        }
        var review = Guid.Parse(Required("--review"));
        if (command == "poll")
        {
            var connection = await service.Poll(review, ct);
            await output.WriteLineAsync(connection.Snapshot is null ? "Authorization pending." : "Authorized concept snapshot saved on this device.");
        }
        else if (command == "refresh")
        {
            await service.Snapshot(review, true, ct);
            await output.WriteLineAsync("Current concept values refreshed. Generate and preview a new private report before submitting.");
        }
        else if (command == "assess")
        {
            var connection = await service.Snapshot(review, false, ct);
            var snapshot = connection.Snapshot!;
            var provider = new CodeQuizService(store, submissions);
            if (snapshot.ModelRecipient != provider.PrivateKnowledgeModelRecipient()) throw new AgentException("authorized_model_recipient_changed");
            var evidencePath = Required("--evidence"); var leadPath = Required("--lead-report");
            if (new FileInfo(evidencePath).Length > 256 * 1024 || new FileInfo(leadPath).Length > 256 * 1024) throw new AgentException("assessment_input_too_large");
            var evidence = JsonSerializer.Deserialize<WorkConceptEvidence[]>(await File.ReadAllTextAsync(evidencePath, ct), WorkKnowledgeContract.Json)
                ?? throw new AgentException("invalid_work_assessment_evidence");
            using var lead = JsonDocument.Parse(await File.ReadAllTextAsync(leadPath, ct));
            var revision = args.Contains("--revision")
                ? int.TryParse(Required("--revision"), out var suppliedRevision) && suppliedRevision > 0
                    ? suppliedRevision : throw new AgentException("invalid_revision")
                : 1;
            var outputs = await WorkKnowledgeAssessment.Finish(lead.RootElement, snapshot, evidence, Guid.Parse(Required("--family")),
                revision,
                args.Contains("--replaces") ? Guid.Parse(Required("--replaces")) : null, provider.CompletePrivateKnowledge, ct);
            service.SaveOutputs(review, outputs);
            // These are the permitted private fields, not the source answers or the lead report.
            await output.WriteLineAsync(JsonSerializer.Serialize(outputs.PrivateReport, WorkKnowledgeContract.Json));
            await output.WriteLineAsync("Private report saved on this device. Nothing was sent to Sensei. Review it, then use work-knowledge submit to request the Personal confirmation preview.");
        }
        else if (command == "submit")
        {
            var receipt = await service.Submit(review, ct);
            await output.WriteLineAsync(new Uri(new Uri(service.Get(review).Server), "/profile?knowledgeReport=" + receipt.Id).AbsoluteUri);
            await output.WriteLineAsync("Private report received for preview. Knowledge values are unchanged until confirmation in Personal. The lead report was not sent by this command.");
        }
        else throw new AgentException("unknown_work_knowledge_command");
    }
}
