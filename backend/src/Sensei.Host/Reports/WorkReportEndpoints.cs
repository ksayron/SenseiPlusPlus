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
        if (input.Review is { RulesRevision: > 0 } review)
        {
            var settings = await db.Set<ProjectReviewRulesRevision>().AsNoTracking()
                .Where(r => r.OrganizationId == input.OrganizationId && r.ProjectId == input.ProjectId && r.Revision == review.RulesRevision)
                .Select(r => r.SettingsJson).SingleOrDefaultAsync(ct);
            var policy = settings is null ? null : JsonSerializer.Deserialize<ReviewRulesSettings>(settings)?.Verification;
            if ((policy is not null) != (input.Verification is not null)) throw new ArgumentException("invalid_verification_policy");
            policy?.Validate();
        }
        else if (input.Verification is not null) throw new ArgumentException("invalid_verification_policy");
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
            Payload = input.Verification is not null ? JsonSerializer.Serialize(new { input.Questions, input.FileChanges, input.Verification }, ReportCardContract.Json)
                : input.FileChanges is null ? JsonSerializer.Serialize(input.Questions, ReportCardContract.Json)
                : JsonSerializer.Serialize(new { input.Questions, input.FileChanges }, ReportCardContract.Json) });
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
    public sealed record RelatedReport(Guid Id, string Title, string Mode);

    // Inspect a bounded window only on demand. Never expose observer-only or denied summaries,
    // and never hold the organization lock while checking a snapshot against external providers.
    public async Task<RelatedReport[]> RecentForIssue(Guid actor, Guid company, Guid project, Guid instance,
        long repository, long iid, CancellationToken stopped)
    {
        if (repository <= 0 || iid <= 0) throw new ArgumentException("invalid_issue_ref");
        var reference = new ExternalResourceRef("gitlab", instance, repository.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "issue", iid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopped);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        var ct = deadline.Token;
        try
        {
            var role = await Role(actor, company, project, ct);
            if (role is not (ProjectRole.Lead or ProjectRole.Developer)) throw new ResourceNotFoundException();
            var allowed = (await organizations.Repositories(actor, company, project, ct)).Select(r => r.Id).ToArray();
            var candidates = await db.Set<WorkReport>().AsNoTracking().Where(row => row.OrganizationId == company &&
                row.ProjectId == project && allowed.Contains(row.RepositoryId) && (role == ProjectRole.Lead || row.AuthorId == actor) &&
                row.ExternalContext != null).OrderByDescending(row => row.SubmittedAt).ThenBy(row => row.Id)
                .Take(20).Select(row => new WorkReport { OrganizationId = row.OrganizationId, Id = row.Id, RepositoryId = row.RepositoryId,
                    Title = row.Title, Mode = row.Mode, ExternalContext = row.ExternalContext }).ToArrayAsync(ct);
            var visible = new List<WorkReport>();
            foreach (var row in candidates)
            {
                ExternalContextSnapshot? source;
                try { source = Snapshot(row); }
                catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException) { continue; }
                if (source is null || !source.Sources.Any(s => s.Reference == reference)) continue;
                if ((await context.Check(actor, company, source, ct)).Accessible) visible.Add(row);
                if (visible.Count == 3) break;
            }
            if (visible.Count == 0) return [];
            if (await Role(actor, company, project, ct) != role) throw new ResourceNotFoundException();
            var current = (await organizations.Repositories(actor, company, project, ct)).Where(r => r.PermissionExpiresAt > clock.GetUtcNow())
                .Select(r => r.Id).ToHashSet();
            return visible.Where(row => current.Contains(row.RepositoryId)).Select(row => new RelatedReport(row.Id, row.Title, row.Mode)).ToArray();
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !stopped.IsCancellationRequested)
        {
            throw new ApiContractException("related_reports_unavailable", 503, "Report access could not be checked", "Try again.");
        }
    }

    public sealed record MyReportItem(Guid Id, string Title, string Mode, DateTimeOffset SubmittedAt, Guid ProjectId, string ProjectName, string RepositoryName);

    public async Task<PageEnvelope<MyReportItem>> Mine(Guid actor, int? limit, string? cursor, CancellationToken stopped)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopped);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        var ct = deadline.Token;
        try { return await MineWithinDeadline(actor, limit, cursor, ct); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !stopped.IsCancellationRequested)
        {
            throw MineUnavailable();
        }
    }

    private static ApiContractException MineUnavailable() => new("my_reports_check_unavailable", 503,
        "Report access could not be checked", "Try again to check report access.");

    private async Task<PageEnvelope<MyReportItem>> MineWithinDeadline(Guid actor, int? limit, string? cursor, CancellationToken ct)
    {
        var company = (await organizations.Current(actor, ct)).Id;
        return await tx.RunAsync(async () =>
        {
            await tx.LockAsync($"organization:{company}", ct);
            if ((await organizations.Current(actor, ct)).Id != company) throw new ResourceNotFoundException();
            var size = HttpContract.PageLimit(limit);
            var endpoint = $"work-my-reports:{company}:{actor}";
            var projects = (await organizations.Projects(actor, company, ct))
                .Where(x => x.Role is ProjectRole.Lead or ProjectRole.Developer).ToDictionary(x => x.Id);
            var projectIds = projects.Keys.ToArray();
            // Scope before paging; the owner filter applies equally to managers and leads.
            var query = db.Set<WorkReport>().AsNoTracking().Where(row => row.OrganizationId == company &&
                row.AuthorId == actor && projectIds.Contains(row.ProjectId) &&
                (db.Set<RepositoryAssignment>().Any(grant => grant.OrganizationId == company && grant.ProjectId == row.ProjectId &&
                    grant.RepositoryId == row.RepositoryId && grant.OwnerId == actor) ||
                 db.Set<Sensei.Host.GitLab.GitLabRepositoryIdentity>().Any(pin => pin.OrganizationId == company && pin.RepositoryId == row.RepositoryId)) &&
                db.Set<ProjectRepository>().Any(link => link.OrganizationId == company && link.ProjectId == row.ProjectId &&
                    link.RepositoryId == row.RepositoryId));
            var repositoryLists = new Dictionary<Guid, Dictionary<Guid, RepositoryView>>();
            async Task<MyReportItem?> ProjectRow(WorkReport row)
            {
                if (!repositoryLists.TryGetValue(row.ProjectId, out var repositories))
                {
                    repositories = (await organizations.Repositories(actor, company, row.ProjectId, ct)).ToDictionary(x => x.Id);
                    repositoryLists.Add(row.ProjectId, repositories);
                }
                if (!repositories.TryGetValue(row.RepositoryId, out var repository) || repository.PermissionExpiresAt is not { } expires || expires <= clock.GetUtcNow())
                    return null;
                if (await ContextAccess(actor, row, ct) != "Allowed" || expires <= clock.GetUtcNow())
                    return null;
                return new(row.Id, row.Title, row.Mode, row.SubmittedAt, row.ProjectId, projects[row.ProjectId].Name, repository.Name);
            }
            DateTimeOffset? before = null;
            Guid afterId = default;
            if (cursor is not null)
            {
                var anchor = HttpContract.PageAnchor(cursor, endpoint);
                var row = await query.SingleOrDefaultAsync(x => x.Id == anchor.Id, ct);
                if (row is null || row.SubmittedAt.ToString("O") != anchor.SortValue || await ProjectRow(row) is null)
                    throw HttpContract.InvalidCursor();
                (before, afterId) = (row.SubmittedAt, row.Id);
            }

            var items = new List<MyReportItem>();
            // A hidden row can never be encoded as a cursor or consume one of the public page slots.
            const int batchSize = 32;
            var scanned = 0;
            while (items.Count <= size)
            {
                var pageQuery = before is { } stamp
                    ? query.Where(r => r.SubmittedAt < stamp || (r.SubmittedAt == stamp && r.Id.CompareTo(afterId) > 0))
                    : query;
                var rows = await pageQuery.OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.Id).Take(batchSize).ToArrayAsync(ct);
                foreach (var row in rows)
                {
                    if (++scanned > 256) throw MineUnavailable();
                    if (await ProjectRow(row) is { } item) items.Add(item);
                    if (items.Count > size) break;
                }
                if (rows.Length < batchSize || items.Count > size) break;
                (before, afterId) = (rows[^1].SubmittedAt, rows[^1].Id);
            }
            return HttpContract.Page(items, size, null, endpoint, x => x.SubmittedAt.ToString("O"), x => x.Id);
        }, ct);
    }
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
        ReportFileChange[]? fileChanges = null;
        VerificationResult? verification = null;
        FinalReportQuestion[]? questions = null;
        var review = row.Review is null ? null : JsonSerializer.Deserialize<FinalReportReview>(row.Review, ReportCardContract.Json);
        if (details is not null)
        {
            using var document = JsonDocument.Parse(details.Payload);
            if (document.RootElement.ValueKind == JsonValueKind.Array) questions = document.RootElement.Deserialize<FinalReportQuestion[]>(ReportCardContract.Json);
            else
            {
                if (role == ProjectRole.Lead && document.RootElement.TryGetProperty("fileChanges", out var changes))
                    fileChanges = changes.Deserialize<ReportFileChange[]>(ReportCardContract.Json);
                if (document.RootElement.TryGetProperty("verification", out var summary))
                    verification = summary.Deserialize<VerificationResult>(ReportCardContract.Json);
                questions = document.RootElement.GetProperty("questions").Deserialize<FinalReportQuestion[]>(ReportCardContract.Json);
            }
        }
        return new { row.Id, row.Title, row.Summary, row.Mode, row.OrganizationId, row.ProjectId, row.RepositoryId,
            row.CheckRevision, row.Fingerprint, row.AuthorName, AuthorActive = authorActive, row.SubmittedAt, row.SendingConfirmedAt,
            CompletedAt = row.Mode == "HOTFIX" ? (DateTimeOffset?)null : row.CompletedAt, row.DetailsExpireAt, DetailsExpired = expired,
            Model = row.Mode == "HOTFIX" ? null : row.Model, row.Assisted, row.AnswerAware,
            ExternalContext = Snapshot(row) is { } snapshot ? snapshot with { Proof = null } : null, row.ContextWarningAccepted,
            Source = row.Mode == "HOTFIX" ? "UncheckedHotfix" : row.Mode == "Reviewed" ? "AgentReportedReview" : "AgentReportedQuiz", questions, review, fileChanges, verification };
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
        app.MapGet("/api/v1/work/me/reports", async (int? limit, string? cursor, HttpContext c, WorkReportService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.Mine(c.OwnerId(), limit, cursor, ct));
        }).RequireAuthorization().WithMetadata(new WorkAccountEndpoint()).WithName("ListMyWorkReports")
            .Produces<PageEnvelope<WorkReportService.MyReportItem>>();
        var group = app.MapGroup("/api/v1/organizations/{company:guid}/projects/{project:guid}/reports")
            .RequireAuthorization().WithMetadata(new WorkAccountEndpoint());
        group.MapGet("", async (Guid company, Guid project, int? limit, string? cursor, HttpContext c, WorkReportService service, CancellationToken ct) =>
        { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(await service.List(c.OwnerId(), company, project, limit, cursor, ct)); }).WithName("ListWorkReports");
        group.MapGet("/recent-for-issue", async (Guid company, Guid project, Guid instance, long repository, long iid,
            HttpContext c, WorkReportService service, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.RecentForIssue(c.OwnerId(), company, project, instance, repository, iid, ct));
        }).RequireRateLimiting("LocalAuthentication").WithName("ListRecentIssueReports").Produces<WorkReportService.RelatedReport[]>();
        group.MapGet("/{id:guid}", async (Guid company, Guid project, Guid id, HttpContext c, WorkReportService service, CancellationToken ct) =>
        { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(await service.Detail(c.OwnerId(), company, project, id, ct)); }).WithName("GetWorkReport");
    }
}
