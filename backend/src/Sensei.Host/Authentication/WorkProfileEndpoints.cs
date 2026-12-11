using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;

namespace Sensei.Host.Authentication;

public sealed record WorkProfileResource(string DisplayName, string? Avatar, string VersionToken);
public sealed record UpdateWorkProfileRequest(string? DisplayName, string? Avatar);

internal static class WorkProfileEndpoints
{
    internal static void MapWorkProfile(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/work/me").WithTags("Work profile")
            .RequireAuthorization().WithMetadata(new WorkAccountEndpoint());
        group.MapGet("/profile", async (HttpContext c, SenseiDbContext db, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            var account = await Scope(db, c.OwnerId()).AsNoTracking().SingleOrDefaultAsync(ct);
            return account is null ? HttpContract.NotFound(c) : Versioned(c, account);
        }).WithName("GetWorkProfile").Produces<WorkProfileResource>().ProducesProblem(403).ProducesProblem(404);

        group.MapPut("/profile", async ([FromHeader(Name = "If-Match")] string? ifMatch, UpdateWorkProfileRequest body,
            HttpContext c, SenseiDbContext db, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            var account = await Scope(db, c.OwnerId()).SingleOrDefaultAsync(ct);
            if (account is null) return HttpContract.NotFound(c);
            var version = HttpContract.RequireVersion(ifMatch);
            if (version != account.Version) throw new ConcurrencyConflictException("Work profile changed.");
            account.UpdateWorkProfile(body.DisplayName, body.Avatar, version);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { throw new ConcurrencyConflictException("Work profile changed."); }
            return Versioned(c, account);
        }).WithName("UpdateWorkProfile").Produces<WorkProfileResource>().ProducesProblem(400).ProducesProblem(403)
            .ProducesProblem(404).ProducesProblem(412).ProducesProblem(428);
    }

    private static IQueryable<UserAccount> Scope(SenseiDbContext db, Guid owner) =>
        db.Set<UserAccount>().Where(x => x.Id == owner && x.AccountType == AccountType.Work && x.OrganizationId != null);

    private static IResult Versioned(HttpContext c, UserAccount account) =>
        HttpContract.OkVersioned(c.Response,
            new WorkProfileResource(account.DisplayName, account.WorkAvatar, HttpContract.VersionToken(account.Version)), account.Version);
}
