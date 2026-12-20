using Sensei.Host.ModelConnections;
using Sensei.Modules.Organizations.Application;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Organizations.Domain;
using static Sensei.Host.AccountLinks.AccountLinkService;

namespace Sensei.Host.AccountLinks;

public sealed record KnowledgePreparation(Guid AuthorizationId, DateTimeOffset PreparedAt, int? PolicyVersion,
    WorkKnowledgeSnapshot Snapshot, bool Legacy = false, string? LinkedInputDigest = null);
public sealed record KnowledgeApplication(bool EstimatesWillApply, string Digest);

public sealed partial class WorkKnowledgeService(SenseiDbContext db, TransactionRunner tx, AccountLinkService links,
    IDataProtectionProvider protection, TimeProvider clock, CompanyModelService models, IExternalRepositoryPermissions permissions)
{
    private DateTimeOffset Now => clock.GetUtcNow();
    private IDataProtector Protector => protection.CreateProtector("work-knowledge-capability-v1");
    private static string Write<T>(T value) => JsonSerializer.Serialize(value, WorkKnowledgeContract.Json);
    private static T Read<T>(string value) => JsonSerializer.Deserialize<T>(value, WorkKnowledgeContract.Json)!;
    private async Task<KnowledgeTransferPolicy> Policy(Guid organization, CancellationToken ct)
    {
        await tx.LockAsync($"organization:{organization}", ct);
        return await db.Set<KnowledgeTransferPolicy>().AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == organization, ct)
            ?? new KnowledgeTransferPolicy { OrganizationId = organization };
    }
    private async Task Permit(PersonalWorkLink link, CancellationToken ct)
    {
        await links.CheckPair(link, ct);
        var work = await links.Account(link.WorkId, ct);
        if (!(await Policy(work.OrganizationId!.Value, ct)).Enabled) throw Error("knowledge_transfer_disabled", 403);
    }
    public Task<object> GetPolicy(Guid actor, Guid organization, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await links.Lock(ct); await Manager(actor, organization, ct);
        var p = await Policy(organization, ct); return (object)new { p.Enabled, p.Version, VersionToken = Sensei.BuildingBlocks.Api.HttpContract.VersionToken(p.Version) };
    }, ct);
    public Task<object> SetPolicy(Guid actor, Guid organization, bool enabled, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await links.Lock(ct); await Manager(actor, organization, ct);
        var p = await Policy(organization, ct);
        if (p.Version != version) throw Error("precondition_failed", 412);
        if (await db.Set<KnowledgeTransferPolicy>().AnyAsync(x => x.OrganizationId == organization, ct)) db.Attach(p); else db.Add(p);
        p.Enabled = enabled; p.Version++; return (object)new { p.Enabled, p.Version, VersionToken = Sensei.BuildingBlocks.Api.HttpContract.VersionToken(p.Version) };
    }, ct);
    private async Task Manager(Guid actor, Guid organization, CancellationToken ct)
    {
        var account = await links.Account(actor, ct);
        if (account.AccountType != AccountType.Work || account.OrganizationId != organization) throw Error("organization_not_found", 404);
        await tx.LockAsync($"organization:{organization}", ct);
        if (!await db.Set<OrganizationManager>().AnyAsync(x => x.OrganizationId == organization && x.OwnerId == actor, ct)) throw Error("access_denied", 403);
    }
    public Task<object> Offboarded(Guid actor, Guid organization, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await links.Lock(ct); await Manager(actor, organization, ct);
        var ownerIds = await db.Set<WorkOffboarding>().Where(x => x.OrganizationId == organization).Select(x => x.OwnerId).ToArrayAsync(ct);
        // The normal employee endpoint deliberately returns active people only. Keep departed
        // profiles separately identifiable without making them eligible for new assignments.
        var employees = await db.Set<UserAccount>().Where(x => x.OrganizationId == organization && ownerIds.Contains(x.Id))
            .Select(x => new { x.Id, x.DisplayName, x.Email }).ToArrayAsync(ct);
        return (object)new { ownerIds, employees };
    }, ct);
    public Task<WorkKnowledgeConnection> Request(WorkKnowledgeRequest input, CancellationToken ct) => tx.RunAsync(async () =>
    {
        WorkKnowledgeContract.ValidateRequest(input);
        // The catalog is public. No Personal owner or knowledge is disclosed by an unapproved request.
        if (await db.Set<Concept>().CountAsync(x => x.IsActive && input.ConceptIds.Contains(x.Id), ct) != input.ConceptIds.Length)
            throw Error("unknown_knowledge_concept", 400);
        var secret = Secret(); var row = new KnowledgeReviewAuthorization { ReviewId = input.ReviewId, WorkId = input.WorkOwnerId,
            ConceptIdsJson = Write(input.ConceptIds.Order().ToArray()), ModelRecipient = input.ModelRecipient.Trim(), PollHash = Hash(secret), ExpiresAt = Now.AddMinutes(10) };
        db.Add(row);
        return new WorkKnowledgeConnection(row.Id, secret, $"/settings?knowledgeRequest={row.Id}", row.ExpiresAt);
    }, ct);
    public async Task<WorkKnowledgeAccess> Poll(WorkKnowledgePoll input, CancellationToken ct)
    {
        if (input.PollSecret is null || input.PollSecret.Length != 64) throw Error("knowledge_request_not_found", 404);
        var hash = Hash(input.PollSecret);
        var row = await db.Set<KnowledgeReviewAuthorization>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.Id && x.PollHash == hash, ct)
            ?? throw Error("knowledge_request_not_found", 404);
        if (row.ExpiresAt <= Now) return new("Expired", null, row.ExpiresAt);
        if (row.State == "Approved")
        {
            // Polling a saved approval must not resurrect a revoked link, policy or account.
            return await tx.RunAsync(async () =>
            {
                await links.Lock(ct);
                await CheckAuthorization(row, ct);
                return new WorkKnowledgeAccess(row.State, Protector.Unprotect(row.ProtectedCapability), row.ExpiresAt);
            }, ct);
        }
        return new(row.State, null, row.ExpiresAt);
    }
    public async Task<object> RequestView(Guid personal, Guid id, CancellationToken ct)
    {
        var account = await links.Account(personal, ct);
        if (account.AccountType != AccountType.Personal) throw Error("account_type_forbidden", 403);
        var row = await db.Set<KnowledgeReviewAuthorization>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.ExpiresAt > Now, ct)
            ?? throw Error("knowledge_request_not_found", 404);
        if (row.PersonalId is not null && row.PersonalId != personal) throw Error("knowledge_request_not_found", 404);
        var ids = Read<Guid[]>(row.ConceptIdsJson);
        var concepts = await db.Set<Concept>().AsNoTracking().Where(x => ids.Contains(x.Id)).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToArrayAsync(ct);
        return new { row.Id, row.ReviewId, row.State, row.ModelRecipient, row.ExpiresAt, concepts,
            recipientReportedByAgent = true, readsHistory = false };
    }
    public Task<bool> Decide(Guid personal, Guid id, bool approve, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await links.Lock(ct);
        await Personal(personal, ct);
        var row = await db.Set<KnowledgeReviewAuthorization>().SingleOrDefaultAsync(x => x.Id == id && x.ExpiresAt > Now, ct)
            ?? throw Error("knowledge_request_not_found", 404);
        if (row.State != "Pending") throw Error("knowledge_request_decided");
        if (!approve) { row.State = "Declined"; row.PersonalId = personal; return true; }
        var link = await links.PersonalLink(personal, ct);
        if (row.WorkId is { } requestedWork && requestedWork != link.WorkId) throw Error("knowledge_work_account_mismatch", 403);
        var conceptIds = Read<Guid[]>(row.ConceptIdsJson);
        if (await db.Set<Concept>().CountAsync(x => x.IsActive && conceptIds.Contains(x.Id), ct) != conceptIds.Length) throw Error("unknown_knowledge_concept", 400);
        await Permit(link, ct);
        row.PersonalId = personal; row.WorkId = link.WorkId; row.LinkId = link.Id;
        row.PersonalStamp = await links.Stamp(personal); row.WorkStamp = await links.Stamp(link.WorkId);
        row.State = "Approved"; row.ExpiresAt = Now.AddMinutes(30);
        var capability = Secret(); row.CapabilityHash = Hash(capability); row.ProtectedCapability = Protector.Protect(capability);
        row.SnapshotJson = Write(await MakeSnapshot(row, ct));
        return true;
    }, ct);
    private async Task CheckAuthorization(KnowledgeReviewAuthorization row, CancellationToken ct)
    {
        if (row.State != "Approved" || row.ExpiresAt <= Now || row.PersonalId is null || row.WorkId is null || row.LinkId is null)
            throw Error("knowledge_authorization_expired", 401);
        var link = await db.Set<PersonalWorkLink>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == row.LinkId && x.Active && x.PersonalId == row.PersonalId && x.WorkId == row.WorkId, ct)
            ?? throw Error("account_link_ended", 403);
        await Permit(link, ct);
        if (await links.Stamp(row.PersonalId.Value) != row.PersonalStamp || await links.Stamp(row.WorkId.Value) != row.WorkStamp)
            throw Error("knowledge_authorization_expired", 401);
        if (row.PollHash == LinkedMarker) await CheckLinked(row, Scope(row), ct);
    }
    internal async Task<KnowledgeReviewAuthorization> Capability(string token, CancellationToken ct)
    {
        if (token.Length != 64) throw Error("knowledge_authorization_required", 401);
        var hash = Hash(token);
        var row = await db.Set<KnowledgeReviewAuthorization>().SingleOrDefaultAsync(x => x.CapabilityHash == hash, ct)
            ?? throw Error("knowledge_authorization_required", 401);
        // Authentication and endpoint execution are separate transactions. Re-read under the lock.
        await db.Entry(row).ReloadAsync(ct);
        await CheckAuthorization(row, ct); return row;
    }
    public Task<Guid> AuthenticateCapability(string token, CancellationToken ct) => tx.RunAsync(async () =>
    { await links.Lock(ct); return (await Capability(token, ct)).PersonalId!.Value; }, ct);
    private async Task<WorkKnowledgeSnapshot> MakeSnapshot(KnowledgeReviewAuthorization row, CancellationToken ct)
    {
        var ids = Read<Guid[]>(row.ConceptIdsJson);
        var states = await db.Set<RetainedWorkKnowledge>().AsNoTracking().Where(x => x.PersonalId == row.PersonalId && ids.Contains(x.ConceptId)).ToArrayAsync(ct);
        return new(Guid.NewGuid(), row.ReviewId, ids.Select(id =>
        { var s = states.SingleOrDefault(x => x.ConceptId == id); return new WorkKnowledgeValue(id, s?.Value, s?.Version ?? 0); }).ToArray(), row.ModelRecipient, row.ExpiresAt);
    }
    public Task<WorkKnowledgeSnapshot> Snapshot(string token, bool refresh, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await links.Lock(ct); var row = await Capability(token, ct);
        if (row.PollHash == LinkedMarker) return Blind(Read<WorkKnowledgeSnapshot>(row.SnapshotJson));
        if (refresh) row.SnapshotJson = Write(await MakeSnapshot(row, ct));
        return Read<WorkKnowledgeSnapshot>(row.SnapshotJson);
    }, ct);
    public Task<WorkKnowledgeReceipt> Stage(string token, WorkKnowledgeReport input, CancellationToken ct) => tx.RunAsync<WorkKnowledgeReceipt>(async () =>
    {
        await links.Lock(ct); var auth = await Capability(token, ct);
        WorkKnowledgeContract.Validate(input);
        var digest = WorkKnowledgeContract.Digest(input);
        var old = await db.Set<PrivateKnowledgeReport>().SingleOrDefaultAsync(x => x.Id == input.Id, ct);
        if (old is not null)
        {
            if (old.PersonalId != auth.PersonalId || old.AuthorizationId != auth.Id || ReceiptDigest(old) != digest) throw Error("knowledge_report_conflict");
            return new(old.Id, digest, old.State);
        }
        if (input.AssessedAt > Now.AddMinutes(5) || input.AssessedAt < Now.AddDays(-1)) throw Error("invalid_assessment_time", 400);
        if (auth.PollHash == LinkedMarker)
            input = await PrepareLinked(auth, input, ct);
        WorkKnowledgeContract.ValidateAgainst(input, Read<WorkKnowledgeSnapshot>(auth.SnapshotJson));
        var previous = await db.Set<PrivateKnowledgeReport>().SingleOrDefaultAsync(x => x.PersonalId == auth.PersonalId && x.FamilyId == input.FamilyId && x.State == "Applied", ct);
        if (previous is null ? input.ReplacesId is not null : input.ReplacesId != previous.Id || input.Revision <= Read<WorkKnowledgeReport>(previous.Payload).Revision)
            throw Error("knowledge_report_replacement_required");
        if (previous is not null && !Read<WorkKnowledgeReport>(previous.Payload).Concepts.Select(x => x.ConceptId).Order()
            .SequenceEqual(input.Concepts.Select(x => x.ConceptId).Order()))
            throw Error("knowledge_report_replacement_required");
        var workAccount = await links.Account(auth.WorkId!.Value, ct);
        var policy = await Policy(workAccount.OrganizationId!.Value, ct);
        var row = new PrivateKnowledgeReport { Id = input.Id, PersonalId = auth.PersonalId!.Value, AuthorizationId = auth.Id,
            FamilyId = input.FamilyId, ReplacesId = input.ReplacesId, Payload = Write(input), Digest = WorkKnowledgeContract.Digest(input), CreatedAt = Now,
            PreparationJson = Write(new KnowledgePreparation(auth.Id, Now, policy.Version, Read<WorkKnowledgeSnapshot>(auth.SnapshotJson),
                LinkedInputDigest: auth.PollHash == LinkedMarker ? digest : null)) };
        db.Add(row); return new(row.Id, digest, row.State);
    }, ct);
    private static KnowledgeApplication Application(PrivateKnowledgeReport row, RetainedWorkKnowledge[] states, PrivateKnowledgeReport[] reports)
    {
        var report = Read<WorkKnowledgeReport>(row.Payload);
        var current = report.Concepts.OrderBy(x => x.ConceptId).Select(x =>
        {
            var s = states.SingleOrDefault(s => s.ConceptId == x.ConceptId);
            return new WorkKnowledgeValue(x.ConceptId, s?.Value, s?.Version ?? 0);
        }).ToArray();
        var head = reports.SingleOrDefault(x => x.FamilyId == row.FamilyId && x.State == "Applied");
        var matches = current.All(s => report.Concepts.Any(x => x.ConceptId == s.ConceptId && x.BaseVersion == s.Version && x.PreviousValue == s.Value)) &&
            (head?.Id == row.ReplacesId);
        return new(matches, Hash(Write(new { row.Digest, current, head = head?.Id })));
    }
    public Task<WorkKnowledgeReceipt> Apply(Guid personal, Guid id, string digest, CancellationToken ct, string? applicationDigest = null) => tx.RunAsync(async () =>
    {
        await links.Lock(ct); await Personal(personal, ct);
        var row = await OwnReport(personal, id, ct);
        if (row.Digest != digest) throw Error("knowledge_preview_changed");
        if (row.State is "Applied" or "HistoryOnly") return new WorkKnowledgeReceipt(row.Id, row.Digest, row.State);
        if (row.State != "Pending") throw Error("knowledge_report_not_pending");
        if (row.PreparationJson.Length == 0) throw Error("knowledge_report_not_prepared");
        var preparation = Read<KnowledgePreparation>(row.PreparationJson);
        if (preparation.AuthorizationId != row.AuthorizationId) throw Error("knowledge_report_not_prepared");
        var report = Read<WorkKnowledgeReport>(row.Payload);
        WorkKnowledgeContract.ValidateAgainst(report, preparation.Snapshot);
        var states = await db.Set<RetainedWorkKnowledge>().Where(x => x.PersonalId == personal).ToArrayAsync(ct);
        var reports = await db.Set<PrivateKnowledgeReport>().Where(x => x.PersonalId == personal).ToArrayAsync(ct);
        var effect = Application(row, states, reports);
        if (applicationDigest is not null && applicationDigest != effect.Digest) throw Error("knowledge_application_changed", 412);
        // Older clients have not previewed history-only saving and must refresh before accepting that effect.
        if (applicationDigest is null && !effect.EstimatesWillApply) throw Error("knowledge_snapshot_stale", 412);
        row.Sequence = reports.Max(x => x.Sequence) + 1;
        row.AppliedAt = Now;
        if (!effect.EstimatesWillApply)
        {
            row.State = "HistoryOnly";
            return new WorkKnowledgeReceipt(row.Id, row.Digest, row.State);
        }
        var previous = reports.SingleOrDefault(x => x.FamilyId == row.FamilyId && x.State == "Applied");
        if (previous is not null) { previous.State = "Superseded"; await db.SaveChangesAsync(ct); }
        row.State = "Applied"; row.AppliedAt = Now;
        foreach (var item in report.Concepts)
        {
            if (item.State != "Changed") continue;
            var state = states.SingleOrDefault(x => x.ConceptId == item.ConceptId);
            if (state is null) { state = new RetainedWorkKnowledge { PersonalId = personal, ConceptId = item.ConceptId }; db.Add(state); }
            state.Value = item.NewValue; state.Version++; state.ReportId = row.Id;
        }
        return new WorkKnowledgeReceipt(row.Id, row.Digest, row.State);
    }, ct);
    public Task<WorkKnowledgeReceipt> NativeReceipt(string token, Guid id, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await links.Lock(ct); var auth = await Capability(token, ct);
        var row = await OwnReport(auth.PersonalId!.Value, id, ct);
        // Only status of this explicitly authorized review; never a profile/history read.
        if (row.AuthorizationId != auth.Id || row.Payload.Length == 0 || Read<WorkKnowledgeReport>(row.Payload).ReviewId != auth.ReviewId) throw Error("knowledge_report_not_found", 404);
        return new WorkKnowledgeReceipt(row.Id, ReceiptDigest(row), row.State);
    }, ct);
    public async Task<object> History(Guid personal, CancellationToken ct, int? limit = null, string? cursor = null)
    {
        await Personal(personal, ct);
        var rows = await db.Set<PrivateKnowledgeReport>().AsNoTracking().Where(x => x.PersonalId == personal && x.State != "Withdrawn")
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).ToArrayAsync(ct);
        var values = await db.Set<RetainedWorkKnowledge>().AsNoTracking().Where(x => x.PersonalId == personal).ToArrayAsync(ct);
        var page = Sensei.BuildingBlocks.Api.HttpContract.Page(rows, limit, cursor, "work-knowledge:" + personal,
            x => x.CreatedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture), x => x.Id);
        return new { items = page.Items.Select(x => new { x.Id, x.State, x.Digest, x.CreatedAt, x.AppliedAt,
            application = x.State == "Pending" && x.Payload.Length > 0 ? Application(x, values, rows) : null,
            report = x.Payload.Length == 0 ? null : Read<WorkKnowledgeReport>(x.Payload) }), page.NextCursor };
    }
    public async Task<object> Values(Guid personal, CancellationToken ct)
    {
        await Personal(personal, ct);
        var concepts = await WorkKnowledgeProjection.Concepts(db, personal, ct);
        return new { items = concepts, technologies = WorkKnowledgeProjection.Technologies(concepts), source = "WorkAgentReported" };
    }
    public async Task<object> Authorizations(Guid personal, CancellationToken ct)
    {
        await Personal(personal, ct);
        return new { items = await db.Set<KnowledgeReviewAuthorization>().AsNoTracking().Where(x => x.PersonalId == personal && x.State == "Approved" && x.ExpiresAt > Now)
            .Select(x => new { x.Id, x.ReviewId, x.ModelRecipient, x.ExpiresAt }).Take(100).ToArrayAsync(ct) };
    }
    public Task<bool> Revoke(Guid personal, Guid id, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await links.Lock(ct); await Personal(personal, ct);
        var row = await db.Set<KnowledgeReviewAuthorization>().SingleOrDefaultAsync(x => x.Id == id && x.PersonalId == personal, ct)
            ?? throw Error("knowledge_request_not_found", 404);
        row.State = "Revoked"; row.ProtectedCapability = ""; return true;
    }, ct);
    public async Task<object> DeletionPreview(Guid personal, Guid id, CancellationToken ct)
    {
        await Personal(personal, ct); var target = await OwnReport(personal, id, ct);
        var affected = await Affected(personal, target, ct);
        var digest = Hash(Write(new { target.Id, reports = affected.Select(x => new { x.Id, x.Digest, x.State }).OrderBy(x => x.Id) }));
        return new { reportIds = affected.Select(x => x.Id), count = affected.Length, digest };
    }
    public Task<bool> Delete(Guid personal, Guid id, string digest, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await links.Lock(ct); await Personal(personal, ct); var target = await OwnReport(personal, id, ct);
        var affected = await Affected(personal, target, ct);
        var expected = Hash(Write(new { target.Id, reports = affected.Select(x => new { x.Id, x.Digest, x.State }).OrderBy(x => x.Id) }));
        if (digest != expected) throw Error("knowledge_deletion_changed", 412);
        var affectedIds = affected.Select(x => x.Id).ToHashSet();
        var all = await db.Set<PrivateKnowledgeReport>().Where(x => x.PersonalId == personal && x.Sequence > 0).OrderBy(x => x.Sequence).ToArrayAsync(ct);
        foreach (var row in affected) row.State = row.Id == id ? "Withdrawn" : "Invalidated";
        target.Payload = "";
        // Own-project import also retains the quiz for its separate saved-answer workflow.
        // Erase the new presentation there as well; the original digest remains an idempotency tombstone.
        var imported = await db.Set<Sensei.Modules.Evidence.Domain.CodeQuizAssessment>().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == personal, ct);
        if (imported is not null)
        {
            var quiz = Read<CodeQuizImport>(imported.PayloadJson);
            if (quiz.Presentation is not null) db.Entry(imported).Property(x => x.PayloadJson).CurrentValue = Write(quiz with { Presentation = null });
        }
        // Release active family uniqueness before restoring a superseded prior revision.
        await db.SaveChangesAsync(ct);
        // Restore recorded values, never average or recompute an assessment.
        foreach (var state in await db.Set<RetainedWorkKnowledge>().Where(x => x.PersonalId == personal).ToArrayAsync(ct))
        {
            if (state.ReportId is not { } reportId || !affectedIds.Contains(reportId)) continue;
            var prior = all.Where(x => !affectedIds.Contains(x.Id) && (x.State is "Applied" or "Superseded") && x.Payload.Length > 0)
                .Select(x => new { row = x, entry = Read<WorkKnowledgeReport>(x.Payload).Concepts.SingleOrDefault(c => c.ConceptId == state.ConceptId && c.State == "Changed") })
                .LastOrDefault(x => x.entry is not null);
            state.Value = prior?.entry?.NewValue; state.ReportId = prior?.row.Id; state.Version++;
            if (prior?.row.State == "Superseded" && !all.Any(x => x.FamilyId == prior.row.FamilyId && x.State == "Applied")) prior.row.State = "Applied";
        }
        // The selected report text is erased; only its idempotency tombstone remains.
        return true;
    }, ct);
    private async Task<PrivateKnowledgeReport[]> Affected(Guid personal, PrivateKnowledgeReport target, CancellationToken ct)
    {
        if (target.State == "Withdrawn") throw Error("knowledge_report_inactive");
        if (target.Sequence == 0 || target.State is "Invalidated" or "HistoryOnly") return [target];
        var rows = await db.Set<PrivateKnowledgeReport>().Where(x => x.PersonalId == personal && x.Sequence >= target.Sequence && x.Payload != "" && x.State != "Withdrawn" && x.State != "Invalidated" && x.State != "HistoryOnly")
            .OrderBy(x => x.Sequence).ToArrayAsync(ct);
        var result = new List<PrivateKnowledgeReport> { target };
        var concepts = Read<WorkKnowledgeReport>(target.Payload).Concepts.Where(x => x.State == "Changed").Select(x => x.ConceptId).ToHashSet();
        foreach (var row in rows.Where(x => x.Id != target.Id))
        {
            var report = Read<WorkKnowledgeReport>(row.Payload);
            if (!report.Concepts.Any(x => concepts.Contains(x.ConceptId))) continue;
            result.Add(row); foreach (var entry in report.Concepts.Where(x => x.State == "Changed")) concepts.Add(entry.ConceptId);
        }
        return result.ToArray();
    }
    private async Task Personal(Guid id, CancellationToken ct)
    { if ((await links.Account(id, ct)).AccountType != AccountType.Personal) throw Error("account_type_forbidden", 403); }
    private async Task<PrivateKnowledgeReport> OwnReport(Guid owner, Guid id, CancellationToken ct) =>
        await db.Set<PrivateKnowledgeReport>().SingleOrDefaultAsync(x => x.Id == id && x.PersonalId == owner, ct) ?? throw Error("knowledge_report_not_found", 404);
}
