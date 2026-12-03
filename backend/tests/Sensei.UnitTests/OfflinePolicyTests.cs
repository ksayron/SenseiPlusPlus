using System.Text.Json;
using Sensei.Modules.Learning.Domain;

namespace Sensei.UnitTests;

public sealed class OfflinePolicyTests
{
    [Fact]
    public void Shared_policy_vectors_match_server_schedule()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "shared", "offline-policy-v1.json"))) directory = directory.Parent;
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "shared", "offline-policy-v1.json")));
        var policy = new OfflinePolicy(document.RootElement.GetProperty("intervals").EnumerateArray().Select(x => x.GetInt32()).ToArray());
        foreach (var vector in document.RootElement.GetProperty("schedules").EnumerateArray())
        {
            var observations = vector.GetProperty("observations").EnumerateArray().Select(x => new ReviewObservation(new Guid(x.GetProperty("session").GetInt32(), 0, 0, new byte[8]), x.GetProperty("score").ValueKind == JsonValueKind.Null ? null : x.GetProperty("score").GetInt32(), x.GetProperty("assisted").GetBoolean(), x.GetProperty("answerAware").GetBoolean(), x.GetProperty("at").GetDateTimeOffset()));
            var result = policy.Schedule(Guid.NewGuid(), observations);
            if (vector.GetProperty("stage").ValueKind == JsonValueKind.Null) Assert.Null(result);
            else { Assert.Equal(vector.GetProperty("stage").GetInt32(), result!.Stage); Assert.Equal(vector.GetProperty("dueAt").GetDateTimeOffset(), result.DueAt); }
        }
    }
    [Fact]
    public void Invalid_review_configuration_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new OfflinePolicy([]));
        Assert.Throws<ArgumentException>(() => new OfflinePolicy([3, 1]));
        Assert.Throws<ArgumentException>(() => new OfflinePolicy([1, 1]));
        Assert.Throws<ArgumentException>(() => new OfflinePolicy([0]));
    }
}
