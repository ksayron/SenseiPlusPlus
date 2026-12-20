using System.Diagnostics;
using System.Text.Json;
using System.Text;
using System.Text.Encodings.Web;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed class BridgeTests
{
    private sealed class BridgeProcess : IAsyncDisposable
    {
        private readonly Process process;
        private int next;
        private readonly Dictionary<string, JsonElement> buffered = [];
        public BridgeProcess(AgentFixture f)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AgentSpp.sln"))) directory = directory.Parent;
            var dll = Path.Combine(directory!.FullName, "src", "Sensei.LocalAgent.Cli", "bin", "Release", "net10.0", "sensei-agent.dll");
            process = new() { StartInfo = new("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false), UseShellExecute = false, CreateNoWindow = true } };
            foreach (var arg in new[] { dll, "--state-dir", f.StateRoot, "bridge" }) process.StartInfo.ArgumentList.Add(arg);
            process.Start();
        }
        public async Task Write(string text) { await process.StandardInput.WriteLineAsync(text); await process.StandardInput.FlushAsync(); }
        public async Task<JsonElement> Read(string? id)
        {
            if (id is not null && buffered.Remove(id, out var saved)) return saved;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            while (true)
            {
                var line = await process.StandardOutput.ReadLineAsync(timeout.Token);
                Assert.NotNull(line);
                var value = JsonSerializer.Deserialize<JsonElement>(line);
                if (value.TryGetProperty("id", out var actual))
                {
                    if (id is null ? actual.ValueKind == JsonValueKind.Null : actual.GetString() == id) return value;
                    if (actual.ValueKind == JsonValueKind.String) buffered[actual.GetString()!] = value;
                }
            }
        }
        public async Task<JsonElement> Call(string method, object? parameters = null)
        {
            var id = (++next).ToString();
            await Write(JsonSerializer.Serialize(new { version = 1, id, method, @params = parameters ?? new { } }, new JsonSerializerOptions(AgentJson.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).ReplaceLineEndings(""));
            return await Read(id);
        }
        public async ValueTask DisposeAsync()
        {
            process.StandardInput.Close();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(true); await process.WaitForExitAsync(); }
            process.Dispose();
        }
    }

    [Fact]
    public async Task Active_account_preserves_legacy_profiles_without_silent_fallback_after_logout()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var f = new AgentFixture();
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var issuer = $"http://127.0.0.1:{port}/";
        var personal = new SyncStore(f.Store, f.StateRoot);
        var work = new SyncStore(f.Store, f.StateRoot, work: true);
        var personalId = Guid.NewGuid();
        personal.Connection(new(issuer, personalId, "Personal fixture", "personal-access", "personal-refresh", DateTimeOffset.UtcNow.AddMinutes(5), true));
        work.Connection(new(issuer, Guid.NewGuid(), "Work fixture", "work-access", "work-refresh", DateTimeOffset.UtcNow.AddMinutes(5), true, true, Guid.NewGuid()));
        await using (var bridge = new BridgeProcess(f))
        {
            var hello = (await bridge.Call("hello", new { protocolVersion = 1, workspaceRoots = new[] { f.RepositoryRoot } })).GetProperty("result");
            Assert.Equal("Work", hello.GetProperty("state").GetProperty("activeAccount").GetString());
            Assert.DoesNotContain("work-refresh", hello.GetRawText());
            Assert.DoesNotContain("personal-refresh", hello.GetRawText());
            Assert.True((await bridge.Call("auth.logout.active")).TryGetProperty("result", out _));
            var state = (await bridge.Call("state")).GetProperty("result");
            Assert.Equal(JsonValueKind.Null, state.GetProperty("activeAccount").ValueKind);
            Assert.False(state.GetProperty("workProfile").GetProperty("signedIn").GetBoolean());
        }
        Assert.Equal(personalId, personal.ReadConnection()!.OwnerId);
        Assert.Null(work.ReadConnection());
        await using var restarted = new BridgeProcess(f);
        var result = (await restarted.Call("hello", new { protocolVersion = 1, workspaceRoots = new[] { f.RepositoryRoot } })).GetProperty("result");
        Assert.Equal(JsonValueKind.Null, result.GetProperty("state").GetProperty("activeAccount").ValueKind);
    }

    [Theory]
    [InlineData(60, "service_connection_failed")]
    [InlineData(-1, "sensei_connection_failed")]
    public async Task Unavailable_server_has_an_actionable_error_and_keeps_saved_answers_and_bridge_alive(int expiryMinutes, string expectedCode)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var f = new AgentFixture();
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var sync = new SyncStore(f.Store, f.StateRoot);
        sync.Connection(new($"http://127.0.0.1:{port}/", Guid.NewGuid(), "Fixture", "access", "refresh", DateTimeOffset.UtcNow.AddMinutes(expiryMinutes), true));
        var session = new CodeQuizSession(Guid.NewGuid(), f.RepositoryRoot, new string('a', 64), $"http://127.0.0.1:{port}/", Guid.NewGuid(),
            "Saved check", "fixture", [new("1", Guid.NewGuid(), "Why?", "+code", "Invariant", "Saved answer", null, "")], false, DateTimeOffset.UtcNow);
        f.Store.WithLock(() => { f.Store.WriteDocument("code-quiz-sessions.protected", new[] { session }); return 0; });
        await using var bridge = new BridgeProcess(f);
        await bridge.Call("hello", new { protocolVersion = 1, workspaceRoots = new[] { f.RepositoryRoot } });
        var error = await bridge.Call("concepts");
        Assert.Equal(expectedCode, error.GetProperty("error").GetProperty("code").GetString());
        Assert.DoesNotContain("access", error.GetRawText());
        var saved = (await bridge.Call("quiz.get", new { id = session.Id })).GetProperty("result");
        Assert.Equal("Saved answer", saved.GetProperty("questions")[0].GetProperty("answer").GetString());
        Assert.True((await bridge.Call("state")).TryGetProperty("result", out _));
    }

    [Fact]
    public async Task Long_utf8_quiz_answers_are_acknowledged_without_closing_stdin_and_survive_restart()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var f = new AgentFixture();
        var session = new CodeQuizSession(Guid.NewGuid(), f.RepositoryRoot, new string('a', 64), "https://localhost/", Guid.NewGuid(),
            "Проверка кириллицы", "fixture/model:free", Enumerable.Range(1, 4).Select(i => new CodeQuizQuestion(i.ToString(), Guid.NewGuid(), "Почему?", "+code", "Объяснение", "", null, "")).ToArray(), false, DateTimeOffset.UtcNow);
        f.Store.WithLock(() => { f.Store.WriteDocument("code-quiz-sessions.protected", new[] { session }); return 0; });
        var answer = string.Concat(Enumerable.Repeat("Проверяем длинный ответ: значение копируется, ссылка сохраняется. ", 20));
        await using (var bridge = new BridgeProcess(f))
        {
            await bridge.Call("hello", new { protocolVersion = 1, workspaceRoots = new[] { f.RepositoryRoot } });
            var saved = (await bridge.Call("quiz.answers", new { id = session.Id, revision = 1, answers = session.Questions.ToDictionary(q => q.Id, _ => answer), assisted = false })).GetProperty("result");
            Assert.Equal(2, saved.GetProperty("revision").GetInt32());
            Assert.All(saved.GetProperty("questions").EnumerateArray(), q => Assert.Equal(answer, q.GetProperty("answer").GetString()));
        }
        await using var restarted = new BridgeProcess(f);
        await restarted.Call("hello", new { protocolVersion = 1, workspaceRoots = new[] { f.RepositoryRoot } });
        var recovered = (await restarted.Call("quiz.get", new { id = session.Id })).GetProperty("result");
        Assert.Equal(answer, recovered.GetProperty("questions")[0].GetProperty("answer").GetString());
    }

    [Fact]
    public async Task Protocol_rejects_malformed_oversized_unknown_duplicate_and_missing_fields_and_stays_alive()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var f = new AgentFixture(); await using var bridge = new BridgeProcess(f);
        await bridge.Write("not json"); Assert.Equal("invalid_request", (await bridge.Read(null)).GetProperty("error").GetProperty("code").GetString());
        await bridge.Write(new string('x', 65537)); Assert.Equal("request_too_large", (await bridge.Read(null)).GetProperty("error").GetProperty("code").GetString());
        await bridge.Write("{\"version\":1,\"id\":\"duplicate\",\"id\":\"again\",\"method\":\"state\",\"params\":{}}");
        Assert.Equal("duplicate_property", (await bridge.Read(null)).GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("hello_required", (await bridge.Call("state")).GetProperty("error").GetProperty("code").GetString());
        var hello = await bridge.Call("hello", new { protocolVersion = 1, workspaceRoots = new[] { f.RepositoryRoot } }); Assert.True(hello.TryGetProperty("result", out _));
        Assert.Equal("unknown_method", (await bridge.Call("monitor.set", new { repositoryId = Guid.NewGuid() })).GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("unknown_method", (await bridge.Call("invented")).GetProperty("error").GetProperty("code").GetString());
        Assert.True((await bridge.Call("state")).TryGetProperty("result", out _));
    }


}
