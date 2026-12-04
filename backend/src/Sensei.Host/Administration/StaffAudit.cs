using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;

namespace Sensei.Host.Administration;

public sealed class StaffAudit(SenseiDbContext db, IHttpContextAccessor http, TimeProvider clock) : IStaffAudit
{
    public async Task Record(string action, string targetType, Guid targetId, string target, string details, CancellationToken ct)
    {
        var owner = http.HttpContext?.User.Identity?.IsAuthenticated == true ? http.HttpContext.OwnerId() : Guid.Empty;
        var actor = await db.Set<UserAccount>().Where(x => x.Id == owner).Select(x => x.DisplayName).SingleOrDefaultAsync(ct);
        db.Add(new AdminAuditEntry { ActorId = owner, Actor = actor ?? "Trusted host", Scope = targetType is "User" or "Organization" ? "UserAccess" : "Content",
            Action = action, TargetType = targetType, TargetId = targetId, Target = target, Details = details.Length > 4000 ? details[..4000] : details, RecordedAt = clock.GetUtcNow() });
    }
}
