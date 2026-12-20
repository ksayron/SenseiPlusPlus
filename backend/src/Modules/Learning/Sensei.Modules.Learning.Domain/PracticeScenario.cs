using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sensei.Modules.Learning.Domain;

// Schema 2 is a stateful scenario, not a new choice type in the schema-1 evaluator.
public sealed class PracticeRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string ScenarioKey { get; set; } = "";
    public string DefinitionHash { get; set; } = "";
    public string DefinitionJson { get; set; } = "{}";
    public string Locale { get; set; } = "en";
    public int Variant { get; set; }
    public int Step { get; set; }
    public int Version { get; set; } = 1;
    public string StateJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
public sealed class PracticeCommandReceipt
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public Guid RunId { get; set; }
    public string Digest { get; set; } = "";
    public string ResponseJson { get; set; } = "{}";
}
public sealed class PracticeCodeJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public Guid RunId { get; set; }
    public int Step { get; set; }
    public string Source { get; set; } = "";
    public string SourceHash { get; set; } = "";
    public string TestVersion { get; set; } = "di-v2";
    public string State { get; set; } = "Queued";
    public bool? Passed { get; set; }
    public string Output { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
}
public sealed record PracticeAnswer(string? Choice = null, string[]? Edges = null, bool AckAfterWrite = false, bool Deduplicate = false, string? Source = null, Guid? JobId = null);
public sealed record PracticeStepState(PracticeAnswer Answer, int Help = 0, bool Submitted = false, bool? Correct = null, string? Feedback = null, string[]? Trace = null, int Experiments = 0, int ExperimentMask = 0);
public static class PracticePolicy
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static double Weight(int help) => help switch { 0 => 1, 1 => .5, 2 => .25, _ => throw new ArgumentOutOfRangeException(nameof(help)) };
    public static PracticeAnswer IncidentStarter(string cause) => new(
        Edges: ["broker:consumer:deliver", "consumer:database:write", "consumer:broker:ack"],
        AckAfterWrite: cause == "duplicate", Deduplicate: cause == "early");

    public static bool IncidentPassed(PracticeAnswer answer, string expected) =>
        answer.Choice == expected && Simulate(answer, "before-write").Safe && Simulate(answer, "after-write").Safe;

    public static (bool Safe, string[] Trace) Simulate(PracticeAnswer answer, string failure)
    {
        var edges = answer.Edges ?? [];
        if (!edges.Order().SequenceEqual(new[] { "broker:consumer:deliver", "consumer:broker:ack", "consumer:database:write" }.Order()))
            return (false, ["invalid_connections"]);
        if (!answer.AckAfterWrite) return failure == "before-write"
            ? (false, ["delivered", "acknowledged", "consumer_stopped", "effect_missing", "no_redelivery"])
            : (true, ["delivered", "acknowledged", "effect_committed", "consumer_stopped", "no_redelivery"]);
        if (failure == "before-write") return (true, ["delivered", "consumer_stopped", "redelivered", "effect_committed", "acknowledged"]);
        return answer.Deduplicate
            ? (true, ["delivered", "effect_committed", "consumer_stopped", "redelivered", "duplicate_ignored", "acknowledged"])
            : (false, ["delivered", "effect_committed", "consumer_stopped", "redelivered", "effect_duplicated"]);
    }
}
