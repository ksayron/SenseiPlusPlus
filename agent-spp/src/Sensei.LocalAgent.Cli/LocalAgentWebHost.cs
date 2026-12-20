using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

/// <summary>A per-launch, repository-scoped browser transport. It never exposes a shell or file API.</summary>
public sealed class LocalAgentWebHost : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Wire = new(AgentJson.Options) { WriteIndented = false, RespectRequiredConstructorParameters = true };
    private static readonly HashSet<string> Methods = ["state", "model.preference", "model.test", "quiz.settings", "quiz.test", "quiz.preview", "quiz.inspect", "quiz.list", "quiz.generate", "quiz.get", "quiz.answers", "quiz.grade", "quiz.retake", "quiz.reassess", "quiz.sync", "auth.login", "auth.logout", "auth.login.auto", "auth.logout.active", "concepts", "context.saved", "context.reuse", "context.providers", "context.resolve", "context.capture", "context.check", "review.list", "review.progress", "review.get", "review.start", "review.run", "review.resolve", "review.provide", "review.questions", "hotfix.list", "hotfix.get", "hotfix.start", "hotfix.update", "hotfix.preview", "hotfix.send", "report.get", "report.generate", "report.update", "report.preview", "report.send", "report.knowledge.prepare", "report.knowledge.send", "report.knowledge.connect", "report.knowledge.poll", "report.knowledge.assess", "report.knowledge.submit"];
    private readonly WebApplication app;
    private readonly AgentOperations operations;
    private readonly Func<bool, string> currentAccount;
    // Per launch, retain full results only for recent completions. Never evict an ID and
    // treat a retry as a new mutation. All admission and retirement share the jobs lock.
    private const int RecentResults = 16, MaxRunning = 32, MaxReceipts = 65_536;
    private readonly Dictionary<Guid, Operation> jobs = new();
    private readonly Dictionary<Guid, Receipt> receipts = new();
    private readonly Queue<Guid> completed = new();
    private int receiptLimit = MaxReceipts;
    private readonly CancellationTokenSource lifetime = new();
    private Task? deliveryPump;
    private readonly SemaphoreSlim mutations = new(1);
    private readonly object launchLock = new();
    private readonly string accessToken = Token();
    private readonly DateTimeOffset launchExpires = DateTimeOffset.UtcNow.AddMinutes(2);
    private bool redeemed;
    public string LaunchCode { get; } = Token();
    public string Address { get; private set; } = "";
    private Guid? initialSession;
    private string? initialAccount;
    private bool pinActiveAccount;
    private string? accountBinding;
    public string LaunchUrl => Address + "/" + (initialAccount is null ? "" : "?account=" + initialAccount + (initialSession is { } id ? "&session=" + id : "")) + "#launch=" + LaunchCode;
    public string RepositoryRoot { get; }

    private LocalAgentWebHost(WebApplication app, AgentOperations operations, string root, Func<bool, string> currentAccount)
    { this.app = app; this.operations = operations; RepositoryRoot = root; this.currentAccount = currentAccount; }

    public static async Task<LocalAgentWebHost> Start(FileAgentStore store, SubmissionService submissions,
        string repository, string assets, int port = 0, CodeQuizService? quizService = null, CancellationToken ct = default, SubmissionService? workSubmissions = null, CodeQuizService? workQuizService = null, int operationLimit = MaxReceipts, bool exactRepository = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(operationLimit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(operationLimit, MaxReceipts);
        if (port is < 0 or > 65535) throw new AgentException("invalid_ui_port");
        var git = new GitContext();
        var root = exactRepository ? await git.ResolveExactRoot(repository, ct) : await git.ResolveRoot(repository, ct);
        assets = Path.GetFullPath(assets);
        if (!File.Exists(Path.Combine(assets, "index.html"))) throw new AgentException("agent_ui_assets_missing");
        var dispatcher = new AgentOperations(store, submissions, quizService, enforceAccount: true, workSubmissions: workSubmissions, workQuizService: workQuizService);
        await dispatcher.Dispatch("hello", JsonSerializer.SerializeToElement(new { protocolVersion = IdeBridge.ProtocolVersion, workspaceRoots = new[] { root } }), ct);
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = assets });
        builder.Logging.ClearProviders(); // No source, launch secret, answers or tokens in HTTP logs.
        builder.WebHost.ConfigureKestrel(k => { k.Listen(IPAddress.Loopback, port); k.Limits.MaxRequestBodySize = IdeBridge.MaxRequestChars; });
        var app = builder.Build();
        var host = new LocalAgentWebHost(app, dispatcher, root, (isWork) => { var profile = (isWork ? workSubmissions : submissions)?.Profile(); return profile is null ? "" : profile.Issuer + ":" + profile.OwnerId; }) { receiptLimit = operationLimit };
        app.Use(async (context, next) =>
        {
            var expected = new Uri(host.Address.Length == 0 ? "http://127.0.0.1" : host.Address).Authority;
            if (!string.Equals(context.Request.Host.Value, expected, StringComparison.OrdinalIgnoreCase))
            { context.Response.StatusCode = 403; return; }
            var origin = context.Request.Headers.Origin.ToString();
            if (origin.Length != 0 && origin != host.Address)
            { context.Response.StatusCode = 403; return; }
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                if (context.Request.Method is not ("GET" or "POST")) { context.Response.StatusCode = 405; return; }
                if (context.Request.Method == "POST" && origin != host.Address) { context.Response.StatusCode = 403; return; }
                if (context.Request.Path != "/api/v1/bootstrap" && !Equal(context.Request.Headers["X-Sensei-Session"].ToString(), host.accessToken))
                { context.Response.StatusCode = 401; return; }
                try { await next(context); }
                catch (Exception ex) when (ex is JsonException or BadHttpRequestException or AgentException or WorkModelException or TransportException or HttpRequestException)
                { context.Response.StatusCode = 400; await context.Response.WriteAsJsonAsync(new { error = ex switch { AgentException a => a.Code, WorkModelException w => w.Code, TransportException t => t.Code, HttpRequestException => "service_connection_failed", _ => "invalid_request" } }, Wire); }
                return;
            }
            await next(context);
        });
        app.MapPost("/api/v1/bootstrap", async (HttpContext context) =>
        {
            var request = await JsonSerializer.DeserializeAsync<Bootstrap>(context.Request.Body, Wire, context.RequestAborted);
            lock (host.launchLock)
            {
                if (host.redeemed || DateTimeOffset.UtcNow > host.launchExpires || !Equal(request?.Code ?? "", host.LaunchCode))
                { context.Response.StatusCode = 401; return; }
                host.redeemed = true;
            }
            await context.Response.WriteAsJsonAsync(new { token = host.accessToken }, Wire);
        });
        app.MapGet("/api/v1/session", async () => { host.RequireActiveBinding("state"); return Results.Json(new { root, state = await dispatcher.Dispatch("state", Empty(), host.lifetime.Token) }, Wire); });
        app.MapPost("/api/v1/query", async (HttpContext context) =>
        {
            var request = await JsonSerializer.DeserializeAsync<Query>(context.Request.Body, Wire, context.RequestAborted) ?? throw new AgentException("invalid_request");
            var readMethod = request.Method.StartsWith("work.", StringComparison.Ordinal) ? request.Method[5..] : request.Method;
            if (readMethod is not ("verification.exchange" or "model.status" or "context.issues" or "context.saved" or "context.providers" or "context.check" or "review.list" or "review.progress" or "review.get" or "hotfix.list" or "hotfix.get" or "report.get" or "state" or "quiz.settings" or "quiz.preview" or "quiz.inspect" or "quiz.list" or "quiz.get")) throw new AgentException("invalid_request");
            host.RequireActiveBinding(request.Method);
            await context.Response.WriteAsJsonAsync(await dispatcher.Dispatch(request.Method, request.Params, context.RequestAborted), Wire);
        });
        app.MapPost("/api/v1/operations", async (HttpContext context) =>
        {
            var request = await JsonSerializer.DeserializeAsync<OperationRequest>(context.Request.Body, Wire, context.RequestAborted) ?? throw new AgentException("invalid_request");
            if (request.Id == Guid.Empty || !Methods.Contains(request.Method.StartsWith("work.", StringComparison.Ordinal) ? request.Method[5..] : request.Method) || request.Params.ValueKind != JsonValueKind.Object) throw new AgentException("invalid_request");
            var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Method + request.Params.GetRawText())));
            return host.Accept(request, digest);
        });
        app.MapGet("/api/v1/operations/{id:guid}", (Guid id) => host.Inspect(id));
        app.MapPost("/api/v1/operations/{id:guid}/cancel", (Guid id) => host.Inspect(id, cancel: true));
        app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(assets) });
        app.MapGet("/", () => Results.File(Path.Combine(assets, "index.html"), "text/html"));
        await app.StartAsync(ct);
        host.Address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single().TrimEnd('/');
        host.deliveryPump = host.ResumeDeliveries();
        return host;
    }

    private async Task ResumeDeliveries()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            do
            {
                try { await operations.RetryWorkDeliveries(lifetime.Token); }
                catch (Exception e) when (e is AgentException or TransportException or HttpRequestException or IOException) { }
            } while (await timer.WaitForNextTickAsync(lifetime.Token));
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    private IResult Accept(OperationRequest request, string digest)
    {
        Operation job;
        lock (jobs)
        {
            if (receipts.ContainsKey(request.Id)) return Inspect(request.Id, digest);
            if (receipts.Count >= receiptLimit)
                return Results.Json(new { error = "operation_history_full" }, Wire, statusCode: 429);
            if (jobs.Count - completed.Count >= MaxRunning)
                return Results.Json(new { error = "operation_in_progress" }, Wire, statusCode: 429);
            var receipt = new Receipt(request.Method, digest, AccountKey(request.Method));
            receipts.Add(request.Id, receipt);
            job = new Operation(request.Id, receipt, lifetime.Token);
            jobs.Add(request.Id, job);
        }
        job.Task = Execute(job, request.Params);
        return Results.Json(job.View(), Wire, statusCode: 202);
    }

    private IResult Inspect(Guid id, string? digest = null, bool cancel = false)
    {
        lock (jobs)
        {
            if (!receipts.TryGetValue(id, out var receipt)) return Results.NotFound();
            if (!CanRead(receipt)) return Results.StatusCode(403);
            if (digest is not null && receipt.Digest != digest) return Results.Conflict();
            if (!jobs.TryGetValue(id, out var job))
                return Results.Json(new { error = "operation_expired" }, Wire, statusCode: 410);
            if (!cancel) return Results.Json(job.View(), Wire);
            job.Cancel.Cancel();
            return Results.Json(new { cancelled = true }, Wire);
        }
    }

    private async Task Execute(Operation job, JsonElement parameters)
    {
        var method = job.Method.StartsWith("work.", StringComparison.Ordinal) ? job.Method[5..] : job.Method;
        var mutates = method is not ("context.saved" or "context.providers" or "context.check" or "review.list" or "review.progress" or "review.get" or "hotfix.list" or "hotfix.get" or "report.get" or "state" or "quiz.settings" or "quiz.preview" or "quiz.inspect" or "quiz.list" or "quiz.get" or "concepts");
        var held = false;
        try
        {
            if (!CanRead(job.Receipt)) throw new AgentException("code_check_account_mismatch");
            RequireActiveBinding(job.Method);
            if (mutates)
            {
                held = await mutations.WaitAsync(0, job.Cancel.Token);
                if (!held) throw new AgentException("operation_in_progress");
            }
            var result = await operations.Dispatch(job.Method, parameters, job.Cancel.Token);
            if (job.Method is "auth.login.auto" or "auth.logout.active") accountBinding = operations.ActiveBinding();
            job.Complete(JsonSerializer.SerializeToElement(result, Wire), null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            job.Complete(null, ex switch {
                OperationCanceledException => "cancelled", AgentException a => a.Code, TransportException t => t.Code, WorkModelException w => w.Code,
                HttpRequestException => "service_connection_failed",
                OpenIddict.Abstractions.OpenIddictExceptions.ProtocolException => "sign_in_required",
                JsonException or ArgumentException or InvalidOperationException => "invalid_request", _ => "agent_operation_failed" });
        }
        finally
        {
            if (held) mutations.Release();
            lock (jobs)
            {
                completed.Enqueue(job.Id);
                if (completed.Count > RecentResults && jobs.Remove(completed.Dequeue(), out var expired))
                    expired.Cancel.Dispose();
            }
        }
    }

    public static async Task RunCommand(string[] args, FileAgentStore store, SubmissionService submissions, CancellationToken ct, SubmissionService? workSubmissions = null)
    {
        string root = Environment.CurrentDirectory, assets = Path.Combine(AppContext.BaseDirectory, "agent-ui");
        int port = 0; bool open = true, exactRepository = false; Guid? session = null; string? account = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--no-browser") { open = false; continue; }
            if (args[i] == "--exact-repository") { exactRepository = true; continue; }
            if (i + 1 >= args.Length) throw new AgentException("invalid_ui_arguments");
            switch (args[i])
            {
                case "--account": account = args[++i]; if (account is not ("Work" or "Personal")) throw new AgentException("invalid_ui_account"); break;
                case "--repository": root = args[++i]; break;
                case "--assets": assets = args[++i]; break;
                case "--session": if (!Guid.TryParse(args[++i], out var id)) throw new AgentException("invalid_ui_session"); session = id; break;
                case "--port": if (!int.TryParse(args[++i], out port)) throw new AgentException("invalid_ui_port"); break;
                default: throw new AgentException("invalid_ui_arguments");
            }
        }
        await using var host = await Start(store, submissions, root, assets, port, ct: ct, workSubmissions: workSubmissions, exactRepository: exactRepository);
        host.initialAccount = account ?? (session is null ? null : host.operations.ActiveAccount() ?? "Personal");
        host.pinActiveAccount = host.initialAccount is null;
        host.accountBinding = host.operations.ActiveBinding();
        if (session is { } selected)
        {
            await host.operations.Dispatch(host.initialAccount == "Work" ? "work.quiz.get" : "quiz.get", JsonSerializer.SerializeToElement(new { id = selected }), ct);
            host.initialSession = selected;
        }
        Console.WriteLine("Sensei++ local agent: " + host.Address);
        Console.WriteLine("Repository: " + host.RepositoryRoot);
        Console.WriteLine("Press Ctrl+C to stop. Saved answers remain on this device.");
        if (open) Process.Start(new ProcessStartInfo(host.LaunchUrl) { UseShellExecute = true });
        else Console.WriteLine("Open once within two minutes: " + host.LaunchUrl);
        await host.app.WaitForShutdownAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        operations.StopObservation();
        await lifetime.CancelAsync();
        if (deliveryPump is not null) await deliveryPump;
        await app.StopAsync();
        Task[] pending;
        lock (jobs) pending = jobs.Values.Select(j => j.Task ?? Task.CompletedTask).ToArray();
        await Task.WhenAll(pending);
        await app.DisposeAsync();
        foreach (var job in jobs.Values) job.Cancel.Dispose();
        mutations.Dispose(); lifetime.Dispose();
    }
    private void RequireActiveBinding(string method)
    {
        if (!pinActiveAccount) return;
        if (accountBinding != operations.ActiveBinding()) throw new AgentException("account_changed");
        if (method == "state") return;
        if (method is "auth.login.auto" or "auth.logout.active") return;
        if (accountBinding is null || method.StartsWith("work.", StringComparison.Ordinal) != accountBinding.StartsWith("Work|", StringComparison.Ordinal))
            throw new AgentException("code_check_account_mismatch");
    }
    private static string Token() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    private string AccountKey(string method) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(currentAccount(method.StartsWith("work.", StringComparison.Ordinal)))));
    // Login and logout can change the binding before the receipt completes.
    private bool CanRead(Receipt receipt) => receipt.Method is "auth.login" or "auth.logout" or "work.auth.login" or "work.auth.logout" or "auth.login.auto" or "auth.logout.active"
        || (!pinActiveAccount || accountBinding == operations.ActiveBinding()) && receipt.Account == AccountKey(receipt.Method);
    private static bool Equal(string a, string b) => a.Length == b.Length && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
    private static JsonElement Empty() => JsonSerializer.SerializeToElement(new { });
    private sealed record Bootstrap(string Code);
    private sealed record Query(string Method, JsonElement Params);
    private sealed record OperationRequest(Guid Id, string Method, JsonElement Params);
    private sealed record Receipt(string Method, string Digest, string Account);
    private sealed class Operation(Guid id, Receipt receipt, CancellationToken lifetime)
    {
        public Guid Id { get; } = id;
        public Receipt Receipt { get; } = receipt;
        public string Method => Receipt.Method;
        public CancellationTokenSource Cancel { get; } = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        public Task? Task;
        private readonly object gate = new();
        private bool done;
        private JsonElement? result;
        private string? error;
        public void Complete(JsonElement? value, string? code) { lock (gate) { result = value; error = code; done = true; } }
        public object View() { lock (gate) return new { id = Id, method = Method, state = !done ? "running" : error is null ? "completed" : error == "cancelled" ? "cancelled" : "failed", result, error }; }
    }
}
