using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Sensei.ForegroundSpike;

// Native messaging is registered only for this opt-in extension. The pipe is local,
// same-user only. This is not protection from a malicious process running as that user.
public sealed class PipeHub(Catalog catalog, Action<Action> dispatch, Func<Observation> engine,
    Func<string, object> control, bool allowControl) : IDisposable
{
    public static string PipeName => "sensei-foreground-spike-v1-" + System.Diagnostics.Process.GetCurrentProcess().SessionId;
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentDictionary<string, Peer> peers = new();
    public int Connections => peers.Count;
    public string? LastRejection { get; private set; }
    public async Task Listen()
    {
        while (!stop.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 8, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try { await pipe.WaitForConnectionAsync(stop.Token); _ = Serve(pipe); }
            catch (OperationCanceledException) { pipe.Dispose(); break; }
        }
    }
    private async Task Serve(NamedPipeServerStream pipe)
    {
        var id = Guid.NewGuid().ToString("N");
        using (pipe)
        using (var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true))
        using (var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true })
        {
            try
            {
                var first = await ReadLine(reader, stop.Token);
                using var hello = JsonDocument.Parse(first);
                var root = hello.RootElement;
                if (allowControl && root.GetProperty("type").GetString() == "control")
                {
                    while (true)
                    {
                        var line = await ReadLine(reader, stop.Token);
                        using var input = JsonDocument.Parse(line);
                        var command = input.RootElement.GetProperty("command").GetString()!;
                        var done = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
                        dispatch(() => { try { done.SetResult(control(command)); } catch { done.SetResult(new { error = "control_failed" }); } });
                        await writer.WriteLineAsync(Json.Write(await done.Task));
                    }
                }
                if (root.GetProperty("type").GetString() != "bridge") return;
                var pid = root.GetProperty("browserPid").GetUInt32();
                using (var process = System.Diagnostics.Process.GetProcessById((int)pid))
                {
                    if (process.SessionId != System.Diagnostics.Process.GetCurrentProcess().SessionId ||
                        !catalog.Browsers.Contains(Path.GetFileName(process.MainModule!.FileName), StringComparer.OrdinalIgnoreCase))
                    { LastRejection = "bridge-parent-not-browser"; return; }
                }
                var peer = new Peer(id, pid, writer);
                peers[id] = peer;
                dispatch(() => Poll());
                while (!stop.IsCancellationRequested)
                {
                    var line = await ReadLine(reader, stop.Token);
                    using var input = JsonDocument.Parse(line);
                    if (input.RootElement.GetProperty("type").GetString() == "dirty")
                    { dispatch(() => { peer.Pending = false; Poll(); }); continue; }
                    var reply = JsonSerializer.Deserialize<BrowserReply>(line, Json.Options)!;
                    dispatch(() =>
                    {
                        if (reply.Nonce == peer.Nonce) peer.Pending = false;
                        engine().Reply(id, pid, reply, engine().State.Active ? catalog.ReadForeground() : new(0, 0, "ordinary", null));
                    });
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or JsonException or
                InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException or KeyNotFoundException or ObjectDisposedException)
            { LastRejection = "bridge-closed-or-invalid"; }
            finally { if (peers.TryRemove(id, out _)) dispatch(() => engine().Disconnected()); }
        }
    }
    public void Poll(bool force = false)
    {
        var current = engine().State.Active ? catalog.ReadForeground() : new Foreground(0, 0, "ordinary", null);
        foreach (var peer in peers.Values)
        {
            if (force) peer.Pending = false;
            if (peer.Pending && Environment.TickCount64 - peer.Sent < 750) continue;
            if (peer.Pending) engine().Gap("browser-sample-timeout");
            var request = engine().Request(peer.Id, current);
            peer.Pending = true; peer.Nonce = request.Nonce; peer.Sent = Environment.TickCount64;
            _ = Send(peer, request);
        }
    }
    private async Task Send(Peer peer, SampleRequest request)
    {
        await peer.WriteLock.WaitAsync();
        try { await peer.Writer.WriteLineAsync(Json.Write(request)); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        finally { peer.WriteLock.Release(); }
    }
    private static async Task<string> ReadLine(StreamReader reader, CancellationToken ct)
    {
        // A bounded read also limits a broken or same-user forged bridge's allocation.
        var data = new StringBuilder();
        var c = new char[1];
        while (data.Length < 4096)
        {
            if (await reader.ReadAsync(c.AsMemory(), ct) == 0) throw new IOException("pipe_closed");
            if (c[0] == '\n') return data.ToString();
            data.Append(c[0]);
        }
        throw new IOException("message_too_large");
    }
    public void Dispose() { stop.Cancel(); foreach (var p in peers.Values) p.Writer.Dispose(); }
    private sealed class Peer(string id, uint pid, StreamWriter writer)
    {
        public string Id => id;
        public uint Pid => pid;
        public StreamWriter Writer => writer;
        public volatile bool Pending;
        public string? Nonce;
        public long Sent;
        public SemaphoreSlim WriteLock { get; } = new(1);
    }
}

public static class NativeBridge
{
    public static async Task Run()
    {
        using var pipe = new NamedPipeClientStream(".", PipeHub.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await pipe.ConnectAsync(timeout.Token);
        using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true };
        await writer.WriteLineAsync(Json.Write(new { type = "bridge", browserPid = Native.BrowserAncestor(Catalog.Load()) }));
        var input = Console.OpenStandardInput(); var output = Console.OpenStandardOutput();
        var inbound = Task.Run(async () =>
        {
            var header = new byte[4];
            while (true)
            {
                await input.ReadExactlyAsync(header);
                var length = BinaryPrimitives.ReadInt32LittleEndian(header);
                if (length is < 2 or > 4096) throw new IOException("message_too_large");
                var body = new byte[length]; await input.ReadExactlyAsync(body);
                // Re-serialize to prevent line framing injection. Never log browser payloads.
                using var message = JsonDocument.Parse(body);
                await writer.WriteLineAsync(Json.Write(message.RootElement));
            }
        });
        var outbound = Task.Run(async () =>
        {
            while (await reader.ReadLineAsync() is { } line)
            {
                var bytes = Encoding.UTF8.GetBytes(line);
                var header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
                await output.WriteAsync(header); await output.WriteAsync(bytes); await output.FlushAsync();
            }
        });
        await await Task.WhenAny(inbound, outbound);
    }
}
