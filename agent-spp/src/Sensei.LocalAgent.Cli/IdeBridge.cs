using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

/// <summary>Local, bounded, credential-free transport. Domain decisions stay in Core/Sync.</summary>
public sealed class IdeBridge(FileAgentStore store, SubmissionService submissions,
    TextReader input, TextWriter output, SubmissionService? work = null)
{
    public const int ProtocolVersion = 1;
    public const int MaxRequestChars = 64 * 1024;
    public const int MaxResponseChars = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Wire = new(AgentJson.Options) { WriteIndented = false, RespectRequiredConstructorParameters = true };
    private readonly SemaphoreSlim operations = new(1);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> pending = new();
    private readonly object outputLock = new();
    private readonly AgentOperations dispatcher = new(store, submissions, workSubmissions: work);
    private sealed record Request(int Version, string Id, string Method, JsonElement Params);
    private sealed record Cancel(string RequestId);

    public async Task Run(CancellationToken ct)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var active = new List<Task>();
        var deliveries = ResumeDeliveries(lifetime.Token);
        try
        {
            var buffer = new char[1024]; var line = new StringBuilder(); var oversized = false;
            while (true)
            {
                var read = await input.ReadAsync(buffer.AsMemory(), lifetime.Token);
                if (read == 0) break;
                for (var i = 0; i < read; i++)
                {
                    if (buffer[i] != '\n')
                    {
                        if (!oversized && line.Length < MaxRequestChars) line.Append(buffer[i]);
                        else { oversized = true; line.Clear(); }
                        continue;
                    }
                    active.RemoveAll(t => t.IsCompleted);
                    if (oversized) Error(null, "request_too_large");
                    else
                    {
                        var message = line.ToString().TrimEnd('\r');
                        var busy = false;
                        if (active.Count >= 32)
                        {
                            try
                            {
                                using var document = JsonDocument.Parse(message);
                                if (!document.RootElement.TryGetProperty("method", out var method) || method.GetString() != "cancel")
                                {
                                    var id = document.RootElement.TryGetProperty("id", out var identifier) && identifier.ValueKind == JsonValueKind.String ? identifier.GetString() : null;
                                    Error(id, "bridge_busy"); busy = true;
                                }
                            }
                            catch (Exception ex) when (ex is JsonException or InvalidOperationException) { Error(null, "invalid_request"); busy = true; }
                        }
                        if (!busy) active.Add(Receive(message, lifetime.Token));
                    }
                    line.Clear(); oversized = false;
                }
            }
            if (line.Length != 0 || oversized) Error(null, "truncated_request");
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally
        {
            await lifetime.CancelAsync();
            await Task.WhenAll(active);
            await deliveries;
        }
    }

    private async Task ResumeDeliveries(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            do
            {
                try { await dispatcher.RetryWorkDeliveries(ct); }
                catch (Exception e) when (e is AgentException or TransportException or HttpRequestException or IOException) { }
            } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task Receive(string line, CancellationToken lifetime)
    {
        Request? request = null;
        CancellationTokenSource? cancellation = null;
        var held = false;
        try
        {
            using (var doc = JsonDocument.Parse(line)) RejectDuplicateProperties(doc.RootElement);
            request = JsonSerializer.Deserialize<Request>(line, Wire) ?? throw new AgentException("invalid_request");
            if (request.Version != ProtocolVersion) throw new AgentException("protocol_version_unsupported");
            if (string.IsNullOrWhiteSpace(request.Id) || request.Id.Length > 80 || string.IsNullOrWhiteSpace(request.Method)) throw new AgentException("invalid_request");
            if (request.Method == "cancel")
            {
                var target = (request.Params.Deserialize<Cancel>(Wire) ?? throw new AgentException("invalid_params")).RequestId;
                var found = target is not null && pending.ContainsKey(target);
                if (found && pending.TryGetValue(target!, out var current))
                { try { current.Cancel(); } catch (ObjectDisposedException) { /* Request just completed. */ } }
                Send(new { version = ProtocolVersion, id = request.Id, result = new { cancelled = found } }); return;
            }
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            if (!pending.TryAdd(request.Id, cancellation)) throw new AgentException("duplicate_request_id");
            // Provider and HTTP calls must not block acknowledged answer saves.
            if ((request.Method.StartsWith("work.", StringComparison.Ordinal) ? request.Method[5..] : request.Method) is not ("auth.login" or "auth.logout" or "auth.login.auto" or "auth.logout.active" or "concepts" or "quiz.generate" or "quiz.grade" or "quiz.retake" or "quiz.reassess" or "quiz.sync" or "quiz.test"))
            { await operations.WaitAsync(cancellation.Token); held = true; }
            var result = await dispatcher.Dispatch(request.Method, request.Params, cancellation.Token);
            Send(new { version = ProtocolVersion, id = request.Id, result });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            Error(request?.Id, ex switch
            {
                OperationCanceledException => "cancelled",
                AgentException a => a.Code,
                TransportException t => t.Code,
                WorkModelException w => w.Code,
                HttpRequestException => "service_connection_failed",
                OpenIddict.Abstractions.OpenIddictExceptions.ProtocolException p when p.Error == "invalid_grant" => "sign_in_required",
                OpenIddict.Abstractions.OpenIddictExceptions.ProtocolException => "sensei_connection_failed",
                ArgumentException a when a.Message is "invalid_import_identity" or "invalid_import_contribution" or "import_too_large" or "import_sensitive_content" => a.Message,
                JsonException or ArgumentException or InvalidOperationException => "invalid_request",
                _ => "agent_operation_failed"
            });
        }
        finally
        {
            if (held) operations.Release();
            if (request is not null && cancellation is not null)
                ((ICollection<KeyValuePair<string, CancellationTokenSource>>)pending).Remove(new(request.Id, cancellation));
            cancellation?.Dispose();
        }
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            { if (!names.Add(property.Name)) throw new AgentException("duplicate_property"); RejectDuplicateProperties(property.Value); }
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var item in element.EnumerateArray()) RejectDuplicateProperties(item);
    }
    private void Error(string? id, string code) => Send(new { version = ProtocolVersion, id, error = new { code } });
    private void Send(object message)
    {
        var text = JsonSerializer.Serialize(message, Wire);
        if (text.Length > MaxResponseChars) text = JsonSerializer.Serialize(new { version = ProtocolVersion, id = JsonSerializer.SerializeToElement(message, Wire).GetProperty("id"), error = new { code = "response_too_large" } }, Wire);
        lock (outputLock) { output.WriteLine(text); output.Flush(); }
    }
}
