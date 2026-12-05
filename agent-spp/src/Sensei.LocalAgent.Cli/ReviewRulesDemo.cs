using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

// Explicit offline demonstration. Exported JSON is NOT a server access grant and never authorizes inference.
internal static class ReviewRulesDemo
{
    public static async Task Run(string[] args, FileAgentStore store, TextWriter output, CancellationToken ct)
    {
        if (args.Length is not (5 or 7) || args[1] != "--repository" || args[3] != "--rules" || args.Length == 7 && args[5] != "--context")
            throw new AgentException("usage_review_rules_demo_repository_rules_optional_context");
        var input = new FileInfo(args[4]);
        if (!input.Exists || input.Length > 256 * 1024) throw new AgentException("rules_file_missing_or_too_large");
        var rules = JsonSerializer.Deserialize<ProjectReviewRules>(await File.ReadAllTextAsync(input.FullName, ct), AgentJson.Options)
            ?? throw new AgentException("invalid_review_rules");
        var service = new ProjectReviewRulesService(store, demonstration: true);
        Task<ReviewRuntimeAccess> DemoAccess(CancellationToken _) => Task.FromResult(new ReviewRuntimeAccess(rules.OrganizationId, rules.ProjectId,
            true, rules.Settings.AllowRepositoryContext, DateTimeOffset.UtcNow.AddMinutes(5)));
        var pass = await service.Start(args[2], rules, DemoAccess, ct);
        if (args.Length == 7) pass = await service.RequestContext(pass.Id, args[6], "Requested by the developer for the local demonstration.", DemoAccess, ct);
        await output.WriteLineAsync(JsonSerializer.Serialize(new { Mode = "OfflineDemo", Warning = "No server access verified. No model called. No code sent.", Pass = pass }, AgentJson.Options));
    }

    public static async Task Provide(string[] args, FileAgentStore store, TextWriter output, CancellationToken ct)
    {
        if (args.Length != 7 || args[1] != "--pass" || args[3] != "--request" || args[5] != "--file"
            || !Guid.TryParse(args[2], out var passId) || !Guid.TryParse(args[4], out var requestId))
            throw new AgentException("usage_review_rules_demo_provide_pass_request_file");
        var input = new FileInfo(args[6]);
        if (!input.Exists || input.Length > CommittedFileReader.MaximumBytes) throw new AgentException("context_file_missing_or_too_large");
        var service = new ProjectReviewRulesService(store, demonstration: true);
        var rules = service.Get(passId).Rules;
        Task<ReviewRuntimeAccess> DemoAccess(CancellationToken _) => Task.FromResult(new ReviewRuntimeAccess(rules.OrganizationId, rules.ProjectId,
            true, rules.Settings.AllowRepositoryContext, DateTimeOffset.UtcNow.AddMinutes(5)));
        var text = SourcePolicy.StrictUtf8.GetString(await File.ReadAllBytesAsync(input.FullName, ct));
        var pass = await service.ProvideContext(passId, requestId, text, DemoAccess, ct);
        await output.WriteLineAsync(JsonSerializer.Serialize(new { Mode = "OfflineDemo", Warning = "No server access verified. No model called. No code sent.", Pass = pass }, AgentJson.Options));
    }
}
