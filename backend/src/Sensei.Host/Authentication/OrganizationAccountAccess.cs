using Sensei.Host.Administration;
using Sensei.Modules.Organizations.Application;

namespace Sensei.Host.Authentication;

public sealed class OrganizationAccountAccess(StaffAccess access) : IOrganizationAccountAccess
{
    public async Task<bool> ActiveAsync(Guid owner, CancellationToken ct) => !await access.Blocked(owner, ct);
}
