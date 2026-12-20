using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Administration;

public sealed record ChapterTarget(string CourseKey, string ChapterKey, string ConceptKey);
public sealed record PracticeCopy(string Ru, string En)
{
    internal string In(string locale) => locale == "ru" ? Ru : En;
}
public sealed record ProcedureAction(PracticeCopy Label, int? Requires, PracticeCopy Consequence);
public sealed record ProcedureInput(ChapterTarget Target, PracticeCopy Title, PracticeCopy Situation,
    PracticeCopy Task, ProcedureAction[] Actions, PracticeCopy Explanation);
internal sealed record ProcedureRule(string Action, string Requires, string Consequence);
internal sealed record PracticeResource(Guid Id, ProcedureInput Input, int Revision, bool HasDraft, string VersionToken, ProcedureInput? Published);

public sealed class PracticeAuthoring(SenseiDbContext db, ITransactionRunner tx, IStaffAudit audit)
{
    private static readonly JsonSerializerOptions Json = PracticePolicy.Json;
    private static readonly HashSet<ChapterTarget> Chapters = Load();
    private static HashSet<ChapterTarget> Load()
    {
        using var stream = typeof(PracticeAuthoring).Assembly.GetManifestResourceStream("PracticeChapters.json")!;
        return JsonSerializer.Deserialize<HashSet<ChapterTarget>>(stream, Json)!;
    }

    private static PracticeResource Resource(PracticePublication row) =>
        new(row.Id, JsonSerializer.Deserialize<ProcedureInput>(row.DraftJson, Json)!, row.Revision, row.HasDraft, HttpContract.VersionToken(row.Version),
            row.PublishedJson is null ? null : JsonSerializer.Deserialize<ProcedureInput>(row.PublishedJson, Json));

    internal static ChapterTarget? Placement(string concept) => Chapters.FirstOrDefault(x => x.ConceptKey == concept);

    private static bool SameTitle(ProcedureInput a, ProcedureInput b) =>
        a.Target.ChapterKey == b.Target.ChapterKey &&
        (a.Title.En.Trim().Equals(b.Title.En.Trim(), StringComparison.OrdinalIgnoreCase) ||
         a.Title.Ru.Trim().Equals(b.Title.Ru.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool Valid(ProcedureInput input)
    {
        static bool Text(PracticeCopy? text, int max) => text != null &&
            new[]{text.En, text.Ru}.All(s => !string.IsNullOrWhiteSpace(s) && s.Length <= max && !s.Any(char.IsControl));
        if (!Chapters.Contains(input.Target) || !Text(input.Title,120) || !Text(input.Situation,600)
            || !Text(input.Task,500) || !Text(input.Explanation,800) || input.Actions is not { Length: >= 3 and <= 8 } a
            || a.Any(x => x == null || !Text(x.Label,150) || x.Requires != null && !Text(x.Consequence,300)
                || x.Requires == null && x.Consequence != new PracticeCopy("", ""))) return false;
        foreach (var locale in new[]{"ru","en"})
            if (a.Select(x => x.Label.In(locale).Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != a.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            var visited = new HashSet<int>();
            for (int? n = i; n is int k; n = a[k].Requires)
                if (k < 0 || k >= a.Length || !visited.Add(k)) return false;
        }
        // The initial arrangement must actually be broken.
        return a.Where((x,i) => x.Requires > i).Any();
    }

    private async Task<HashSet<string>> Active(CancellationToken ct) =>
        (await db.Set<Concept>().Where(x => x.IsActive).Select(x => x.Key).ToListAsync(ct)).ToHashSet();
    private static bool Available(ChapterTarget t, HashSet<string> active) =>
        active.Contains(t.CourseKey) && active.Contains(t.ChapterKey) && active.Contains(t.ConceptKey);

    private Task<PracticeResource> Save(Guid? id, int? expected, ProcedureInput? input, CancellationToken ct) =>
        tx.RunAsync(async () =>
        {
            await tx.LockAsync("learning:curated-catalogue", ct);
            var row = id is Guid key ? await db.Set<PracticePublication>().SingleOrDefaultAsync(x => x.Id == key, ct)
                ?? throw new ResourceNotFoundException() : new PracticePublication { Id = Guid.NewGuid() };
            if (id == null) db.Add(row);
            else VersionPrecondition.RequireCurrent(row.Version, expected!.Value);
            var publish = input is null;
            if (publish && !row.HasDraft) throw new ConcurrencyConflictException("Already published.");
            var value = input ?? Resource(row).Input;
            if (!Valid(value) || !Available(value.Target, await Active(ct))) throw new ArgumentException("invalid_procedure");
            var otherTitles = await Rows().Where(x => x.Id != row.Id)
                .Select(x => new { x.DraftJson, x.PublishedJson }).ToArrayAsync(ct);
            if (otherTitles.Any(x => SameTitle(value, JsonSerializer.Deserialize<ProcedureInput>(x.DraftJson, Json)!) ||
                x.PublishedJson != null && SameTitle(value, JsonSerializer.Deserialize<ProcedureInput>(x.PublishedJson, Json)!)))
                throw new ApiContractException("duplicate_practice_title", 409, "duplicate_practice_title", "Exercise title already used in this chapter.");
            if (publish)
            {
                row.PublishedJson = row.DraftJson;
                row.Revision++;
            }
            else row.DraftJson = JsonSerializer.Serialize(value, Json);
            row.HasDraft = !publish;
            row.Version++;
            await audit.Record(publish ? "PracticePublished" : "PracticeDraftSaved", "Practice", row.Id, value.Title.En, value.Target.ConceptKey, ct);
            return Resource(row);
        }, ct);

    internal static void Map(RouteGroupBuilder admin)
    {
        var g = admin.MapGroup("/practice");
        g.MapGet("", async (PracticeAuthoring service, CancellationToken ct) =>
        {
            var active = await service.Active(ct);
            var rows = await service.Rows().OrderBy(x => x.Id).ToArrayAsync(ct);
            return Results.Ok(new { targets = Chapters.Where(x => Available(x, active)), entries = rows.Select(Resource) });
        }).WithName("AdminPracticeCatalogue");
        g.MapPost("", async (ProcedureInput body, PracticeAuthoring service, CancellationToken ct) =>
            Results.Ok(await service.Save(null, null, body, ct))).WithName("CreatePracticeProcedure");
        g.MapPut("/{id:guid}", async (Guid id, ProcedureInput body, HttpContext c, PracticeAuthoring service, CancellationToken ct) =>
            Results.Ok(await service.Save(id, HttpContract.RequireVersion(c.Request), body, ct))).WithName("EditPracticeProcedure");
        g.MapPost("/{id:guid}/publish", async (Guid id, HttpContext c, PracticeAuthoring service, CancellationToken ct) =>
            Results.Ok(await service.Save(id, HttpContract.RequireVersion(c.Request), null, ct))).WithName("PublishPracticeProcedure");
    }

    private IQueryable<PracticePublication> Rows() => db.Set<PracticePublication>().AsNoTracking();

    internal async Task<PracticeDefinition[]> Published(string locale, CancellationToken ct)
    {
        try { return await ReadPublished(locale, ct, null); }
        catch (Npgsql.PostgresException e) when (e.SqlState == Npgsql.PostgresErrorCodes.UndefinedTable &&
            e.MessageText.Contains("practice_publications", StringComparison.Ordinal))
        {
            // During a rolling upgrade the built-in catalogue remains usable.
            return [];
        }
    }

    private async Task<PracticeDefinition[]> ReadPublished(string locale, CancellationToken ct, Guid? id)
    {
        var rows = await Rows().Where(x => x.PublishedJson != null && (id == null || x.Id == id))
            .OrderBy(x => x.Id).Select(x => new { x.Id, x.PublishedJson, x.Revision }).ToListAsync(ct);
        if (rows.Count == 0) return [];
        var active = await Active(ct);
        return rows.Select(row =>
        {
            var input = JsonSerializer.Deserialize<ProcedureInput>(row.PublishedJson!, Json)!;
            var options = input.Actions.Select((a,i) => new PracticeOption($"a{i}", a.Label.In(locale))).ToArray();
            var rules = input.Actions.Select((a,i) => a.Requires is int j
                ? new ProcedureRule(options[i].Id, options[j].Id, a.Consequence.In(locale)) : null).OfType<ProcedureRule>().ToArray();
            if (!Available(input.Target, active)) return null;
            return new PracticeDefinition($"procedure-{row.Id:N}", 2, $"procedure-{row.Revision}", input.Target.ConceptKey,
                input.Title.In(locale), input.Situation.In(locale), "laboratory", null, [], [],
                [new ScenarioStep("sequence", "procedure", "transfer", input.Situation.In(locale), input.Task.In(locale),
                    options, JsonSerializer.Serialize(rules, Json), input.Situation.In(locale), input.Explanation.In(locale))]);
        }).OfType<PracticeDefinition>().ToArray();
    }

    internal async Task<PracticeDefinition> Find(string key, string locale, int variant, CancellationToken ct)
    {
        if (!key.StartsWith("procedure-", StringComparison.Ordinal)) return PracticeCatalogue.Get(key, locale, variant);
        if (Guid.TryParseExact(key[10..], "N", out var id) && (await ReadPublished(locale, ct, id)).SingleOrDefault() is { } d && d.Key == key) return d;
        throw new ResourceNotFoundException();
    }

    internal static string? Check(ScenarioStep step, string? source)
    {
        var order = source?.Split(',') ?? [];
        if (order.Length != step.Options.Length || !order.ToHashSet().SetEquals(step.Options.Select(x => x.Id)))
            throw new ArgumentException("invalid_procedure_order");
        var rules = JsonSerializer.Deserialize<ProcedureRule[]>(step.Expected, Json)!;
        var seen = new HashSet<string>();
        foreach (var id in order)
        {
            var rule = rules.SingleOrDefault(r => r.Action == id);
            if (rule != null && !seen.Contains(rule.Requires))
                return step.Options.Single(x => x.Id == id).Text + ": " + rule.Consequence;
            seen.Add(id);
        }
        return null;
    }
}
