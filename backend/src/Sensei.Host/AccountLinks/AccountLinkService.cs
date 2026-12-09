using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Host.Authentication;
using OpenIddict.Abstractions;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.AccountLinks;

public sealed record AccountLinkView(Guid? Id, string? PeerName, string? PeerEmail, string? PeerType, int Version)
{ public string VersionToken => HttpContract.VersionToken(Version); }
public sealed record LinkChallengeView(Guid Id, string State, string InitiatorEmail, string? CandidateEmail,
    string InitiatorType, DateTimeOffset ExpiresAt, string VersionToken, string? Code = null);

public sealed class AccountLinkService(SenseiDbContext db, TransactionRunner tx, UserManager<LoginAccount> users,
    TimeProvider clock, IOpenIddictAuthorizationManager authorizations)
{
    internal DateTimeOffset Now => clock.GetUtcNow();
    internal static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    internal static string Secret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    internal static ApiContractException Error(string code, int status = 409) => new(code, status, code, code);
    internal async Task Lock(CancellationToken ct)
    {
        // Serialize with account restrictions, then with other link/report mutations.
        await tx.LockAsync("administration:accounts", ct);
        await tx.LockAsync("account-links:mutation", ct);
    }
    internal async Task<UserAccount> Account(Guid id, CancellationToken ct, bool requireActive = true)
    {
        var account = await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw Error("account_not_found", 404);
        if (requireActive && (await StaffAccess.IsBlocked(db, id, Now, ct) || await db.Set<WorkOffboarding>().AnyAsync(x => x.OwnerId == id, ct)))
            throw Error("account_restricted", 403);
        return account;
    }
    internal async Task<string> Stamp(Guid id)
    {
        var user = await db.Set<LoginAccount>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id) ?? throw Error("account_not_found", 404);
        return await users.GetSecurityStampAsync(user);
    }
    internal async Task<PersonalWorkLink> PersonalLink(Guid owner, CancellationToken ct)
    {
        var account = await Account(owner, ct);
        if (account.AccountType != AccountType.Personal) throw Error("account_type_forbidden", 403);
        return await db.Set<PersonalWorkLink>().SingleOrDefaultAsync(x => x.PersonalId == owner && x.Active, ct)
            ?? throw Error("account_link_required");
    }
    internal async Task CheckPair(PersonalWorkLink link, CancellationToken ct)
    {
        if (!link.Active) throw Error("account_link_ended", 403);
        var personal = await Account(link.PersonalId, ct);
        var work = await Account(link.WorkId, ct);
        if (personal.AccountType != AccountType.Personal || work.AccountType != AccountType.Work) throw Error("account_link_ended", 403);
    }
    internal async Task End(PersonalWorkLink link, CancellationToken ct)
    {
        link.Active = false; link.EndedAt = Now; link.Version++;
        foreach (var grant in await db.Set<KnowledgeReviewAuthorization>().Where(x => x.LinkId == link.Id && x.State == "Approved").ToArrayAsync(ct))
        { grant.State = "Revoked"; grant.ProtectedCapability = ""; }
    }
    public Task<AccountLinkView> Current(Guid owner, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(ct); var account = await Account(owner, ct);
        var link = await db.Set<PersonalWorkLink>().SingleOrDefaultAsync(x => x.Active && (x.PersonalId == owner || x.WorkId == owner), ct);
        if (link is null) return new AccountLinkView(null, null, null, null, 0);
        var peerId = link.PersonalId == owner ? link.WorkId : link.PersonalId;
        var peer = await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == peerId, ct);
        if (peer is null ||
            (link.PersonalId == owner ? account : peer).AccountType != AccountType.Personal ||
            (link.WorkId == owner ? account : peer).AccountType != AccountType.Work ||
            await db.Set<WorkOffboarding>().AnyAsync(x => x.OwnerId == link.WorkId, ct))
        { await End(link, ct); return new AccountLinkView(null, null, null, null, 0); }
        return new AccountLinkView(link.Id, peer.DisplayName, peer.Email, peer.AccountType.ToString(), link.Version);
    }, ct);
    public Task<LinkChallengeView> Start(Guid owner, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(ct); await Account(owner, ct);
        if (await db.Set<PersonalWorkLink>().AnyAsync(x => x.Active && (x.PersonalId == owner || x.WorkId == owner), ct)) throw Error("account_already_linked");
        if (await db.Set<AccountLinkChallenge>().CountAsync(x => x.InitiatorId == owner && !x.Consumed && x.ExpiresAt > Now, ct) >= 5)
            throw Error("link_request_limit", 429);
        var code = Secret(); var challenge = new AccountLinkChallenge { InitiatorId = owner, InitiatorStamp = await Stamp(owner), CodeHash = Hash(code), ExpiresAt = Now.AddMinutes(10) };
        db.Add(challenge); return await View(challenge, ct, code);
    }, ct);
    public async Task<LinkChallengeView> Read(Guid owner, Guid id, CancellationToken ct)
    {
        var row = await db.Set<AccountLinkChallenge>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && (x.InitiatorId == owner || x.CandidateId == owner), ct)
            ?? throw Error("link_request_not_found", 404);
        return await View(row, ct);
    }
    public Task<LinkChallengeView> Claim(Guid owner, string code, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(ct); var candidate = await Account(owner, ct);
        if (code is null || code.Length != 64) throw Error("link_request_not_found", 404);
        var hash = Hash(code);
        var row = await db.Set<AccountLinkChallenge>().SingleOrDefaultAsync(x => x.CodeHash == hash && !x.Consumed && x.ExpiresAt > Now, ct)
            ?? throw Error("link_request_not_found", 404);
        var initiator = await Account(row.InitiatorId, ct);
        if (initiator.AccountType == candidate.AccountType || candidate.Id == initiator.Id) throw Error("opposite_account_type_required", 400);
        if (row.CandidateId is not null && row.CandidateId != owner) throw Error("link_request_claimed");
        if (await Stamp(initiator.Id) != row.InitiatorStamp) throw Error("link_request_expired");
        if (row.CandidateId is null) { row.CandidateId = owner; row.CandidateStamp = await Stamp(owner); row.Version++; }
        return await View(row, ct);
    }, ct);
    public Task<AccountLinkView> Confirm(Guid owner, Guid id, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(ct);
        var row = await db.Set<AccountLinkChallenge>().SingleOrDefaultAsync(x => x.Id == id && x.InitiatorId == owner, ct)
            ?? throw Error("link_request_not_found", 404);
        if (row.Version != version) throw Error("precondition_failed", 412);
        if (row.Consumed || row.ExpiresAt <= Now || row.CandidateId is null) throw Error("link_request_expired");
        var a = await Account(owner, ct); var b = await Account(row.CandidateId.Value, ct);
        if (a.AccountType == b.AccountType || await Stamp(a.Id) != row.InitiatorStamp || await Stamp(b.Id) != row.CandidateStamp)
            throw Error("link_request_expired");
        var personal = a.AccountType == AccountType.Personal ? a : b; var work = a.AccountType == AccountType.Work ? a : b;
        if (await db.Set<PersonalWorkLink>().AnyAsync(x => x.Active && (x.PersonalId == personal.Id || x.WorkId == work.Id), ct)) throw Error("account_already_linked");
        row.Consumed = true; row.Version++;
        var link = new PersonalWorkLink { PersonalId = personal.Id, WorkId = work.Id, CreatedAt = Now }; db.Add(link);
        return new AccountLinkView(link.Id, b.DisplayName, b.Email, b.AccountType.ToString(), link.Version);
    }, ct);
    public Task<bool> Unlink(Guid owner, Guid id, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(ct); await Account(owner, ct);
        var link = await db.Set<PersonalWorkLink>().SingleOrDefaultAsync(x => x.Id == id && (x.PersonalId == owner || x.WorkId == owner), ct)
            ?? throw Error("account_link_not_found", 404);
        if (link.Version != version) throw Error("precondition_failed", 412);
        if (link.Active) await End(link, ct);
        return true;
    }, ct);
    public Task<bool> Offboard(Guid manager, Guid workId, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(ct); var actor = await Account(manager, ct); var work = await Account(workId, ct, false);
        if (actor.AccountType != AccountType.Work || actor.OrganizationId != work.OrganizationId || work.AccountType != AccountType.Work)
            throw Error("account_not_found", 404);
        await tx.LockAsync($"organization:{work.OrganizationId}", ct);
        if (!await db.Set<OrganizationManager>().AnyAsync(x => x.OrganizationId == work.OrganizationId && x.OwnerId == manager, ct)) throw Error("access_denied", 403);
        // Leadership must be transferred before permanently offboarding the manager.
        if (await db.Set<OrganizationManager>().AnyAsync(x => x.OwnerId == workId, ct)) throw Error("transfer_management_first");
        if (!await db.Set<WorkOffboarding>().AnyAsync(x => x.OwnerId == workId, ct))
        {
            db.Add(new WorkOffboarding { OwnerId = workId, OrganizationId = work.OrganizationId!.Value, PerformedBy = manager, EndedAt = Now });
            var login = await users.FindByIdAsync(workId.ToString());
            if (login is not null && !(await users.UpdateSecurityStampAsync(login)).Succeeded)
                throw Error("session_revocation_failed", 500);
        }
        // Revoke both native client families, including refresh/code grants, in this transaction.
        var cli = await db.Set<CliGrant>().Where(x => x.OwnerId == workId && !x.Revoked).ToArrayAsync(ct);
        var mobile = await db.Set<MobileGrant>().Where(x => x.OwnerId == workId && !x.Revoked).ToArrayAsync(ct);
        foreach (var grant in cli) grant.Revoked = true;
        foreach (var grant in mobile) grant.Revoked = true;
        foreach (var id in cli.Select(x => x.AuthorizationId).Concat(mobile.Select(x => x.AuthorizationId)).Distinct())
        {
            var authorization = await authorizations.FindByIdAsync(id, ct);
            if (authorization is not null && !await authorizations.TryRevokeAsync(authorization, ct))
                throw Error("session_revocation_failed", 500);
        }
        var link = await db.Set<PersonalWorkLink>().SingleOrDefaultAsync(x => x.Active && x.WorkId == workId, ct);
        if (link is not null) await End(link, ct);
        await db.Set<ProjectMembership>().Where(x => x.OwnerId == workId).ExecuteDeleteAsync(ct);
        return true;
    }, ct);
    private async Task<LinkChallengeView> View(AccountLinkChallenge row, CancellationToken ct, string? code = null)
    {
        var a = await Account(row.InitiatorId, ct, false);
        var b = row.CandidateId is { } id ? await Account(id, ct, false) : null;
        return new(row.Id, row.Consumed ? "Completed" : row.ExpiresAt <= Now ? "Expired" : b is null ? "Pending" : "Claimed",
            a.Email, b?.Email, a.AccountType.ToString(), row.ExpiresAt, HttpContract.VersionToken(row.Version), code);
    }
}
