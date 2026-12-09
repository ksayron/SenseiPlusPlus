using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.Authentication;
using Sensei.Host.ExternalContext;
using Microsoft.AspNetCore.DataProtection;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.Reports;

public sealed class WorkReport
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid RepositoryId { get; set; }
    public Guid AuthorId { get; set; }
    public string AuthorName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Model { get; set; } = "";
    public string Mode { get; set; } = "Quiz";
    public bool Assisted { get; set; }
    public bool AnswerAware { get; set; }
    public int CheckRevision { get; set; }
    public string Fingerprint { get; set; } = "";
    public string Digest { get; set; } = "";
    // Approved final projection only; never the questionnaire or local review history.
    public string? ExternalContext { get; set; }
    public bool ContextWarningAccepted { get; set; }
    public string? Review { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
    public DateTimeOffset? SendingConfirmedAt { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public DateTimeOffset DetailsExpireAt { get; set; }
}
public sealed class WorkReportDetails
{
    public Guid ReportId { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public string Payload { get; set; } = "[]";
}
internal sealed class WorkReportMapping : IEntityTypeConfiguration<WorkReport>
{
    public void Configure(EntityTypeBuilder<WorkReport> b)
    {
        b.ToTable("work_reports", "organizations"); b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.OrganizationId, x.ProjectId, x.SubmittedAt, x.Id });
        b.Property(x => x.Title).HasMaxLength(240); b.Property(x => x.Summary).HasMaxLength(2000);
        b.Property(x => x.AuthorName).HasMaxLength(240); b.Property(x => x.Model).HasMaxLength(200);
        b.Property(x => x.Mode).HasMaxLength(20).HasDefaultValue("Quiz");
        b.Property(x => x.Digest).HasMaxLength(64); b.Property(x => x.Fingerprint).HasMaxLength(64);
        b.Property(x => x.Review).HasColumnType("jsonb");
        // Author/repository lifecycle must not cascade-delete the retained report.
    }
}
internal sealed class WorkReportDetailsMapping : IEntityTypeConfiguration<WorkReportDetails>
{
    public void Configure(EntityTypeBuilder<WorkReportDetails> b)
    {
        b.ToTable("work_report_details", "organizations"); b.HasKey(x => x.ReportId);
        b.HasIndex(x => x.ExpiresAt); b.Property(x => x.Payload).HasColumnType("jsonb");
        b.HasOne<WorkReport>().WithOne().HasForeignKey<WorkReportDetails>(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WorkReportService(SenseiDbContext db, TransactionRunner tx, IOrganizationService organizations, TimeProvider clock, ExternalContextService context, IDataProtectionProvider protection)
{
    private IDataProtector ContextProtector(Guid company) => protection.CreateProtector("Sensei.WorkReportContext.v1", company.ToString());
    private ExternalContextSnapshot? Snapshot(WorkReport row) => row.ExternalContext is null ? null :
        JsonSerializer.Deserialize<ExternalContextSnapshot>(ContextProtector(row.OrganizationId).Unprotect(row.ExternalContext), ReportCardContract.Json);
    private async Task<string> ContextAccess(Guid actor, WorkReport row, CancellationToken ct)
    {
        try
        {
            var snapshot = Snapshot(row);
            if (snapshot is null) return "Allowed";
            var access = await context.Check(actor, row.OrganizationId, snapshot, ct);
            return access.Accessible ? "Allowed" : access.Sources.Any(x => x.State == "Denied") ? "Denied" :
                access.Sources.Any(x => x.State == "ConnectionRequired") ? "ConnectionRequired" : "Unavailable";
        }
        catch (System.Security.Cryptography.CryptographicException) { return "Unavailable"; }
    }
    private static object ContextUnavailable(WorkReport row, string access) => row.Mode == "HOTFIX"
        ? (object)new { row.Id, Title = "", Summary = "", row.Mode, ContextAccess = access } : new { row.Id, Title = "", Summary = "", ContextAccess = access };
    private async Task<ProjectRole> Role(Guid actor, Guid company, Guid project, CancellationToken ct)
    {
        var view = await organizations.Project(actor, company, project, ct);
        return view.Role ?? throw new ResourceNotFoundException();
    }
    public Task<WorkReportReceipt> Submit(Guid actor, WorkReportSubmission input, CancellationToken ct, DateTimeOffset? sendingConfirmedAt = null) => tx.RunAsync(async () =>
    {
        ReportCardContract.Validate(input);
        if (input.CompletedAt > clock.GetUtcNow().AddMinutes(5) || sendingConfirmedAt > clock.GetUtcNow().AddMinutes(5) ||
            sendingConfirmedAt is { } confirmed && input.CompletedAt != default && confirmed < input.CompletedAt)
            throw new ArgumentException("invalid_report_time");
        await tx.LockAsync($"organization:{input.OrganizationId}", ct);
        await organizations.Repository(actor, input.OrganizationId, input.ProjectId, input.RepositoryId, ct);
        var digest = ReportCardContract.Digest(input);
        var old = await db.Set<WorkReport>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.Id, ct);
        if (old is not null)
        {
            if (old.AuthorId != actor || old.OrganizationId != input.OrganizationId) throw new ResourceNotFoundException();
            if (old.Digest != digest) throw new ApiContractException("work_report_conflict", 409, "Report already submitted", "The report ID is bound to its original contents.");
            return Receipt(old);
        }
        if (input.ExternalContext is { } sourceSnapshot)
        {
            context.Verify(sourceSnapshot, actor, input.OrganizationId, input.ProjectId, input.RepositoryId);
            var freshness = await context.Check(actor, input.OrganizationId, sourceSnapshot, ct);
            if (!freshness.Accessible) throw new ApiContractException("external_context_access_unavailable", 409, "Source access unavailable", "Reconnect the source provider and check access before sending.");
            if (freshness.Changed && input.ContextWarningAccepted != true) throw new ApiContractException("external_context_changed", 409, "Source requirements changed", "Preview the source warning and explicitly confirm sending the older snapshot.");
        }
        var name = await db.Set<UserAccount>().Where(x => x.Id == actor).Select(x => x.DisplayName).SingleAsync(ct);
        // PostgreSQL stores microseconds. The first receipt must equal a replay read from storage.
        var instant = clock.GetUtcNow();
        var now = new DateTimeOffset(instant.UtcTicks - instant.UtcTicks % 10, TimeSpan.Zero);
        var row = new WorkReport { Id = input.Id, OrganizationId = input.OrganizationId, ProjectId = input.ProjectId,
            RepositoryId = input.RepositoryId, AuthorId = actor, AuthorName = name, Title = input.Presentation.Title,
            Summary = input.Presentation.Summary, Model = input.Model, Assisted = input.Assisted, AnswerAware = input.AnswerAware,
            CheckRevision = input.CheckRevision, Fingerprint = input.Fingerprint, Digest = digest,
            CompletedAt = input.CompletedAt, SendingConfirmedAt = sendingConfirmedAt, SubmittedAt = now, DetailsExpireAt = now.AddMonths(1), Mode = input.Mode ?? "Quiz",
            ExternalContext = input.ExternalContext is null ? null : ContextProtector(input.OrganizationId).Protect(JsonSerializer.Serialize(input.ExternalContext, ReportCardContract.Json)),
            ContextWarningAccepted = input.ContextWarningAccepted == true,
            Review = input.Review is null ? null : JsonSerializer.Serialize(input.Review, ReportCardContract.Json) };
        db.Add(row); db.Add(new WorkReportDetails { ReportId = row.Id, ExpiresAt = row.DetailsExpireAt,
            Payload = JsonSerializer.Serialize(input.Questions, ReportCardContract.Json) });
        return Receipt(row);
    }, ct);
    private static WorkReportReceipt Receipt(WorkReport row) => new(row.Id, row.Digest,
        $"/work?project={row.ProjectId}&report={row.Id}", row.SubmittedAt, row.DetailsExpireAt);
    private static object Safe(WorkReport row) => row.Mode == "HOTFIX"
        ? (object)new { row.Id, row.Title, row.Summary, row.Mode } : new { row.Id, row.Title, row.Summary };
    public Task<object> List(Guid actor, Guid company, Guid project, int? limit, string? cursor, CancellationToken ct) => tx.RunAsync<object>(async () =>
    {
        await tx.LockAsync($"organization:{company}", ct);
        var role = await Role(actor, company, project, ct);
        var query = db.Set<WorkReport>().AsNoTracking().Where(x => x.OrganizationId == company && x.ProjectId == project);
        if (role != ProjectRole.Observer)
        {
            var allowed = (await organizations.Repositories(actor, company, project, ct)).Select(x => x.Id).ToArray();
            query = query.Where(x => allowed.Contains(x.RepositoryId) && (role == ProjectRole.Lead || x.AuthorId == actor));
        }
        var endpoint = $"work-reports:{company}:{project}:{actor}:{role}";
        var size = HttpContract.PageLimit(limit);
        if (cursor is not null)
        {
            var anchor = HttpContract.PageAnchor(cursor, endpoint);
            // v1 cursors are valid only while the exact anchor is still visible to this actor.
            var stamp = await query.Where(x => x.Id == anchor.Id).Select(x => (DateTimeOffset?)x.SubmittedAt).SingleOrDefaultAsync(ct);
            if (stamp is not { } time || time.ToString("O") != anchor.SortValue) throw HttpContract.InvalidCursor();
            query = query.Where(x => x.SubmittedAt < time || (x.SubmittedAt == time && x.Id.CompareTo(anchor.Id) > 0));
        }
        var rows = await query.OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.Id).Take(size + 1).ToArrayAsync(ct);
        var page = HttpContract.Page(rows, size, null, endpoint, x => x.SubmittedAt.ToString("O"), x => x.Id);
        var items = new List<object>();
        foreach (var row in page.Items)
        {
            var access = await ContextAccess(actor, row, ct);
            items.Add(access == "Allowed" ? Safe(row) : ContextUnavailable(row, access));
        }
        return new { items, page.NextCursor };
    }, ct);
    public Task<object> Detail(Guid actor, Guid company, Guid project, Guid id, CancellationToken ct) => tx.RunAsync<object>(async () =>
    {
        await tx.LockAsync($"organization:{company}", ct);
        var role = await Role(actor, company, project, ct);
        var row = await db.Set<WorkReport>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OrganizationId == company && x.ProjectId == project, ct)
            ?? throw new ResourceNotFoundException();
        if (role != ProjectRole.Observer)
        {
            if (role != ProjectRole.Lead && row.AuthorId != actor) throw new ResourceNotFoundException();
            await organizations.Repository(actor, company, project, row.RepositoryId, ct);
        }
        var contextAccess = await ContextAccess(actor, row, ct);
        if (contextAccess != "Allowed") return ContextUnavailable(row, contextAccess);
        if (role == ProjectRole.Observer) return Safe(row);
        var expired = row.DetailsExpireAt <= clock.GetUtcNow();
        var details = expired ? null : await db.Set<WorkReportDetails>().AsNoTracking().SingleOrDefaultAsync(x => x.ReportId == row.Id, ct);
        var authorActive = await db.Set<UserAccount>().AnyAsync(x => x.Id == row.AuthorId && x.AccountType == AccountType.Work && x.OrganizationId == company, ct)
            && !await db.Set<Sensei.Host.AccountLinks.WorkOffboarding>().AnyAsync(x => x.OwnerId == row.AuthorId, ct);
        FinalReportQuestion[]? questions = null;
        var review = row.Review is null ? null : JsonSerializer.Deserialize<FinalReportReview>(row.Review, ReportCardContract.Json);
        if (details is not null)
        {
            using var document = JsonDocument.Parse(details.Payload);
            if (document.RootElement.ValueKind == JsonValueKind.Array) questions = document.RootElement.Deserialize<FinalReportQuestion[]>(ReportCardContract.Json);
            else
            {
                questions = document.RootElement.GetProperty("questions").Deserialize<FinalReportQuestion[]>(ReportCardContract.Json);
            }
        }
        return new { row.Id, row.Title, row.Summary, row.Mode, row.OrganizationId, row.ProjectId, row.RepositoryId,
            row.CheckRevision, row.Fingerprint, row.AuthorName, AuthorActive = authorActive, row.SubmittedAt, row.SendingConfirmedAt,
            CompletedAt = row.Mode == "HOTFIX" ? (DateTimeOffset?)null : row.CompletedAt, row.DetailsExpireAt, DetailsExpired = expired,
            Model = row.Mode == "HOTFIX" ? null : row.Model, row.Assisted, row.AnswerAware,
            ExternalContext = Snapshot(row) is { } snapshot ? snapshot with { Proof = null } : null, row.ContextWarningAccepted,
            Source = row.Mode == "HOTFIX" ? "UncheckedHotfix" : row.Mode == "Reviewed" ? "AgentReportedReview" : "AgentReportedQuiz", questions, review };
    }, ct);
    public Task<int> Cleanup(CancellationToken ct) => db.Set<WorkReportDetails>().Where(x => x.ExpiresAt <= clock.GetUtcNow()).ExecuteDeleteAsync(ct);
}

public sealed class WorkReportCleanup(IServiceScopeFactory scopes, ILogger<WorkReportCleanup> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try { await using var scope = scopes.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<WorkReportService>().Cleanup(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception) { log.LogWarning("Work report detail cleanup failed; the next scheduled run will retry."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
public static class WorkReportEndpoints
{
    public static IServiceCollection AddWorkReports(this IServiceCollection services) => services.AddScoped<WorkReportService>().AddHostedService<WorkReportCleanup>();
    public static void MapWorkReports(this WebApplication app)
    {
        app.MapPost("/api/v1/agent/work/reports", async (WorkReportSubmission input, HttpContext c, WorkReportService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            DateTimeOffset? confirmedAt = null;
            if (c.Request.Headers.TryGetValue("X-Sensei-Sending-Confirmed-At", out var header))
            {
                if (header.Count != 1 || !DateTimeOffset.TryParseExact(header[0], "O", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var parsed)) throw new ArgumentException("invalid_report_time");
                confirmedAt = parsed.ToUniversalTime();
            }
            return Results.Ok(await service.Submit(c.OwnerId(), input, ct, confirmedAt));
        })
            .RequireAuthorization(AgentOAuth.WorkReportPolicy).WithMetadata(new AgentBearerEndpoint(), new WorkAccountEndpoint()).WithName("SubmitWorkReport");
        var group = app.MapGroup("/api/v1/organizations/{company:guid}/projects/{project:guid}/reports")
            .RequireAuthorization().WithMetadata(new WorkAccountEndpoint());
        group.MapGet("", async (Guid company, Guid project, int? limit, string? cursor, HttpContext c, WorkReportService service, CancellationToken ct) =>
        { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(await service.List(c.OwnerId(), company, project, limit, cursor, ct)); }).WithName("ListWorkReports");
        group.MapGet("/{id:guid}", async (Guid company, Guid project, Guid id, HttpContext c, WorkReportService service, CancellationToken ct) =>
        { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(await service.Detail(c.OwnerId(), company, project, id, ct)); }).WithName("GetWorkReport");
    }
}
