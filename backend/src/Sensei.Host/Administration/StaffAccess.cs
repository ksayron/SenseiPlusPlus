using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Authentication;

namespace Sensei.Host.Administration;

public sealed record StaffRequirement(StaffRole MinimumRole) : IAuthorizationRequirement;

public sealed class StaffAccess(SenseiDbContext db, TimeProvider clock, IHostEnvironment env, IConfiguration config)
{
    public const string TestRoleClaim = "sensei:test-staff-role";
    public Task<bool> Blocked(Guid owner, CancellationToken ct = default)
        => IsBlocked(db, owner, clock.GetUtcNow(), ct);
    public static async Task<bool> IsBlocked(SenseiDbContext db, Guid owner, DateTimeOffset now, CancellationToken ct = default)
    {
        return await db.Set<AccountAccess>().AnyAsync(x => x.OwnerId == owner &&
            (x.Suspended || x.Banned && (x.BanUntil == null || x.BanUntil > now)), ct) ||
            await db.Set<Sensei.Host.AccountLinks.WorkOffboarding>().AnyAsync(x => x.OwnerId == owner, ct);
    }
    public async Task<StaffRole> Role(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        // Only the opt-in, test-assembly authentication handler can supply this claim.
        if (principal.Identity?.AuthenticationType == AuthenticationSetup.TestScheme && AuthenticationSetup.TestOwnersEnabled(env, config))
            return Enum.TryParse<StaffRole>(principal.FindFirstValue(TestRoleClaim), out var testRole) ? testRole : StaffRole.Learner;
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub"), out var id)) return StaffRole.Learner;
        if (await Blocked(id, ct)) return StaffRole.Learner;
        return await db.Set<AccountAccess>().Where(x => x.OwnerId == id).Select(x => x.Role).SingleOrDefaultAsync(ct);
    }
    public static async Task ValidateRequest(HttpContext c, RequestDelegate next)
    {
        if (c.User.Identity?.IsAuthenticated == true &&
            Guid.TryParse(c.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? c.User.FindFirstValue("sub"), out var id) &&
            await c.RequestServices.GetRequiredService<StaffAccess>().Blocked(id, c.RequestAborted))
        {
            if (c.User.Identity.AuthenticationType != AuthenticationSetup.TestScheme && !c.Items.ContainsKey(MobileAuthentication.ValidatedKey))
                await c.SignOutAsync(IdentityConstants.ApplicationScheme);
            await HttpContract.Problem(c, "account_restricted", 403, "Account access is restricted", "Contact an administrator or sign in again after the restriction expires.").ExecuteAsync(c);
            return;
        }
        await next(c);
    }
}

public sealed class StaffAuthorizationHandler(StaffAccess access) : AuthorizationHandler<StaffRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, StaffRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && await access.Role(context.User) >= requirement.MinimumRole)
            context.Succeed(requirement);
    }
}
