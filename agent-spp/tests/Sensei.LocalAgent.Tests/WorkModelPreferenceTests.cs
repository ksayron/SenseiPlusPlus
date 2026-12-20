using System.Text.Json;
using Sensei.LocalAgent.Cli;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed partial class WorkQuizTests
{
    [Fact]
    public async Task WorkModelPreference_survives_reopen_and_is_scoped_to_issuer_actor_and_company()
    {
        using var h = new Harness();
        async Task<AgentOperations> Open()
        {
            var personal = new SubmissionService(new SyncStore(h.Fixture.Store, h.Fixture.StateRoot), new Auth());
            var operations = new AgentOperations(h.Fixture.Store, personal, workSubmissions: h.Session, workQuizService: h.Service);
            await operations.Dispatch("hello", JsonSerializer.SerializeToElement(new { protocolVersion = 1, workspaceRoots = new[] { h.Fixture.RepositoryRoot } }, AgentJson.Options), default);
            return operations;
        }
        static JsonElement Json<T>(T item) => JsonSerializer.SerializeToElement(item, AgentJson.Options);
        async Task<string?> Preferred(AgentOperations op) =>
            Json(await op.Dispatch("state", Json(new { }), default)).GetProperty("workProfile").GetProperty("preferredWorkModel").GetString();
        var first = await Open();
        Assert.Equal("gateway", await Preferred(first));
        await first.Dispatch("work.model.preference", Json(new { provider = "codex_cli" }), default);
        Assert.Equal("codex_cli", await Preferred(await Open()));
        foreach (var other in new[] { h.Connection with { OwnerId = Guid.NewGuid() }, h.Connection with { OrganizationId = Guid.NewGuid() }, h.Connection with { Issuer = "https://other.sensei.test/" } })
        {
            h.Store.Connection(other);
            Assert.Equal("gateway", await Preferred(await Open()));
        }
        h.Store.Connection(h.Connection);
        Assert.Equal("codex_cli", await Preferred(await Open()));
        Assert.Equal(0, h.Network.Calls);
    }
}
