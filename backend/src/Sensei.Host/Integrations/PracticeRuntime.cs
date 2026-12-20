using Sensei.Modules.Evidence.Domain;
using Sensei.Host.Administration;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Integrations;

internal static class PracticeMapping
{
    public static void Configure<T>(EntityTypeBuilder<T> b, string table) where T : class
    {
        b.ToTable(table, "learning"); b.HasKey("Id"); b.Property<Guid>("Id").ValueGeneratedNever();
        foreach (var p in typeof(T).GetProperties())
        {
            var column = b.Property(p.Name).HasColumnName(Regex.Replace(p.Name, "(?<!^)([A-Z])", "_$1").ToLowerInvariant());
            if (p.Name.EndsWith("Json", StringComparison.Ordinal)) column.HasColumnType("jsonb");
            if (p.Name == "Version") column.IsConcurrencyToken();
        }
        b.HasOne<UserAccount>().WithMany().HasForeignKey("OwnerId").OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class PracticeRunMapping : IEntityTypeConfiguration<PracticeRun> { public void Configure(EntityTypeBuilder<PracticeRun> b) { PracticeMapping.Configure(b, "practice_runs"); b.HasIndex(x => new { x.OwnerId, x.CreatedAt }); b.HasAlternateKey(x => new { x.OwnerId, x.Id }); } }
internal sealed class PracticeReceiptMapping : IEntityTypeConfiguration<PracticeCommandReceipt> { public void Configure(EntityTypeBuilder<PracticeCommandReceipt> b) { PracticeMapping.Configure(b, "practice_receipts"); b.HasOne<PracticeRun>().WithMany().HasForeignKey(x => new { x.OwnerId, x.RunId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Cascade); } }
internal sealed class PracticeEvidenceMapping : IEntityTypeConfiguration<PracticeEvidence> { public void Configure(EntityTypeBuilder<PracticeEvidence> b) { PracticeMapping.Configure(b, "practice_evidence"); b.HasIndex(x => new { x.OwnerId, x.ReceivedAt, x.Id }); b.HasIndex(x => new { x.RunId, x.ConceptId }).IsUnique(); b.HasOne<PracticeRun>().WithMany().HasForeignKey(x => new { x.OwnerId, x.RunId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Cascade); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class PracticeJobMapping : IEntityTypeConfiguration<PracticeCodeJob> { public void Configure(EntityTypeBuilder<PracticeCodeJob> b) { PracticeMapping.Configure(b, "practice_code_jobs"); b.HasIndex(x => x.State); b.HasOne<PracticeRun>().WithMany().HasForeignKey(x => new { x.OwnerId, x.RunId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Cascade); } }

public sealed record PracticeCommand(Guid OperationId, string Action, PracticeAnswer? Answer = null, string? Failure = null, string? Prediction = null);
public sealed record PracticeStepView(string Id, string Kind, string Phase, string Title, string Prompt, PracticeOption[] Options, PracticeStepState State);
public sealed record PracticeRunView(Guid Id, string ScenarioKey, int SchemaVersion, string DefinitionHash, string Title, string Locale, string Layout, int Step, int StepCount, int Version, bool Completed, PracticeStepView Current, DateTimeOffset CreatedAt,
    PracticeSummary? Summary = null, IncidentReview? Incident = null, string? FailureReason = null,
    string? ConceptKey = null, Guid? ConceptId = null, bool RequiresCompiler = false,
    PracticeBreakdown? Breakdown = null);
public sealed record PracticeBreakdown(double? Before, double? After, int Independent, int Assisted, bool Replaced);
public sealed record PracticeSummary(double? Estimate, int EvidenceCount);
public sealed record IncidentReview(bool DiagnosisCorrect, string[] BeforeWrite, string[] AfterWrite);
public sealed class PracticeRuntime(SenseiDbContext db, TransactionRunner tx, TimeProvider clock, PracticeCodeExecutor executor, PracticeAuthoring procedures)
{
    private static readonly JsonSerializerOptions Json = PracticePolicy.Json;
    private static ApiContractException Error(string code, int status = 409) => new(code, status, code, code);
    private async Task Personal(Guid owner, CancellationToken ct) { if (!await db.Set<UserAccount>().AnyAsync(x => x.Id == owner && x.AccountType == AccountType.Personal, ct)) throw Error("personal_account_required", 403); }
    public async Task<PracticeRun> Find(Guid owner, Guid id, CancellationToken ct)
    {
        await Personal(owner, ct);
        return await db.Set<PracticeRun>().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == owner, ct) ?? throw new ResourceNotFoundException();
    }
    private static Dictionary<string, PracticeStepState> States(PracticeRun r) => JsonSerializer.Deserialize<Dictionary<string, PracticeStepState>>(r.StateJson, Json)!;
    private static PracticeDefinition Definition(PracticeRun r)
    {
        var d = JsonSerializer.Deserialize<PracticeDefinition>(r.DefinitionJson, Json) ?? throw Error("scenario_revision_unavailable");
        if (d.Hash != r.DefinitionHash) throw Error("scenario_revision_unavailable"); return d;
    }
    private static PracticeStepState State(PracticeRun run, ScenarioStep step) => States(run).GetValueOrDefault(step.Id) ?? new(step.Id switch
    {
        "incident" => PracticePolicy.IncidentStarter(step.Expected),
        "slot-ownership" => new PracticeAnswer(Source: SlotCancellation.Starter),
        "orders-query" => new PracticeAnswer(Source: EfOrders.Starter),
        "transfer-isolated-stages" => new PracticeAnswer(Source: PracticeCatalogue.StageStarter),
        _ => new PracticeAnswer(Source: step.Kind == "code" ? ChapterPrograms.Find(step.Id)?.Starter ?? PracticeCatalogue.Starter : null)
    });
    public static PracticeRunView View(PracticeRun r)
    {
        var d = Definition(r); var s = d.Steps[r.Step];
        var state = State(r, s);
        var incident = s.Id == "incident" && state.Submitted
            ? new IncidentReview(state.Answer.Choice == s.Expected,
                PracticePolicy.Simulate(state.Answer, "before-write").Trace,
                PracticePolicy.Simulate(state.Answer, "after-write").Trace)
            : null;
        return new(r.Id, r.ScenarioKey, d.SchemaVersion, r.DefinitionHash, d.Title, r.Locale, d.Layout, r.Step, d.Steps.Length, r.Version, r.CompletedAt != null,
            new(s.Id, s.Kind, s.Phase, s.Title, s.Prompt, s.Options, state), r.CreatedAt, Incident: incident, ConceptKey: d.ConceptKey, RequiresCompiler: RequiresCompiler(d));
    }

    private static bool RequiresCompiler(PracticeDefinition d) => d.Steps.Any(s => s.Kind == "code");
    private static object Card(PracticeDefinition d, PracticeCodeExecutor runner)
    {
        var target = PracticeAuthoring.Placement(d.ConceptKey);
        var code = RequiresCompiler(d);
        var format = code ? "code" : d.Steps.Any(s => s.Kind == "procedure") ? "procedure" :
            d.Steps.Any(s => s.Kind == "graph") ? "circuit" : d.Layout == "lesson" ? "lesson" : "lab";
        return new { d.Key, d.SchemaVersion, d.Revision, d.Title, d.Description, d.Layout, d.MaterialKey,
            d.ConceptKey, courseKey = target?.CourseKey, chapterKey = target?.ChapterKey,
            format, requiresCompiler = code, codeAvailable = runner.Enabled, steps = d.Steps.Length,
            difficulty = code || d.Steps.Length >= 4 ? "advanced" : format == "procedure" ? "intro" : "intermediate" };
    }

    private async Task<PracticeRunView> Present(PracticeRun run, CancellationToken ct)
    {
        var view = View(run);
        if (view.Current is { Kind: "code", State: { Submitted: true, Correct: false, Answer.JobId: Guid jobId } })
        {
            var output = await db.Set<PracticeCodeJob>().Where(j => j.Id == jobId && j.OwnerId == run.OwnerId &&
                j.RunId == run.Id && j.Step == run.Step && j.Passed == false).Select(j => j.Output).SingleOrDefaultAsync(ct);
            // Keep compiler and learner output out of persisted command receipts.
            if (output != null && (output.StartsWith("SQL [", StringComparison.Ordinal) || output.StartsWith("stage_", StringComparison.Ordinal) || output.StartsWith("compile_error", StringComparison.Ordinal)))
                view = view with { FailureReason = output.Split('\n')[0].Trim() };
        }
        if (!run.CompletedAt.HasValue) return view;
        var key = Definition(run).ConceptKey;
        var conceptId = await db.Set<Concept>().Where(c => c.Key == key).Select(c => c.Id).SingleAsync(ct);
        var history = await db.Set<PracticeEvidence>().AsNoTracking()
            .Where(e => e.OwnerId == run.OwnerId && e.ConceptId == conceptId)
            .OrderBy(e => e.ReceivedAt).ThenBy(e => e.Id).ToArrayAsync(ct);
        var index = Array.FindIndex(history, e => e.RunId == run.Id);
        var counted = PracticeEstimatePolicy.Counted(history);
        var estimate = PracticeEstimatePolicy.EstimateCounted(counted);
        return view with
        {
            ConceptId = conceptId, Summary = new(estimate, counted.Length),
            Breakdown = index < 0 ? null : new(
                PracticeEstimatePolicy.Estimate(history.Take(index)),
                PracticeEstimatePolicy.Estimate(history.Take(index + 1)),
                counted.Count(e => e.Weight == 1), counted.Count(e => e.Weight < 1),
                history.Take(index).Any(e => e.Family == history[index].Family))
        };
    }

    private async Task Discard(Guid owner, Guid id, int version, CancellationToken ct) =>
        await tx.RunAsync(async () =>
        {
            await tx.LockAsync($"practice:{owner}", ct);
            var run = await Find(owner, id, ct);
            VersionPrecondition.RequireCurrent(run.Version, version);
            // A submitted transfer may have evidence before the learner clicks Finish.
            if (run.CompletedAt != null || await db.Set<PracticeEvidence>().AnyAsync(x => x.RunId == id, ct)
                || await db.Set<PracticeCodeJob>().AnyAsync(x => x.RunId == id && (x.State == "Queued" || x.State == "Running"), ct))
                throw Error("practice_already_submitted");
            db.Remove(run);
            return true;
        }, ct);

    public async Task<PracticeRunView> Start(Guid owner, string key, string locale, Guid operation, CancellationToken ct) => await tx.RunAsync(async () =>
    {
        await Personal(owner, ct); if (locale is not ("ru" or "en") || operation == Guid.Empty) throw new ArgumentException("invalid_practice_start");
        await tx.LockAsync($"practice:{owner}", ct);
        var existing = await db.Set<PracticeRun>().SingleOrDefaultAsync(x => x.Id == operation, ct);
        if (existing != null) { if (existing.OwnerId != owner || existing.ScenarioKey != key || existing.Locale != locale) throw Error("operation_identity_conflict"); return await Present(existing, ct); }
        var variant = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 2);
        var d = await procedures.Find(key, locale, variant, ct);
        // Keep stable answer IDs. Persist the shuffled presentation with the attempt.
        if (ChapterPrograms.All.Any(p => p.Key == key))
        {
            var options = d.Steps[0].Options.ToArray();
            System.Security.Cryptography.RandomNumberGenerator.Shuffle(options.AsSpan());
            d.Steps[0] = d.Steps[0] with { Options = options };
        }
        if (!await db.Set<Concept>().AnyAsync(x => x.Key == d.ConceptKey && x.IsActive, ct)) throw Error("scenario_concept_unavailable");
        var r = new PracticeRun { Id = operation, OwnerId = owner, ScenarioKey = key, Locale = locale, Variant = variant, DefinitionHash = d.Hash, DefinitionJson = JsonSerializer.Serialize(d, Json), CreatedAt = clock.GetUtcNow() };
        db.Add(r); return View(r);
    }, ct);
    public async Task<PracticeRunView> Command(Guid owner, Guid id, int version, PracticeCommand command, CancellationToken ct) => await tx.RunAsync(async () =>
    {
        await tx.LockAsync($"practice:{owner}", ct); var r = await Find(owner, id, ct);
        if (command.OperationId == Guid.Empty) throw new ArgumentException("operation_required");
        var digest = PracticePolicy.Hash(JsonSerializer.Serialize(new { id, version, command }, Json));
        var receipt = await db.Set<PracticeCommandReceipt>().SingleOrDefaultAsync(x => x.Id == command.OperationId, ct);
        if (receipt != null) { if (receipt.OwnerId != owner || receipt.RunId != id || receipt.Digest != digest) throw Error("operation_identity_conflict"); return JsonSerializer.Deserialize<PracticeRunView>(receipt.ResponseJson, Json)!; }
        VersionPrecondition.RequireCurrent(r.Version, version);
        if (r.CompletedAt != null) throw Error("practice_completed");
        var d = Definition(r);
        if (d.Key == "message-ack" && d.Revision != "ack-4") throw Error("practice_superseded");
        var step = d.Steps[r.Step]; var state = State(r, step); var states = States(r);
        if (state.Submitted && step.Phase == "transfer" && command.Action != "next") throw Error("transfer_already_graded");
        if (step.Phase == "transfer" && await db.Set<PracticeCodeJob>().AnyAsync(x => x.RunId == id && x.Step == r.Step && x.TestVersion != PreviewVersion, ct) && command.Action is not ("submit" or "next")) throw Error("transfer_submission_locked");
        switch (command.Action)
        {
            case "save":
                var answer = command.Answer ?? throw new ArgumentException("answer_required"); Validate(answer, step); state = state with { Answer = answer, Submitted = false, Correct = null, Feedback = null, Trace = null, Experiments = 0, ExperimentMask = 0 }; break;
            case "hint":
            case "reference":
                if (step.Kind == "procedure") throw new ArgumentException("unsupported_practice_action");
                state = state with { Help = Math.Max(state.Help, command.Action == "hint" ? 1 : 2), Feedback = command.Action == "hint" ? step.Hint : step.Reference }; break;
            case "experiment":
                if (step.Kind != "graph" || step.Phase != "learning" || command.Failure is not ("before-write" or "after-write") || command.Prediction is not ("safe" or "loss" or "duplicate")) throw new ArgumentException("invalid_experiment");
                var simulation = PracticePolicy.Simulate(state.Answer, command.Failure);
                var actual = simulation.Safe ? "safe" : simulation.Trace.Contains("effect_duplicated") ? "duplicate" : "loss";
                state = state with { Trace = simulation.Trace, Experiments = state.Experiments + 1, ExperimentMask = state.ExperimentMask | (command.Failure == "before-write" ? 1 : 2), Feedback = command.Prediction == actual ? "prediction_matched" : "prediction_differed" }; break;
            case "submit":
                string? retryFeedback = null;
                bool correct;
                if (step.Kind == "code")
                {
                    var job = await db.Set<PracticeCodeJob>().SingleOrDefaultAsync(x => x.Id == state.Answer.JobId && x.OwnerId == owner && x.RunId == id && x.Step == r.Step, ct) ?? throw Error("code_tests_required");
                    if (job.TestVersion == PreviewVersion) throw Error("code_tests_required");
                    if (job.State != "Completed" || job.Passed == null) throw Error("code_tests_incomplete");
                    if (job.SourceHash != PracticePolicy.Hash(state.Answer.Source ?? "")) throw Error("code_test_source_changed"); correct = job.Passed.Value;
                }
                else if (step.Id == "deadline-v1" && step.Kind == "deadline-policy")
                {
                    var failed = DeadlineChain.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "book-endpoint-v1" && step.Kind == "book-endpoint-policy")
                {
                    var failed = BookEndpoint.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "restore-orders-v1" && step.Kind == "restore-orders-policy")
                {
                    var failed = RestoreLedger.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "git-index-v1" && step.Kind == "git-index-policy")
                {
                    var failed = ReleaseIndex.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "docker-layers-v1" && step.Kind == "docker-layers-policy")
                {
                    var failed = LayerBuild.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "stream-frames-v1" && step.Kind == "stream-frames-policy")
                {
                    var failed = StreamDecoder.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "fee-tests-v1" && step.Kind == "fee-tests-policy")
                {
                    var failed = BoundarySuite.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "paging-contract-v1" && step.Kind == "paging-contract-policy")
                {
                    var failed = ApiContract.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "bulkhead-pool-v1" && step.Kind == "bulkhead-pool-policy")
                {
                    var failed = WorkerQuota.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "roster-access-v1" && step.Kind == "roster-access-policy")
                {
                    var failed = RosterAccess.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "order-transitions-v1" && step.Kind == "order-transitions-policy")
                {
                    var failed = OrderMachine.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "safe-log-v1" && step.Kind == "safe-log-policy")
                {
                    var failed = LogProjection.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "service-match-v1" && step.Kind == "service-match-policy")
                {
                    var failed = ServiceMatch.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "topic-routing-v1" && step.Kind == "topic-routing-policy")
                {
                    var failed = TopicBinding.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "offset-cursor-v1" && step.Kind == "offset-cursor-policy")
                {
                    var failed = OffsetCursor.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "stampede-v1" && step.Kind == "stampede-policy")
                {
                    var failed = MissCoordination.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "cursor-feed-v1" && step.Kind == "cursor-feed-policy")
                {
                    var failed = PageCursor.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "tail-budget-v1" && step.Kind == "tail-budget-policy")
                {
                    var failed = TailBudget.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "invoice-totals-v1" && step.Kind == "invoice-totals-policy")
                {
                    var failed = InvoiceRows.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "order-keys-v1" && step.Kind == "order-keys-policy")
                {
                    var failed = OrderKeys.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "amount-rule-v1" && step.Kind == "amount-rule-policy")
                {
                    var failed = AmountConstraint.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "row-revision-v1" && step.Kind == "row-revision-policy")
                {
                    var failed = RowRevision.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "sqlite-links-v1" && step.Kind == "sqlite-links-policy")
                {
                    var failed = ForeignSwitch.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "revenue-pipe-v1" && step.Kind == "revenue-pipe-policy")
                {
                    var failed = RevenuePipe.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "ado-transfer-v1" && step.Kind == "ado-transfer-policy")
                {
                    var failed = LocalTransaction.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "ef-import-v1" && step.Kind == "ef-import-policy")
                {
                    var failed = ScopedImport.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "ef-preview-v1" && step.Kind == "ef-preview-policy")
                {
                    var failed = TrackedPreview.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "money-round-v1" && step.Kind == "money-round-policy")
                {
                    var failed = InvoiceRounding.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "drain-channel-v1" && step.Kind == "drain-channel-policy")
                {
                    var failed = DrainChannel.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "asp-v1" && step.Kind == "asp-policy")
                {
                    var failed = PipelineOrder.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "rollout-v1" && step.Kind == "rollout-policy")
                {
                    var failed = RollingUpdate.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "volume-v1" && step.Kind == "volume-policy")
                {
                    var failed = RecreateVolume.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "release-v1" && step.Kind == "release-policy")
                {
                    var failed = ReleaseRace.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = string.Join("\n",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "checkout-v1" && step.Kind == "trace-policy")
                {
                    var failed = CheckoutTrace.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = (r.Locale == "ru"
                            ? $"{failed.Total}/180 мс. Полных позиций: {failed.Returned}/{failed.Items}. Соединений: {failed.Peak}/2."
                            : $"{failed.Total}/180 ms. Complete items: {failed.Returned}/{failed.Items}. Connections: {failed.Peak}/2.")
                            + "\n" + step.Reference;
                }
                else if (step.Id == "price-v1" && step.Kind == "price-policy")
                {
                    var failed = PriceCache.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = (r.Locale == "ru"
                            ? $"Чтений БД: {failed.Reads}/2. Нарушений свежести: {failed.Stale}."
                            : $"DB reads: {failed.Reads}/2. Freshness violations: {failed.Stale}.")
                            + "\n" + string.Join(" · ",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "tickets-v1" && step.Kind == "ticket-policy")
                {
                    var failed = TicketRace.Run(state.Answer.Source,true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                        retryFeedback = (r.Locale == "ru"
                            ? $"Было мест: {failed.Stock}. Осталось: {failed.Left}. Броней: {failed.Sales.Length}."
                            : $"Seats: {failed.Stock}. Remaining: {failed.Left}. Bookings: {failed.Sales.Length}.")
                            + "\n" + string.Join(" · ",failed.Trace) + "\n" + step.Reference;
                }
                else if (step.Id == "reservation-policy-v1" && step.Kind == "http-policy")
                {
                    var failed = ReservationPolicy.Run(state.Answer.Source, true).FirstOrDefault(t => !t.Passed);
                    correct = failed == null;
                    if (failed != null)
                    {
                        var details = string.Join(" → ", failed.Trace);
                        retryFeedback = (r.Locale == "ru"
                            ? $"Через {failed.Seconds} с · {failed.Initial}: броней {failed.Bookings}, подтверждение не получено или операция повторилась."
                            : $"At {failed.Seconds}s · {failed.Initial}: {failed.Bookings} bookings, confirmation missing or duplicate.") + "\n" + details + "\n" + step.Reference;
                    }
                }
                else if (step.Id == "refund-v1" && step.Kind == "lab")
                {
                    var mission = Sensei.PracticeLab.Catalogue.Default;
                    if (mission.Id != "refund" || mission.Revision != 1) throw Error("scenario_revision_unavailable");
                    Sensei.PracticeLab.Solution? solution;
                    try { solution = JsonSerializer.Deserialize<Sensei.PracticeLab.Solution>(state.Answer.Source ?? "null", Json); }
                    catch (JsonException) { throw new ArgumentException("invalid_lab_solution"); }
                    if (!Sensei.PracticeLab.Simulation.IsValid(solution, mission)) throw new ArgumentException("invalid_lab_solution");
                    correct = Sensei.PracticeLab.Simulation.Run(solution!, mission.Seed, true, mission).Passed;
                }
                else if (step.Kind == "procedure")
                {
                    var failure = PracticeAuthoring.Check(step, state.Answer.Source);
                    correct = failure is null;
                    if (!correct) retryFeedback = failure + "\n" + step.Reference;
                }
                else if (step.Id == "incident")
                {
                    if (state.Answer.Choice == null) throw Error("answer_required");
                    correct = PracticePolicy.IncidentPassed(state.Answer, step.Expected);
                }
                else if (step.Kind == "graph")
                { if (step.Phase == "learning" && state.ExperimentMask != 3) throw Error("experiments_required"); var simulationResult = PracticePolicy.Simulate(state.Answer, step.Failure ?? "after-write"); correct = simulationResult.Safe && PracticePolicy.Simulate(state.Answer, "before-write").Safe; state = state with { Trace = simulationResult.Trace }; }
                else correct = state.Answer.Choice == step.Expected;
                state = state with { Submitted = true, Correct = correct, Feedback = retryFeedback ?? step.Reference };
                if (step.Phase == "transfer")
                {
                    var concept = await db.Set<Concept>().SingleAsync(x => x.Key == d.ConceptKey, ct);
                    db.Add(new PracticeEvidence { OwnerId = owner, RunId = id, ConceptId = concept.Id, Family = d.Key, DefinitionHash = d.Hash, Score = correct ? 1 : 0, Weight = PracticePolicy.Weight(state.Help), ReceivedAt = clock.GetUtcNow() });
                }
                break;
            case "next":
                if (!state.Submitted) throw Error("answer_required");
                if (r.Step == d.Steps.Length - 1) r.CompletedAt = clock.GetUtcNow(); else r.Step++; break;
            default: throw new ArgumentException("unsupported_practice_action");
        }
        states[step.Id] = state; r.StateJson = JsonSerializer.Serialize(states, Json); r.Version++;
        var view = await Present(r, ct); db.Add(new PracticeCommandReceipt { Id = command.OperationId, OwnerId = owner, RunId = id, Digest = digest, ResponseJson = JsonSerializer.Serialize(view, Json) }); return view;
    }, ct);
    private static void Validate(PracticeAnswer a, ScenarioStep step)
    {
        if (step.Kind == "procedure")
        {
            if (a.Source is not { Length: <= 32 }) throw new ArgumentException("invalid_procedure_order");
            PracticeAuthoring.Check(step, a.Source);
        }
        static bool Edge(string edge) { var parts = edge.Split(':'); return parts.Length == 3 && parts[0] != parts[1] && parts.Take(2).All(x => x is "broker" or "consumer" or "database") && parts[2] is "deliver" or "write" or "ack"; }
        if (a.Source?.Length > 30000 || a.Edges?.Length > 6 || a.Edges?.Any(x => !Edge(x)) == true || a.Edges?.Distinct().Count() != a.Edges?.Length || a.Choice != null && !step.Options.Any(x => x.Id == a.Choice)) throw new ArgumentException("invalid_practice_answer");
    }
    internal const string PreviewVersion = "di-preview-v1";
    public async Task<PracticeCodeJob> Test(Guid owner, Guid id, int version, CancellationToken ct, bool preview = false) => await tx.RunAsync(async () =>
    {
        if (!executor.Enabled) throw Error("runner_unavailable", 503);
        await tx.LockAsync($"practice:{owner}", ct); var r = await Find(owner, id, ct); VersionPrecondition.RequireCurrent(r.Version, version);
        var step = Definition(r).Steps[r.Step]; var state = State(r, step);
        if (step.Kind != "code" || state.Submitted && step.Phase == "transfer" || r.CompletedAt != null) throw Error("code_tests_unavailable");
        if (step.Phase == "transfer" && await db.Set<PracticeCodeJob>().AnyAsync(x => x.RunId == id && x.Step == r.Step && x.TestVersion != PreviewVersion && (x.Passed != null || x.State == "Queued" || x.State == "Running"), ct)) throw Error("transfer_already_submitted");
        if (await db.Set<PracticeCodeJob>().AnyAsync(x => x.OwnerId == owner && (x.State == "Queued" || x.State == "Running"), ct)) throw Error("code_test_already_running");
        var source = state.Answer.Source ?? ""; if (source.Length is < 1 or > 30000) throw new ArgumentException("invalid_source");
        var job = new PracticeCodeJob { OwnerId = owner, RunId = id, Step = r.Step, Source = source, SourceHash = PracticePolicy.Hash(source), CreatedAt = clock.GetUtcNow() }; db.Add(job);
        if (preview)
        {
            if (step.Phase != "transfer") throw Error("code_preview_unavailable");
            // Never bind rehearsal output to the authoritative run or its receipts.
            job.TestVersion = PreviewVersion;
            return job;
        }
        var states = States(r); states[step.Id] = state with { Answer = state.Answer with { JobId = job.Id } }; r.StateJson = JsonSerializer.Serialize(states, Json); r.Version++; return job;
    }, ct);
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/practice").RequireAuthorization().WithTags("Practice scenarios");
        if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing") && !app.Configuration.GetValue<bool>("Practice:PreviewEnabled"))
            g.AddEndpointFilter((_, _) => ValueTask.FromResult<object?>(Results.NotFound()));
        var catalogue = new Sensei.PracticeLab.Catalogue(AppContext.BaseDirectory);
        g.MapPost("/deadline-policy/try", (PracticeAnswer input) => Results.Ok(DeadlineChain.Run(input.Source,false))).WithName("TryDeadlineChain");
        g.MapPost("/book-endpoint-policy/try", (PracticeAnswer input) => Results.Ok(BookEndpoint.Run(input.Source,false))).WithName("TryBookEndpoint");
        g.MapPost("/restore-orders-policy/try", (PracticeAnswer input) => Results.Ok(RestoreLedger.Run(input.Source,false))).WithName("TryRestoreLedger");
        g.MapPost("/git-index-policy/try", (PracticeAnswer input) => Results.Ok(ReleaseIndex.Run(input.Source,false))).WithName("TryReleaseIndex");
        g.MapPost("/docker-layers-policy/try", (PracticeAnswer input) => Results.Ok(LayerBuild.Run(input.Source,false))).WithName("TryLayerBuild");
        g.MapPost("/stream-frames-policy/try", (PracticeAnswer input) => Results.Ok(StreamDecoder.Run(input.Source,false))).WithName("TryStreamDecoder");
        g.MapPost("/fee-tests-policy/try", (PracticeAnswer input) => Results.Ok(BoundarySuite.Run(input.Source,false))).WithName("TryBoundarySuite");
        g.MapPost("/paging-contract-policy/try", (PracticeAnswer input) => Results.Ok(ApiContract.Run(input.Source,false))).WithName("TryApiContract");
        g.MapPost("/bulkhead-pool-policy/try", (PracticeAnswer input) => Results.Ok(WorkerQuota.Run(input.Source,false))).WithName("TryWorkerQuota");
        g.MapPost("/roster-access-policy/try", (PracticeAnswer input) => Results.Ok(RosterAccess.Run(input.Source,false))).WithName("TryRosterAccess");
        g.MapPost("/order-transitions-policy/try", (PracticeAnswer input) => Results.Ok(OrderMachine.Run(input.Source,false))).WithName("TryOrderMachine");
        g.MapPost("/safe-log-policy/try", (PracticeAnswer input) => Results.Ok(LogProjection.Run(input.Source,false))).WithName("TryLogProjection");
        g.MapPost("/service-match-policy/try", (PracticeAnswer input) => Results.Ok(ServiceMatch.Run(input.Source,false))).WithName("TryServiceMatch");
        g.MapPost("/topic-routing-policy/try", (PracticeAnswer input) => Results.Ok(TopicBinding.Run(input.Source,false))).WithName("TryTopicBinding");
        g.MapPost("/offset-cursor-policy/try", (PracticeAnswer input) => Results.Ok(OffsetCursor.Run(input.Source,false))).WithName("TryOffsetCursor");
        g.MapPost("/stampede-policy/try", (PracticeAnswer input) => Results.Ok(MissCoordination.Run(input.Source,false))).WithName("TryMissCoordination");
        g.MapPost("/cursor-feed-policy/try", (PracticeAnswer input) => Results.Ok(PageCursor.Run(input.Source,false))).WithName("TryPageCursor");
        g.MapPost("/tail-budget-policy/try", (PracticeAnswer input) => Results.Ok(TailBudget.Run(input.Source,false))).WithName("TryTailBudget");
        g.MapPost("/invoice-totals-policy/try", (PracticeAnswer input) => Results.Ok(InvoiceRows.Run(input.Source,false))).WithName("TryInvoiceRows");
        g.MapPost("/order-keys-policy/try", (PracticeAnswer input) => Results.Ok(OrderKeys.Run(input.Source,false))).WithName("TryOrderKeys");
        g.MapPost("/amount-rule-policy/try", (PracticeAnswer input) => Results.Ok(AmountConstraint.Run(input.Source,false))).WithName("TryAmountConstraint");
        g.MapPost("/row-revision-policy/try", (PracticeAnswer input) => Results.Ok(RowRevision.Run(input.Source,false))).WithName("TryRowRevision");
        g.MapPost("/sqlite-links-policy/try", (PracticeAnswer input) => Results.Ok(ForeignSwitch.Run(input.Source,false))).WithName("TryForeignSwitch");
        g.MapPost("/revenue-pipe-policy/try", (PracticeAnswer input) => Results.Ok(RevenuePipe.Run(input.Source,false))).WithName("TryRevenuePipe");
        g.MapPost("/ado-transfer-policy/try", (PracticeAnswer input) => Results.Ok(LocalTransaction.Run(input.Source,false))).WithName("TryLocalTransaction");
        g.MapPost("/ef-import-policy/try", (PracticeAnswer input) => Results.Ok(ScopedImport.Run(input.Source,false))).WithName("TryScopedImport");
        g.MapPost("/ef-preview-policy/try", (PracticeAnswer input) => Results.Ok(TrackedPreview.Run(input.Source,false))).WithName("TryTrackedPreview");
        g.MapPost("/money-round-policy/try", (PracticeAnswer input) => Results.Ok(InvoiceRounding.Run(input.Source,false))).WithName("TryInvoiceRounding");
        g.MapPost("/drain-channel-policy/try", (PracticeAnswer input) => Results.Ok(DrainChannel.Run(input.Source,false))).WithName("TryDrainChannel");
        g.MapPost("/asp-policy/try", (PracticeAnswer input) => Results.Ok(PipelineOrder.Run(input.Source,false))).WithName("TryPipelineOrder");
        g.MapPost("/rollout-policy/try", (PracticeAnswer input) => Results.Ok(RollingUpdate.Run(input.Source,false))).WithName("TryRollingUpdate");
        g.MapPost("/volume-policy/try", (PracticeAnswer input) => Results.Ok(RecreateVolume.Run(input.Source,false))).WithName("TryRecreateVolume");
        g.MapPost("/release-policy/try", (PracticeAnswer input) => Results.Ok(ReleaseRace.Run(input.Source,false))).WithName("TryReleaseRace");
        g.MapPost("/trace-policy/try", (PracticeAnswer input) => Results.Ok(CheckoutTrace.Run(input.Source,false))).WithName("TryCheckoutTrace");
        g.MapPost("/price-policy/try", (PracticeAnswer input) => Results.Ok(PriceCache.Run(input.Source,false))).WithName("TryPriceCache");
        g.MapPost("/ticket-policy/try", (PracticeAnswer input) => Results.Ok(TicketRace.Run(input.Source,false))).WithName("TryLastTicket");
        g.MapPost("/http-policy/try", (PracticeAnswer input) => Results.Ok(ReservationPolicy.Run(input.Source, false))).WithName("TryReservationPolicy");
        g.MapGet("/lab/assembly/mission", () => Results.Ok(Sensei.PracticeLab.AssemblyMission.Blueprint.Public())).WithName("GetAssemblyMission");
        g.MapPost("/lab/assembly/simulate", (Sensei.PracticeLab.RunInput input) => Sensei.PracticeLab.AssemblyMission.Check(input)).WithName("SimulateAssemblyMission");
        g.MapGet("/lab/mission", (string? id) => (id is null or "refund") && catalogue.TryGet(id, out var mission) ? Results.Ok(mission.Public()) : Results.NotFound()).WithName("GetPracticeLabMission");
        g.MapPost("/lab/simulate", (Sensei.PracticeLab.RunInput input) => {
            if (input.MissionId != "refund" || !catalogue.TryGet(input.MissionId, out var mission)) return Results.NotFound();
            if (input.Revision is not null && input.Revision != mission.Revision) return Results.Conflict();
            if (!Sensei.PracticeLab.Simulation.IsValid(input.Solution, mission)) return Results.Problem("Недопустимая схема или правило.", statusCode: 400);
            return Results.Ok(Sensei.PracticeLab.Simulation.Run(input.Solution!, mission.Seed, false, mission));
        }).WithName("RunPracticeLab");
        g.MapGet("/scenarios", async (string? locale, PracticeCodeExecutor runner, PracticeAuthoring service, CancellationToken ct) =>
            PracticeCatalogue.All(locale == "ru" ? "ru" : "en").Concat(await service.Published(locale == "ru" ? "ru" : "en", ct)).Select(d => Card(d, runner))).WithName("ListPracticeScenarios");
        g.MapGet("/scenarios/{key}", async (string key, string? locale, PracticeAuthoring service, CancellationToken ct) => { var d = await service.Find(key, locale == "ru" ? "ru" : "en", 0, ct); return new { d.Key, d.Title, d.Description, d.Article, d.Sources, d.MaterialKey, d.ConceptKey, requiresCompiler = RequiresCompiler(d), definitionHash = d.Hash, editorialState = d.Key.StartsWith("procedure-", StringComparison.Ordinal) ? "Published" : "Draft" }; }).WithName("GetPracticeScenarioMaterial");
        g.MapPost("/runs", async (HttpContext c, PracticeStart body, PracticeRuntime runtime) => Results.Ok(await runtime.Start(c.OwnerId(), body.Key, body.Locale, body.OperationId, c.RequestAborted))).WithName("StartPracticeScenario");
        var supportedAck = new[] { "en", "ru" }.Select(lang => PracticeCatalogue.Get("message-ack", lang).Hash).ToArray();
        g.MapGet("/runs", async (HttpContext c, SenseiDbContext db, PracticeRuntime runtime, CancellationToken ct) =>
        {
            var owner = c.OwnerId();
            await runtime.Personal(owner, ct);
            var runs = db.Set<PracticeRun>().AsNoTracking().Where(x => x.OwnerId == owner &&
                (x.CompletedAt != null || x.ScenarioKey != "message-ack" || supportedAck.Contains(x.DefinitionHash)));
            // Keep the index lightweight. Fetch answers and feedback only when opening a run.
            var index = runs.Select(x => new { x.Id, x.ScenarioKey, x.Locale, x.CompletedAt, x.CreatedAt, x.Version, x.Step,
                correct = db.Set<PracticeEvidence>().Where(e => e.RunId == x.Id).Select(e => (bool?)(e.Score == 1)).FirstOrDefault(),
                assisted = db.Set<PracticeEvidence>().Any(e => e.RunId == x.Id && e.Weight < 1) });
            var drafts = await index.Where(x => x.CompletedAt == null).OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
            var results = await index.Where(x => x.CompletedAt != null).OrderByDescending(x => x.CompletedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
            return drafts.Concat(results);
        }).WithName("ListPracticeRuns");
        g.MapDelete("/runs/{id:guid}", async (Guid id, HttpContext c, PracticeRuntime runtime) =>
        {
            await runtime.Discard(c.OwnerId(), id, HttpContract.RequireVersion(c.Request), c.RequestAborted);
            return Results.NoContent();
        }).WithName("DiscardPracticeDraft");
        g.MapGet("/runs/{id:guid}", async (Guid id, HttpContext c, PracticeRuntime runtime) => {
            var run = await runtime.Find(c.OwnerId(), id, c.RequestAborted);
            if (run.CompletedAt is null && run.ScenarioKey == "message-ack" && !supportedAck.Contains(run.DefinitionHash))
                return Results.Ok<object>(new { run.Id, run.ScenarioKey, superseded = true });
            return Results.Ok<object>(await runtime.Present(run, c.RequestAborted));
        }).WithName("GetPracticeRun");
        g.MapPost("/runs/{id:guid}/commands", async (Guid id, HttpContext c, PracticeCommand body, PracticeRuntime runtime) => Results.Ok(await runtime.Command(c.OwnerId(), id, HttpContract.RequireVersion(c.Request), body, c.RequestAborted))).WithName("ApplyPracticeCommand");
        g.MapPost("/runs/{id:guid}/code-preview", async (Guid id, HttpContext c, PracticeRuntime runtime) =>
        {
            var j = await runtime.Test(c.OwnerId(), id, HttpContract.RequireVersion(c.Request), c.RequestAborted, preview: true);
            return Results.Accepted($"/api/v1/practice/code-tests/{j.Id}", new { j.Id, j.State });
        }).WithName("PreviewPracticeCode");
        g.MapPost("/runs/{id:guid}/code-tests", async (Guid id, HttpContext c, PracticeRuntime runtime) => { var j = await runtime.Test(c.OwnerId(), id, HttpContract.RequireVersion(c.Request), c.RequestAborted); return Results.Accepted($"/api/v1/practice/code-tests/{j.Id}", new { j.Id, j.State }); }).WithName("RunPracticeCodeTests");
        g.MapGet("/code-tests/{id:guid}", async (Guid id, HttpContext c, SenseiDbContext db) => { var j = await db.Set<PracticeCodeJob>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == c.OwnerId(), c.RequestAborted) ?? throw new ResourceNotFoundException(); return Results.Ok(new { j.Id, j.State, j.Passed, j.Output, j.SourceHash, j.TestVersion }); }).WithName("GetPracticeCodeTests");
        g.MapDelete("/code-tests/{id:guid}", async (Guid id, HttpContext c, SenseiDbContext db, TransactionRunner tx) => await tx.RunAsync(async () => { var j = await db.Set<PracticeCodeJob>().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == c.OwnerId(), c.RequestAborted) ?? throw new ResourceNotFoundException(); if (j.State is "Running" or "Queued") { j.State = "Cancelled"; j.FinishedAt = DateTimeOffset.UtcNow; } return Results.NoContent(); }, c.RequestAborted)).WithName("CancelPracticeCodeTests");
    }
    public sealed record PracticeStart(Guid OperationId, string Key, string Locale);
}

