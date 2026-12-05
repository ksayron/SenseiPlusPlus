using Sensei.Host.Administration;
using Sensei.Modules.Organizations.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Sensei.Host.Authentication;

public sealed class OrganizationAccountAccess(StaffAccess access, SenseiDbContext db) : IOrganizationAccountAccess
{
    public async Task<bool> ActiveAsync(Guid owner, CancellationToken ct) => !await access.Blocked(owner, ct);
    public Task<Guid?> OrganizationAsync(Guid owner, CancellationToken ct) => db.Set<UserAccount>()
        .Where(x => x.Id == owner && x.AccountType == AccountType.Work).Select(x => x.OrganizationId).SingleOrDefaultAsync(ct);
    public async Task<IReadOnlyCollection<EmployeeView>> EmployeesAsync(Guid organization, CancellationToken ct) => await db.Set<UserAccount>()
        .Where(x => x.OrganizationId == organization && x.AccountType == AccountType.Work).OrderBy(x => x.Id)
        .Select(x => new EmployeeView(x.Id, x.DisplayName, x.Email)).ToArrayAsync(ct);
}
