using System.Text.Json;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

/// <summary>Shared operation boundary for stdio and the local browser host.</summary>
public sealed class AgentOperations(FileAgentStore store, SubmissionService submissions, CodeQuizService? quizService = null, bool enforceAccount = false, SubmissionService? workSubmissions = null, CodeQuizService? workQuizService = null)
{
    private static readonly JsonSerializerOptions Wire = new(AgentJson.Options) { WriteIndented = false, RespectRequiredConstructorParameters = true };
    private string[]? roots;
    private readonly CodeQuizService quizzes = quizService ?? new(store, submissions);
    private readonly AgentOperations? workOperations = workSubmissions is null ? null : new(store, workSubmissions,
        workQuizService ?? new CodeQuizService(store, workSubmissions, work: new WorkQuizAdapter(store, workSubmissions, new WorkModelTransport())), true);
    private sealed record QuizRoot(string Root);
    private sealed record QuizId(Guid Id);
    private sealed record QuizConfiguration(string Model, string? ApiKey = null, bool? Reasoning = null);
    private sealed record QuizGenerate(string Root, string Fingerprint, WorkQuizSelection? Selection = null);
    private sealed record QuizAnswers(Guid Id, int Revision, Dictionary<string, string> Answers, bool Assisted);
    private sealed record Hello(int ProtocolVersion, string[] WorkspaceRoots);
    private sealed record Login(string Server, bool AllowInsecureLoopback = false);
    public async Task<object> Dispatch(string method, JsonElement p, CancellationToken ct)
    {
        if (method == "hello")
        {
            if (roots is not null) throw new AgentException("already_initialized");
            var hello = Args<Hello>(p);
            if (hello.ProtocolVersion != IdeBridge.ProtocolVersion) throw new AgentException("protocol_version_unsupported");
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
                if (workOperations is not null) await workOperations.Dispatch("hello", p, ct);
                return new { protocolVersion = IdeBridge.ProtocolVersion, capabilities = new[] { "protectedAnswers", "cancellation", "codeChecks" }, state = State() };
            }
            catch { roots = null; throw; }
        }
        if (roots is null) throw new AgentException("hello_required");
        if (method.StartsWith("work.", StringComparison.Ordinal))
        {
            if (workOperations is null) throw new AgentException("work_client_unavailable");
            return await workOperations.Dispatch(method[5..], p, ct);
        }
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
                var root = Args<QuizRoot>(p).Root; RequireRoot(root); return quizzes.Sessions(root).Where(s => !enforceAccount || Owns(s)).Select(s => CodeQuizService.View(s, includeSource: false)).ToArray();
            }
            case "quiz.generate":
            {
                var a = Args<QuizGenerate>(p); var root = await new GitContext().ResolveRoot(a.Root, ct); RequireRoot(root);
                return CodeQuizService.View(await quizzes.Generate(root, a.Fingerprint, ct, a.Selection));
            }
            case "quiz.get": return CodeQuizService.View(Session(Args<QuizId>(p).Id));
            case "quiz.answers":
            {
                var a = Args<QuizAnswers>(p); return CodeQuizService.View(quizzes.Answers(Session(a.Id), a.Revision, a.Answers, a.Assisted));
            }
            case "quiz.grade": return CodeQuizService.View(await quizzes.Grade(Session(Args<QuizId>(p).Id), ct));
            case "quiz.reassess": return CodeQuizService.View(await quizzes.Reassess(Session(Args<QuizId>(p).Id), ct));
            case "quiz.sync": return CodeQuizService.View(await quizzes.Sync(Session(Args<QuizId>(p).Id), ct));
            case "auth.login":
            {
                var a = Args<Login>(p); await submissions.Login(a.Server, a.AllowInsecureLoopback, ct); return Profile();
            }
            case "auth.logout": Empty(p); return new { revoked = await submissions.Logout(ct) };
            case "concepts": Empty(p); return await submissions.Concepts(ct);
            default: throw new AgentException("unknown_method");
        }
    }

    private bool Owns(CodeQuizSession session)
    {
        var profile = submissions.Profile();
        return profile is not null && session.OwnerId == profile.OwnerId && session.Issuer == profile.Issuer;
    }
    private CodeQuizSession Session(Guid id)
    {
        var session = quizzes.Get(id, roots!);
        if (enforceAccount && !Owns(session)) throw new AgentException("code_check_account_mismatch");
        return session;
    }
    private object Profile()
    {
        var p = submissions.Profile();
        return new { signedIn = p is not null, p?.Issuer, p?.OwnerId, p?.DisplayName, p?.OrganizationId, work = p?.Work ?? false };
    }
    private object State() => new { workspaceRoots = roots, profile = Profile(), workSupported = workOperations is not null, workProfile = workOperations?.Profile() };
    private void RequireRoot(string root) { if (!roots!.Any(r => SameRoot(r, root))) throw new AgentException("repository_outside_workspace"); }
    private static bool SameRoot(string a, string b) => Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar).Equals(Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    private static T Args<T>(JsonElement value) => value.Deserialize<T>(Wire) ?? throw new AgentException("invalid_params");
    private static void Empty(JsonElement p) { if (p.ValueKind != JsonValueKind.Object || p.EnumerateObject().Any()) throw new AgentException("invalid_params"); }
}
