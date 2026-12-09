using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Interviews.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.Authentication;

public sealed class InterviewAccountAccess(SenseiDbContext db, StaffAccess staff) : IInterviewAccountAccess
{
    public async Task<bool> CanConductAsync(Guid owner, CancellationToken ct)
    {
        var account = await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == owner, ct);
        if (account is not { AccountType: AccountType.Work, OrganizationId: { } organization } || await staff.Blocked(owner, ct)) return false;
        return await db.Set<OrganizationManager>().AnyAsync(m => m.OrganizationId == organization && m.OwnerId == owner, ct) ||
            await db.Set<ProjectMembership>().AnyAsync(m => m.OrganizationId == organization && m.OwnerId == owner &&
                (m.Role == ProjectRole.Lead || m.Role == ProjectRole.Observer), ct);
    }

    public async Task<bool> OwnerIsInterviewerAsync(Guid owner, CancellationToken ct)
    {
        var account = await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == owner, ct);
        if (account is null || await staff.Blocked(owner, ct)) throw new UnauthorizedAccessException("Interview access is unavailable.");
        if (account.AccountType == AccountType.Personal) return false;
        if (!await CanConductAsync(owner, ct)) throw new UnauthorizedAccessException("A lead, observer, or organization manager role is required.");
        return true;
    }
}
