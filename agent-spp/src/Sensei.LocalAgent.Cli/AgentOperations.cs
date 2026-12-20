using System.Text.Json;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Cli;

/// <summary>Shared operation boundary for stdio and the local browser host.</summary>
public sealed partial class AgentOperations(FileAgentStore store, SubmissionService submissions, CodeQuizService? quizService = null, bool enforceAccount = false, SubmissionService? workSubmissions = null, CodeQuizService? workQuizService = null)
{
    private static readonly JsonSerializerOptions Wire = new(AgentJson.Options) { WriteIndented = false, RespectRequiredConstructorParameters = true };
    private string[]? roots;
    private readonly SubmissionService accountService = submissions;
    private readonly CodeQuizService quizzes = quizService ?? new(store, submissions);
    private CodeReportService? reports;
    private CodeReportService Reports => reports ??= new(store, accountService, quizzes);
    private CodeReviewService Reviews => new(store, accountService, quizzes);
    private HotfixReportService Hotfix => new(store, accountService, quizzes);
    private readonly AgentOperations? workOperations = workSubmissions is null ? null : new(store, workSubmissions,
        workQuizService ?? new CodeQuizService(store, workSubmissions, work: new WorkQuizAdapter(store, workSubmissions, new WorkModelTransport())), true);
    private sealed record ModelPreference(string Provider);
    private sealed record ModelCheck(string Root, WorkQuizSelection Selection);
    private sealed record QuizRoot(string Root);
    private sealed record QuizPreview(string Root, ReviewOptions? Review = null);
    private sealed record QuizInspect(string Root, ReviewOptions Review, string OccurrenceId);
    private sealed record QuizId(Guid Id);
    private sealed record QuizConfiguration(string Model, string? ApiKey = null, bool? Reasoning = null);
    private sealed record QuizGenerate(string Root, string Fingerprint, WorkQuizSelection? Selection = null, ReviewOptions? Review = null, Guid? ContextId = null, string? ContextNote = null);
    private sealed record ContextRequest(string Root, WorkQuizSelection Selection, string? Provider = null, Sensei.Client.Contracts.ExternalContextResolve? Resolve = null, Sensei.Client.Contracts.ExternalContextCapture? Capture = null, Guid? ContextId = null, bool Mine = true, int Page = 1);
    private sealed record QuizAnswers(Guid Id, int Revision, Dictionary<string, string> Answers, bool? Assisted = null);
    private sealed record ReportEdit(Guid Id, int Version, Sensei.Client.Contracts.ReportPresentation Work, Sensei.Client.Contracts.ReportPresentation Personal);
    private sealed record ReportPreview(Guid Id, string Destination);
    private sealed record ReportSend(Guid Id, string Destination, string Digest);
    private sealed record LinkedTransfer(Guid Id, int Version, string Digest);
    private sealed record LinkedPreview(Guid Id, int Version);
    private sealed record ReportAssess(Guid Id, bool Refresh = false);
    private sealed record ReviewRun(Guid Id, int Revision, bool Limited = false, bool PrepareQuestions = false);
    private sealed record ReviewQuestions(Guid Id, int? Revision = null);
    private sealed record ReviewResolve(Guid Id, int Revision, FindingResolution[] Resolutions);
    private sealed record ReviewProvide(Guid Id, int Revision, Guid RequestId, string Text);
    private sealed record HotfixEdit(Guid Id, int Revision, Sensei.Client.Contracts.ReportPresentation Presentation);
    private sealed record HotfixSend(Guid Id, string Digest, bool ConfirmedUnchecked);
    private sealed record Hello(int ProtocolVersion, string[] WorkspaceRoots);
    private sealed record Login(string Server, bool AllowInsecureLoopback = false);
    private const string SelectionFile = "active-account.protected";
    private sealed record AccountSelection(string? Account);
    public string? ActiveAccount()
    {
        var selection = store.ReadDocument<AccountSelection>(SelectionFile);
        // Legacy installs can have both profiles. Prefer Work once, without deleting either history.
        if (selection is null) return workOperations?.accountService.Profile() is not null ? "Work" : accountService.Profile() is not null ? "Personal" : null;
        return selection.Account switch
        {
            "Work" when workOperations?.accountService.Profile() is not null => "Work",
            "Personal" when accountService.Profile() is not null => "Personal",
            _ => null
        };
    }
    public string? ActiveBinding()
    {
        var mode = ActiveAccount();
        var profile = mode == "Work" ? workOperations?.accountService.Profile() : mode == "Personal" ? accountService.Profile() : null;
        return profile is null ? null : $"{mode}|{profile.Issuer}|{profile.OwnerId}|{profile.OrganizationId}";
    }
    public async Task RetryWorkDeliveries(CancellationToken ct)
    {
        if (workOperations is not null)
        {
            if (ActiveAccount() == "Work") await workOperations.RetryWorkDeliveries(ct);
            return;
        }
        if (roots is null || accountService.Profile()?.Work != true) return;
        var outbox = new WorkReportOutbox(store, accountService);
        foreach (var root in roots) await outbox.RetryPending(root, ct);
    }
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
                try { resolved.Add(await new GitContext().ResolveExactRoot(path, ct)); }
                catch (AgentException) { /* Non-Git folders have no capture scope. */ }
            }
            roots = resolved.Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).ToArray();
            try
            {
                if (workOperations is not null) await workOperations.Dispatch("hello", p, ct);
                return new { protocolVersion = IdeBridge.ProtocolVersion, capabilities = new[] { "protectedAnswers", "cancellation", "codeChecks" }, state = State() };
            }
            catch { roots = null; throw; }
        }
        if (roots is null) throw new AgentException("hello_required");
        if (method == "auth.login.auto")
        {
            if (workOperations is null) throw new AgentException("work_client_unavailable");
            using var accountLock = store.ActiveAccountLock();
            if (ActiveAccount() is not null) throw new AgentException("account_changed");
            var a = Args<Login>(p);
            var connection = await new AgentConnection(automatic: true).Login(a.Server, a.AllowInsecureLoopback, ct);
            if (ActiveAccount() is not null) throw new AgentException("account_changed");
            (connection.Work ? workOperations.accountService : accountService).SaveVerifiedConnection(connection);
            store.WithLock(() => { store.WriteDocument(SelectionFile, new AccountSelection(connection.Work ? "Work" : "Personal")); return 0; });
            return new { signedIn = true };
        }
        if (method == "auth.logout.active")
        {
            Empty(p);
            using var accountLock = store.ActiveAccountLock();
            var active = ActiveAccount();
            if (active is null) return new { revoked = true };
            // Keep any previously linked inactive account dormant. Never switch silently on sign-out.
            return new { revoked = await (active == "Work" ? workOperations!.accountService : accountService).Logout(ct,
                () => store.WriteDocument(SelectionFile, new AccountSelection(null))) };
        }
        if (method.StartsWith("work.", StringComparison.Ordinal))
        {
            if (workOperations is null) throw new AgentException("work_client_unavailable");
            if (method == "work.model.preference" && ActiveAccount() != "Work") throw new AgentException("sign_in_required");
            return await workOperations.Dispatch(method[5..], p, ct);
        }
        switch (method)
        {
            case "state": Empty(p); return State();
            case "stage.status":
            {
                var git = new GitContext();
                var requested = Args<QuizRoot>(p).Root;
                RequireRoot(requested);
                var root = await git.ResolveExactRoot(requested, ct);
                RequireRoot(root);
                return new { hasStagedChanges = await git.HasStagedChanges(root, ct) };
            }
            case "quiz.settings": Empty(p); return quizzes.Settings();
            case "quiz.configure":
            {
                var a = Args<QuizConfiguration>(p); return quizzes.Configure(a.Model, a.ApiKey, a.Reasoning);
            }
            case "model.preference":
            {
                var selection = Args<ModelPreference>(p);
                if (selection.Provider is not ("gateway" or "codex_cli")) throw new AgentException("invalid_params");
                using var held = store.ActiveAccountLock();
                if (!enforceAccount || accountService.Profile() is not { Work: true, OrganizationId: not null } account)
                    throw new AgentException("sign_in_required");
                // This is a preference only. The repo and policy are checked on every model dispatch.
                store.WithLock(() => { store.WriteDocument(ModelPreferencePath(account), selection); return 0; });
                return new { preferredWorkModel = selection.Provider };
            }
            case "model.status":
            case "model.test":
            {
                var a = Args<ModelCheck>(p);
                var root = await RequireExactRoot(a.Root, ct);
                await quizzes.WorkAdapter.CheckCli(root, a.Selection, method == "model.test", ct);
                return new { ready = true };
            }
            case "quiz.test": Empty(p); return await quizzes.Test(ct);
            case "quiz.preview":
            {
                var a = Args<QuizPreview>(p); var root = await RequireExactRoot(a.Root, ct);
                return await quizzes.Preview(root, ct, a.Review);
            }
            case "quiz.inspect":
            {
                var a = Args<QuizInspect>(p); var root = await RequireExactRoot(a.Root, ct);
                var review = a.Review with { ApprovedOccurrences = (a.Review.ApprovedOccurrences ?? []).Append(a.OccurrenceId).Distinct().ToArray() };
                var shown = await quizzes.Preview(root, ct, review);
                return new { shown.SourceText };
            }
            case "quiz.list":
            {
                var root = Args<QuizRoot>(p).Root; RequireRoot(root); var sessions = quizzes.Sessions(root).Where(s => !enforceAccount || Owns(s)).ToArray();
                var ready = sessions.Any(s => s.ReviewRunId.HasValue)
                    ? Reviews.List(root).Where(CodeReviewService.Resolved).Select(r => r.Id).ToHashSet()
                    : [];
                return sessions.Where(s => s.ReviewRunId is not { } id || ready.Contains(id)).Select(s => CodeQuizService.View(s, includeSource: false)).ToArray();
            }
            case "quiz.generate":
            {
                if (accountService.Profile()?.Work == true) throw new AgentException("complete_review_first");
                var a = Args<QuizGenerate>(p); var root = await RequireExactRoot(a.Root, ct);
                return CodeQuizService.View(await quizzes.Generate(root, a.Fingerprint, ct, a.Selection, a.Review));
            }
            case "quiz.get": return CodeQuizService.View(Session(Args<QuizId>(p).Id));
            case "context.saved":
            case "context.reuse":
            case "context.issues":
            case "context.providers":
            case "context.resolve":
            case "context.capture":
            {
                var a = Args<ContextRequest>(p); var root = await RequireExactRoot(a.Root, ct);
                var adapter = quizzes.WorkAdapter;
                var binding = (await adapter.Prepare(root, a.Selection, ct, requireModel: false)).Binding;
                if (method == "context.saved") return adapter.ExternalContext.Saved(binding);
                if (method == "context.reuse" && a.ContextId is { } savedId)
                {
                    var snapshot = adapter.ExternalContext.Get(savedId, root, binding);
                    await adapter.ExternalContext.RequireAccess(binding with { ExternalContext = snapshot }, ct);
                    return snapshot;
                }
                if (method == "context.issues") return await adapter.ExternalContext.Issues(binding, a.Mine, a.Page, ct);
                if (method == "context.providers") return await adapter.ExternalContext.Providers(binding, ct);
                if (method == "context.resolve" && a.Provider is not null && a.Resolve is not null) return await adapter.ExternalContext.Resolve(binding, a.Provider, a.Resolve, ct);
                if (method == "context.capture" && a.Capture is not null) return await adapter.ExternalContext.Capture(binding, a.Capture, ct);
                throw new AgentException("invalid_params");
            }
            case "context.check":
            {
                var run = Review(Args<QuizId>(p).Id);
                return (object?)await quizzes.WorkAdapter.ExternalContext.Check(run.Binding, ct) ?? new { };
            }
            case "review.list": { var a = Args<QuizRoot>(p); RequireRoot(a.Root); return Reviews.List(a.Root); }
            case "review.progress": { var review = Review(Args<QuizId>(p).Id); return new { review.Id, review.State, review.Stage, review.Progress, review.Revision }; }
            case "review.get": return Review(Args<QuizId>(p).Id);
            case "review.start":
            {
                var a = Args<QuizGenerate>(p); var root = await RequireExactRoot(a.Root, ct);
                return await Reviews.Start(root, a.Fingerprint, a.Selection, a.Review, ct, a.ContextId, a.ContextNote);
            }
            case "review.run":
            {
                var a = Args<ReviewRun>(p); Review(a.Id); return await Reviews.Run(a.Id, a.Revision, a.Limited, ct, a.PrepareQuestions);
            }
            case "review.resolve":
            {
                var a = Args<ReviewResolve>(p); Review(a.Id); return Reviews.Resolve(a.Id, a.Revision, a.Resolutions);
            }
            case "review.provide":
            {
                var a = Args<ReviewProvide>(p); Review(a.Id); return await Reviews.Provide(a.Id, a.Revision, a.RequestId, a.Text, ct);
            }
            case "review.questions":
            {
                var a = Args<ReviewQuestions>(p);
                var run = Review(a.Id);
                return CodeQuizService.View(await Reviews.Questions(a.Id, ct, a.Revision ?? run.Revision));
            }
            case "hotfix.list": { var a = Args<QuizRoot>(p); RequireRoot(a.Root); return Hotfix.List(a.Root); }
            case "hotfix.get": return HotfixDraft(Args<QuizId>(p).Id);
            case "hotfix.start":
            {
                var a = Args<QuizGenerate>(p); var root = await RequireExactRoot(a.Root, ct);
                return await Hotfix.Start(root, a.Fingerprint, a.Selection, a.Review, ct, a.ContextId);
            }
            case "hotfix.update": { var a = Args<HotfixEdit>(p); HotfixDraft(a.Id); return Hotfix.Update(a.Id, a.Revision, a.Presentation); }
            case "hotfix.preview": { var a = Args<QuizId>(p); HotfixDraft(a.Id); return await Hotfix.Preview(a.Id, ct); }
            case "hotfix.send": { var a = Args<HotfixSend>(p); HotfixDraft(a.Id); return await Hotfix.Send(a.Id, a.Digest, a.ConfirmedUnchecked, ct); }
            case "verification.exchange": return await Exchange(Args<ExchangeRequest>(p), ct);
            case "quiz.answers":
            {
                var a = Args<QuizAnswers>(p); return CodeQuizService.View(quizzes.Answers(Session(a.Id), a.Revision, a.Answers, a.Assisted));
            }
            case "quiz.grade": return CodeQuizService.View(await quizzes.Grade(Session(Args<QuizId>(p).Id), ct));
            case "quiz.retake": return CodeQuizService.View(await quizzes.Retake(Session(Args<QuizId>(p).Id), ct));
            case "quiz.reassess": return CodeQuizService.View(await quizzes.Reassess(Session(Args<QuizId>(p).Id), ct));
            case "quiz.sync": return CodeQuizService.View(await quizzes.Sync(Session(Args<QuizId>(p).Id), ct));
            case "report.get": return Reports.View(Session(Args<QuizId>(p).Id));
            case "report.generate": return await Reports.Generate(Session(Args<QuizId>(p).Id), ct);
            case "report.update":
            {
                var a = Args<ReportEdit>(p); return Reports.Update(Session(a.Id), a.Version, a.Work, a.Personal);
            }
            case "report.preview":
            {
                var a = Args<ReportPreview>(p); return await Reports.Preview(Session(a.Id), a.Destination, ct);
            }
            case "report.send":
            {
                var a = Args<ReportSend>(p); return await Reports.Send(Session(a.Id), a.Destination, a.Digest, ct);
            }
            case "report.knowledge.prepare":
            {
                var a = Args<LinkedPreview>(p); return await Reports.PrepareLinkedKnowledge(Session(a.Id), a.Version, ct);
            }
            case "report.knowledge.send":
            {
                var a = Args<LinkedTransfer>(p); return await Reports.SendLinkedKnowledge(Session(a.Id), a.Version, a.Digest, ct);
            }
            case "report.knowledge.connect": return await Reports.ConnectKnowledge(Session(Args<QuizId>(p).Id), ct);
            case "report.knowledge.poll": return await Reports.PollKnowledge(Session(Args<QuizId>(p).Id), ct);
            case "report.knowledge.assess":
            {
                var a = Args<ReportAssess>(p); return await Reports.AssessKnowledge(Session(a.Id), a.Refresh, ct);
            }
            case "report.knowledge.submit":
            {
                var a = Args<ReportSend>(p); return await Reports.SubmitKnowledge(Session(a.Id), a.Digest, ct);
            }
            case "auth.login":
            {
                var a = Args<Login>(p); await accountService.Login(a.Server, a.AllowInsecureLoopback, ct); return Profile();
            }
            case "auth.logout": Empty(p); return new { revoked = await accountService.Logout(ct) };
            case "concepts": Empty(p); return await accountService.Concepts(ct);
            default: throw new AgentException("unknown_method");
        }
    }

    private bool Owns(CodeQuizSession session)
    {
        var profile = accountService.Profile();
        return profile is not null && session.OwnerId == profile.OwnerId && session.Issuer == profile.Issuer;
    }
    private CodeQuizSession Session(Guid id)
    {
        var session = quizzes.Get(id, roots!);
        if (enforceAccount && !Owns(session)) throw new AgentException("code_check_account_mismatch");
        if (session.ReviewRunId is { } review && !CodeReviewService.Resolved(Review(review))) throw new AgentException("resolve_findings_first");
        return session;
    }
    private CodeReviewRun Review(Guid id) { var r = Reviews.Get(id); RequireRoot(r.Root); return r; }
    private HotfixReportDraft HotfixDraft(Guid id) { var d = Hotfix.Get(id); RequireRoot(d.Root); return d; }
    private static string ModelPreferencePath(Connection account)
    {
        var scope = System.Text.Encoding.UTF8.GetBytes($"{account.Issuer}\n{account.OwnerId:D}\n{account.OrganizationId:D}");
        return "work-model-preference-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(scope)) + ".protected";
    }
    private object Profile()
    {
        var p = accountService.Profile();
        return new { signedIn = p is not null, p?.Issuer, p?.OwnerId, p?.DisplayName, p?.OrganizationId, work = p?.Work ?? false,
            preferredWorkModel = p is { Work: true, OrganizationId: not null } ?
                store.WithLock(() => store.ReadDocument<ModelPreference>(ModelPreferencePath(p)))?.Provider ?? "gateway" : null };
    }
    private object State() => new { workspaceRoots = roots, profile = Profile(), workSupported = workOperations is not null, workProfile = workOperations?.Profile(), activeAccount = ActiveAccount() };
    private async Task<string> RequireExactRoot(string root, CancellationToken ct)
    {
        RequireRoot(root);
        return await new GitContext().ResolveExactRoot(root, ct);
    }
    private void RequireRoot(string root) { if (!roots!.Any(r => SameRoot(r, root))) throw new AgentException("repository_outside_workspace"); }
    private static bool SameRoot(string a, string b) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static T Args<T>(JsonElement value) => value.Deserialize<T>(Wire) ?? throw new AgentException("invalid_params");
    private static void Empty(JsonElement p) { if (p.ValueKind != JsonValueKind.Object || p.EnumerateObject().Any()) throw new AgentException("invalid_params"); }
}
