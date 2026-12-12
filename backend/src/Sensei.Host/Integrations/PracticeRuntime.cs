using Sensei.Modules.Evidence.Domain;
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
internal sealed class PracticeEvidenceMapping : IEntityTypeConfiguration<PracticeEvidence> { public void Configure(EntityTypeBuilder<PracticeEvidence> b) { PracticeMapping.Configure(b, "practice_evidence"); b.HasIndex(x => new { x.RunId, x.ConceptId }).IsUnique(); b.HasOne<PracticeRun>().WithMany().HasForeignKey(x => new { x.OwnerId, x.RunId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Cascade); b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict); } }
internal sealed class PracticeJobMapping : IEntityTypeConfiguration<PracticeCodeJob> { public void Configure(EntityTypeBuilder<PracticeCodeJob> b) { PracticeMapping.Configure(b, "practice_code_jobs"); b.HasIndex(x => x.State); b.HasOne<PracticeRun>().WithMany().HasForeignKey(x => new { x.OwnerId, x.RunId }).HasPrincipalKey(x => new { x.OwnerId, x.Id }).OnDelete(DeleteBehavior.Cascade); } }

public sealed record PracticeCommand(Guid OperationId, string Action, PracticeAnswer? Answer = null, string? Failure = null, string? Prediction = null);
public sealed record PracticeStepView(string Id, string Kind, string Phase, string Title, string Prompt, PracticeOption[] Options, PracticeStepState State);
public sealed record PracticeRunView(Guid Id, string ScenarioKey, int SchemaVersion, string DefinitionHash, string Title, string Locale, string Layout, int Step, int StepCount, int Version, bool Completed, PracticeStepView Current, DateTimeOffset CreatedAt);
public sealed class PracticeRuntime(SenseiDbContext db, TransactionRunner tx, TimeProvider clock, PracticeCodeExecutor executor)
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
    private static PracticeStepState State(PracticeRun run, ScenarioStep step) => States(run).GetValueOrDefault(step.Id) ?? new(new(Source: step.Kind == "code" ? PracticeCatalogue.Starter : null));
    public static PracticeRunView View(PracticeRun r)
    {
        var d = Definition(r); var s = d.Steps[r.Step];
        return new(r.Id, r.ScenarioKey, d.SchemaVersion, r.DefinitionHash, d.Title, r.Locale, d.Layout, r.Step, d.Steps.Length, r.Version, r.CompletedAt != null,
            new(s.Id, s.Kind, s.Phase, s.Title, s.Prompt, s.Options, State(r, s)), r.CreatedAt);
    }
    public async Task<PracticeRunView> Start(Guid owner, string key, string locale, Guid operation, CancellationToken ct) => await tx.RunAsync(async () =>
    {
        await Personal(owner, ct); if (locale is not ("ru" or "en") || operation == Guid.Empty) throw new ArgumentException("invalid_practice_start");
        await tx.LockAsync($"practice:{owner}", ct);
        var existing = await db.Set<PracticeRun>().SingleOrDefaultAsync(x => x.Id == operation, ct);
        if (existing != null) { if (existing.OwnerId != owner || existing.ScenarioKey != key || existing.Locale != locale) throw Error("operation_identity_conflict"); return View(existing); }
        var variant = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 2); var d = PracticeCatalogue.Get(key, locale, variant);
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
        var d = Definition(r); var step = d.Steps[r.Step]; var state = State(r, step); var states = States(r);
        if (state.Submitted && step.Phase == "transfer" && command.Action != "next") throw Error("transfer_already_graded");
        if (step.Phase == "transfer" && await db.Set<PracticeCodeJob>().AnyAsync(x => x.RunId == id && x.Step == r.Step, ct) && command.Action is not ("submit" or "next")) throw Error("transfer_submission_locked");
        switch (command.Action)
        {
            case "save":
                var answer = command.Answer ?? throw new ArgumentException("answer_required"); Validate(answer, step); state = state with { Answer = answer, Submitted = false, Correct = null, Feedback = null, Trace = null, Experiments = 0, ExperimentMask = 0 }; break;
            case "hint":
            case "reference":
                state = state with { Help = Math.Max(state.Help, command.Action == "hint" ? 1 : 2), Feedback = command.Action == "hint" ? step.Hint : step.Reference }; break;
            case "experiment":
                if (step.Kind != "graph" || step.Phase != "learning" || command.Failure is not ("before-write" or "after-write") || command.Prediction is not ("safe" or "loss" or "duplicate")) throw new ArgumentException("invalid_experiment");
                var simulation = PracticePolicy.Simulate(state.Answer, command.Failure);
                var actual = simulation.Safe ? "safe" : simulation.Trace.Contains("effect_duplicated") ? "duplicate" : "loss";
                state = state with { Trace = simulation.Trace, Experiments = state.Experiments + 1, ExperimentMask = state.ExperimentMask | (command.Failure == "before-write" ? 1 : 2), Feedback = command.Prediction == actual ? "prediction_matched" : "prediction_differed" }; break;
            case "submit":
                bool correct;
                if (step.Kind == "code")
                {
                    var job = await db.Set<PracticeCodeJob>().SingleOrDefaultAsync(x => x.Id == state.Answer.JobId && x.OwnerId == owner && x.RunId == id && x.Step == r.Step, ct) ?? throw Error("code_tests_required");
                    if (job.State != "Completed" || job.Passed == null) throw Error("code_tests_incomplete");
                    if (job.SourceHash != PracticePolicy.Hash(state.Answer.Source ?? "")) throw Error("code_test_source_changed"); correct = job.Passed.Value;
                }
                else if (step.Kind == "graph")
                { if (step.Phase == "learning" && state.ExperimentMask != 3) throw Error("experiments_required"); var simulationResult = PracticePolicy.Simulate(state.Answer, step.Failure ?? "after-write"); correct = simulationResult.Safe && PracticePolicy.Simulate(state.Answer, "before-write").Safe; state = state with { Trace = simulationResult.Trace }; }
                else correct = state.Answer.Choice == step.Expected;
                state = state with { Submitted = true, Correct = correct, Feedback = step.Reference };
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
        var view = View(r); db.Add(new PracticeCommandReceipt { Id = command.OperationId, OwnerId = owner, RunId = id, Digest = digest, ResponseJson = JsonSerializer.Serialize(view, Json) }); return view;
    }, ct);
    private static void Validate(PracticeAnswer a, ScenarioStep step)
    {
        static bool Edge(string edge) { var parts = edge.Split(':'); return parts.Length == 3 && parts[0] != parts[1] && parts.Take(2).All(x => x is "broker" or "consumer" or "database") && parts[2] is "deliver" or "write" or "ack"; }
        if (a.Source?.Length > 30000 || a.Edges?.Length > 6 || a.Edges?.Any(x => !Edge(x)) == true || a.Edges?.Distinct().Count() != a.Edges?.Length || a.Choice != null && !step.Options.Any(x => x.Id == a.Choice)) throw new ArgumentException("invalid_practice_answer");
    }
    public async Task<PracticeCodeJob> Test(Guid owner, Guid id, int version, CancellationToken ct) => await tx.RunAsync(async () =>
    {
        if (!executor.Enabled) throw Error("runner_unavailable", 503);
        await tx.LockAsync($"practice:{owner}", ct); var r = await Find(owner, id, ct); VersionPrecondition.RequireCurrent(r.Version, version);
        var step = Definition(r).Steps[r.Step]; var state = State(r, step);
        if (step.Kind != "code" || state.Submitted && step.Phase == "transfer" || r.CompletedAt != null) throw Error("code_tests_unavailable");
        if (step.Phase == "transfer" && await db.Set<PracticeCodeJob>().AnyAsync(x => x.RunId == id && x.Step == r.Step && (x.Passed != null || x.State == "Queued" || x.State == "Running"), ct)) throw Error("transfer_already_submitted");
        if (await db.Set<PracticeCodeJob>().AnyAsync(x => x.OwnerId == owner && (x.State == "Queued" || x.State == "Running"), ct)) throw Error("code_test_already_running");
        var source = state.Answer.Source ?? ""; if (source.Length is < 1 or > 30000) throw new ArgumentException("invalid_source");
        var job = new PracticeCodeJob { OwnerId = owner, RunId = id, Step = r.Step, Source = source, SourceHash = PracticePolicy.Hash(source), CreatedAt = clock.GetUtcNow() }; db.Add(job);
        var states = States(r); states[step.Id] = state with { Answer = state.Answer with { JobId = job.Id } }; r.StateJson = JsonSerializer.Serialize(states, Json); r.Version++; return job;
    }, ct);
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/practice").RequireAuthorization().WithTags("Practice scenarios");
        if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing") && !app.Configuration.GetValue<bool>("Practice:PreviewEnabled"))
            g.AddEndpointFilter((_, _) => ValueTask.FromResult<object?>(Results.NotFound()));
        g.MapGet("/scenarios", (string? locale, PracticeCodeExecutor runner) => PracticeCatalogue.All(locale == "ru" ? "ru" : "en").Select(d => new { d.Key, d.SchemaVersion, d.Revision, d.Title, d.Description, d.Layout, d.MaterialKey, codeAvailable = runner.Enabled })).WithName("ListPracticeScenarios");
        g.MapGet("/scenarios/{key}", (string key, string? locale) => { var d = PracticeCatalogue.Get(key, locale == "ru" ? "ru" : "en"); return new { d.Key, d.Title, d.Description, d.Article, d.Sources, d.MaterialKey, definitionHash = d.Hash, editorialState = "Draft" }; }).WithName("GetPracticeScenarioMaterial");
        g.MapPost("/runs", async (HttpContext c, PracticeStart body, PracticeRuntime runtime) => Results.Ok(await runtime.Start(c.OwnerId(), body.Key, body.Locale, body.OperationId, c.RequestAborted))).WithName("StartPracticeScenario");
        g.MapGet("/runs", async (HttpContext c, SenseiDbContext db) => await db.Set<PracticeRun>()
            .AsNoTracking().Where(x => x.OwnerId == c.OwnerId())
            .OrderBy(x => x.CompletedAt != null).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(20).Select(x => new { x.Id, x.ScenarioKey, x.Locale, x.CompletedAt, x.CreatedAt })
            .ToArrayAsync(c.RequestAborted)).WithName("ListPracticeRuns");
        g.MapGet("/runs/{id:guid}", async (Guid id, HttpContext c, PracticeRuntime runtime) => Results.Ok(View(await runtime.Find(c.OwnerId(), id, c.RequestAborted)))).WithName("GetPracticeRun");
        g.MapPost("/runs/{id:guid}/commands", async (Guid id, HttpContext c, PracticeCommand body, PracticeRuntime runtime) => Results.Ok(await runtime.Command(c.OwnerId(), id, HttpContract.RequireVersion(c.Request), body, c.RequestAborted))).WithName("ApplyPracticeCommand");
        g.MapPost("/runs/{id:guid}/code-tests", async (Guid id, HttpContext c, PracticeRuntime runtime) => { var j = await runtime.Test(c.OwnerId(), id, HttpContract.RequireVersion(c.Request), c.RequestAborted); return Results.Accepted($"/api/v1/practice/code-tests/{j.Id}", new { j.Id, j.State }); }).WithName("RunPracticeCodeTests");
        g.MapGet("/code-tests/{id:guid}", async (Guid id, HttpContext c, SenseiDbContext db) => { var j = await db.Set<PracticeCodeJob>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == c.OwnerId(), c.RequestAborted) ?? throw new ResourceNotFoundException(); return Results.Ok(new { j.Id, j.State, j.Passed, j.Output, j.SourceHash, j.TestVersion }); }).WithName("GetPracticeCodeTests");
        g.MapDelete("/code-tests/{id:guid}", async (Guid id, HttpContext c, SenseiDbContext db, TransactionRunner tx) => await tx.RunAsync(async () => { var j = await db.Set<PracticeCodeJob>().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == c.OwnerId(), c.RequestAborted) ?? throw new ResourceNotFoundException(); if (j.State is "Running" or "Queued") { j.State = "Cancelled"; j.FinishedAt = DateTimeOffset.UtcNow; } return Results.NoContent(); }, c.RequestAborted)).WithName("CancelPracticeCodeTests");
    }
    public sealed record PracticeStart(Guid OperationId, string Key, string Locale);
}

