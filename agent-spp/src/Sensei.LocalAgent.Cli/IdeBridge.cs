using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

/// <summary>Local, bounded, credential-free transport. Domain decisions stay in Core/Sync.</summary>
public sealed class IdeBridge(FileAgentStore store, SubmissionService submissions,
    TextReader input, TextWriter output)
{
    public const int ProtocolVersion = 1;
    public const int MaxRequestChars = 64 * 1024;
    public const int MaxResponseChars = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Wire = new(AgentJson.Options) { WriteIndented = false, RespectRequiredConstructorParameters = true };
    private readonly SemaphoreSlim operations = new(1);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> pending = new();
    private readonly object outputLock = new();
    private string[]? roots;
    private readonly CodeQuizService quizzes = new(store, submissions);
    private sealed record QuizRoot(string Root);
    private sealed record QuizId(Guid Id);
    private sealed record QuizConfiguration(string Model, string? ApiKey = null, bool? Reasoning = null);
    private sealed record QuizGenerate(string Root, string Fingerprint);
    private sealed record QuizAnswers(Guid Id, int Revision, Dictionary<string, string> Answers, bool Assisted);
    private sealed record Request(int Version, string Id, string Method, JsonElement Params);
    private sealed record Hello(int ProtocolVersion, string[] WorkspaceRoots);
    private sealed record Login(string Server, bool AllowInsecureLoopback = false);
    private sealed record Cancel(string RequestId);

    public async Task Run(CancellationToken ct)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var active = new List<Task>();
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
        }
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
                var target = Args<Cancel>(request.Params).RequestId;
                var found = target is not null && pending.ContainsKey(target);
                if (found && pending.TryGetValue(target!, out var current))
                { try { current.Cancel(); } catch (ObjectDisposedException) { /* Request just completed. */ } }
                Send(new { version = ProtocolVersion, id = request.Id, result = new { cancelled = found } }); return;
            }
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            if (!pending.TryAdd(request.Id, cancellation)) throw new AgentException("duplicate_request_id");
            // Provider and HTTP calls must not block acknowledged answer saves.
            if (request.Method is not ("auth.login" or "auth.logout" or "concepts" or "quiz.generate" or "quiz.grade" or "quiz.reassess" or "quiz.sync" or "quiz.test"))
            { await operations.WaitAsync(cancellation.Token); held = true; }
            var result = await Dispatch(request.Method, request.Params, cancellation.Token);
            Send(new { version = ProtocolVersion, id = request.Id, result });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            Error(request?.Id, ex switch
            {
                OperationCanceledException => "cancelled",
                AgentException a => a.Code,
                TransportException t => t.Code,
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

    private async Task<object> Dispatch(string method, JsonElement p, CancellationToken ct)
    {
        if (method == "hello")
        {
            if (roots is not null) throw new AgentException("already_initialized");
            var hello = Args<Hello>(p);
            if (hello.ProtocolVersion != ProtocolVersion) throw new AgentException("protocol_version_unsupported");
            if (hello.WorkspaceRoots is null || hello.WorkspaceRoots.Length > 20) throw new AgentException("invalid_workspace_roots");
            var resolved = new List<string>();
            foreach (var path in hello.WorkspaceRoots)
            {
                try { resolved.Add(await new GitContext().ResolveRoot(path, ct)); }
                catch (AgentException) { /* Non-Git folders have no capture scope. */ }
            }
            roots = resolved.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            try
            {
                return new { protocolVersion = ProtocolVersion, capabilities = new[] { "protectedAnswers", "cancellation", "codeChecks" }, state = State() };
            }
            catch { roots = null; throw; }
        }
        if (roots is null) throw new AgentException("hello_required");
        switch (method)
        {
            case "state": Empty(p); return State();
            case "quiz.settings": Empty(p); return quizzes.Settings();
            case "quiz.configure":
            {
                var a = Args<QuizConfiguration>(p); return quizzes.Configure(a.Model, a.ApiKey, a.Reasoning);
            }
            case "quiz.test": Empty(p); return await quizzes.Test(ct);
            case "quiz.preview":
            {
                var root = await new GitContext().ResolveRoot(Args<QuizRoot>(p).Root, ct); RequireRoot(root);
                return await quizzes.Preview(root, ct);
            }
            case "quiz.list":
            {
                var root = Args<QuizRoot>(p).Root; RequireRoot(root); return quizzes.Sessions(root).Select(CodeQuizService.View).ToArray();
            }
            case "quiz.generate":
            {
                var a = Args<QuizGenerate>(p); var root = await new GitContext().ResolveRoot(a.Root, ct); RequireRoot(root);
                return CodeQuizService.View(await quizzes.Generate(root, a.Fingerprint, ct));
            }
            case "quiz.get": return CodeQuizService.View(quizzes.Get(Args<QuizId>(p).Id, roots));
            case "quiz.answers":
            {
                var a = Args<QuizAnswers>(p); return CodeQuizService.View(quizzes.Answers(quizzes.Get(a.Id, roots), a.Revision, a.Answers, a.Assisted));
            }
            case "quiz.grade": return CodeQuizService.View(await quizzes.Grade(quizzes.Get(Args<QuizId>(p).Id, roots), ct));
            case "quiz.reassess": return CodeQuizService.View(await quizzes.Reassess(quizzes.Get(Args<QuizId>(p).Id, roots), ct));
            case "quiz.sync": return CodeQuizService.View(await quizzes.Sync(quizzes.Get(Args<QuizId>(p).Id, roots), ct));
            case "auth.login":
            {
                var a = Args<Login>(p); await submissions.Login(a.Server, a.AllowInsecureLoopback, ct); return Profile();
            }
            case "auth.logout": Empty(p); return new { revoked = await submissions.Logout(ct) };
            case "concepts": Empty(p); return await submissions.Concepts(ct);
            default: throw new AgentException("unknown_method");
        }
    }

    private object Profile()
    {
        var p = submissions.Profile();
        return new { signedIn = p is not null, p?.Issuer, p?.OwnerId, p?.DisplayName };
    }
    private object State() => new { workspaceRoots = roots, profile = Profile() };
    private void RequireRoot(string root) { if (!roots!.Any(r => SameRoot(r, root))) throw new AgentException("repository_outside_workspace"); }
    private static bool SameRoot(string a, string b) => Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar).Equals(Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    private static T Args<T>(JsonElement value) => value.Deserialize<T>(Wire) ?? throw new AgentException("invalid_params");
    private static void Empty(JsonElement p) { if (p.ValueKind != JsonValueKind.Object || p.EnumerateObject().Any()) throw new AgentException("invalid_params"); }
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
