using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using System.Security.Cryptography;
using System.Text;

namespace Sensei.Host.Administration;

public sealed record UserAccessRequest(StaffRole Role, bool Suspended, bool Banned, DateTimeOffset? BanUntil, string Reason, bool RevokeSessions = false);
public sealed record AdminUser(Guid Id, string Email, string DisplayName, DateTimeOffset CreatedAt, StaffRole Role,
    bool Suspended, bool Banned, DateTimeOffset? BanUntil, string Reason, string VersionToken);

public sealed class AdminUsers(SenseiDbContext db, ITransactionRunner tx, IStaffAudit audit, UserManager<LoginAccount> users, TimeProvider clock)
{
    public async Task<AdminUser[]> List(string? search, CancellationToken ct)
    {
        var profiles = db.Set<UserAccount>().AsNoTracking().Where(p => db.Set<LoginAccount>().Any(a => a.Id == p.Id));
        if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLowerInvariant(); profiles = profiles.Where(x => x.Email.Contains(term) || x.DisplayName.ToLower().Contains(term)); }
        var now = clock.GetUtcNow();
        var rows = await (from p in profiles join a in db.Set<AccountAccess>().AsNoTracking() on p.Id equals a.OwnerId into access
            from a in access.DefaultIfEmpty() orderby p.CreatedAt descending
            select new { p.Id, p.Email, p.DisplayName, p.CreatedAt, Access = a }).ToArrayAsync(ct);
        return rows.Select(x => new AdminUser(x.Id, x.Email, x.DisplayName, x.CreatedAt, x.Access?.Role ?? StaffRole.Learner,
            x.Access?.Suspended ?? false, x.Access is { Banned: true } a && (a.BanUntil is null || a.BanUntil > now),
            x.Access?.BanUntil, x.Access?.Reason ?? "", HttpContract.VersionToken(x.Access?.Version ?? 1))).ToArray();
    }
    public Task<AdminUser> Change(Guid id, int version, UserAccessRequest body, CancellationToken ct) => tx.RunAsync(async () =>
    {
        if (!Enum.IsDefined(body.Role) || body.Reason is null || body.Reason.Length > 2000) throw new ArgumentException("Invalid account access fields.");
        var now = clock.GetUtcNow();
        if (body.Banned && body.BanUntil is { } until && until <= now) throw new ArgumentException("A timed ban must expire in the future.");
        await tx.LockAsync("administration:accounts", ct);
        var profile = await db.Set<UserAccount>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new ResourceNotFoundException();
        var login = await users.FindByIdAsync(id.ToString()) ?? throw new ResourceNotFoundException();
        var access = await db.Set<AccountAccess>().SingleOrDefaultAsync(x => x.OwnerId == id, ct);
        if ((access?.Version ?? 1) != version) throw new ConcurrencyConflictException("Reload this account before changing access.");
        if (access is null) { access = new AccountAccess { OwnerId = id }; db.Add(access); }
        var oldRole = access.Role;
        var oldSuspended = access.Suspended;
        var oldBanned = access.Banned && (access.BanUntil is null || access.BanUntil > now);
        var oldUntil = access.BanUntil;
        var oldReason = access.Reason;
        var willBlock = body.Suspended || body.Banned;
        if (oldRole == StaffRole.Admin && (body.Role != StaffRole.Admin || willBlock) &&
            !await db.Set<AccountAccess>().AnyAsync(x => x.OwnerId != id && x.Role == StaffRole.Admin && !x.Suspended && (!x.Banned || x.BanUntil != null && x.BanUntil <= now), ct))
            throw new ApiContractException("last_administrator", 409, "Keep an active administrator", "Assign another active Admin before removing or blocking the last one.");
        access.Role = body.Role; access.Suspended = body.Suspended; access.Banned = body.Banned;
        access.BanUntil = body.Banned ? body.BanUntil?.ToUniversalTime() : null; access.Reason = body.Reason.Trim(); access.Version++;
        if (oldRole != body.Role) await audit.Record("RoleChanged", "User", id, profile.DisplayName, $"{oldRole} → {body.Role}", ct);
        if (oldSuspended != body.Suspended) await audit.Record(body.Suspended ? "AccountSuspended" : "AccountReactivated", "User", id, profile.DisplayName, body.Reason, ct);
        var banChanged = oldBanned != body.Banned || body.Banned && oldUntil != access.BanUntil;
        if (banChanged) await audit.Record(body.Banned ? "AccountBanned" : "AccountUnbanned", "User", id, profile.DisplayName,
            body.Banned ? $"{(access.BanUntil is { } end ? "Until " + end.ToString("O") : "Indefinite")}. {body.Reason}" : body.Reason, ct);
        if (oldReason != access.Reason) await audit.Record("AccessReasonUpdated", "User", id, profile.DisplayName, access.Reason, ct);
        if (body.RevokeSessions || oldRole != body.Role || oldSuspended != body.Suspended || banChanged)
        {
            var result = await users.UpdateSecurityStampAsync(login);
            if (!result.Succeeded) throw new ConcurrencyConflictException("Account access changed. Reload and try again.");
            await audit.Record("SessionsRevoked", "User", id, profile.DisplayName, "Browser, mobile, and local-agent sessions must authenticate again.", ct);
        }
        return new AdminUser(id, profile.Email, profile.DisplayName, profile.CreatedAt, access.Role, access.Suspended, body.Banned,
            access.BanUntil, access.Reason, HttpContract.VersionToken(access.Version));
    }, ct);
}

public static class AdminBootstrap
{
    public static async Task Create(WebApplication app, string email, string credentialsPath)
    {
        if (string.IsNullOrWhiteSpace(credentialsPath)) throw new ArgumentException("An explicit --admin-credentials path is required.");
        if (!System.Net.Mail.MailAddress.TryCreate(email, out _) || email.Length > 256) throw new ArgumentException("A valid account email is required.");
        var path = Path.GetFullPath(credentialsPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
        if (await users.FindByEmailAsync(email.Trim()) is not null) throw new InvalidOperationException("This account already exists. Use --admin-bootstrap to promote it without replacing its credentials.");
        var password = "Aa1!" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var profile = UserAccount.Create(email, "Sensei administrator", "en", "en", "Europe/Minsk", DateTimeOffset.UtcNow);
            db.Add(profile);
            var account = new LoginAccount { Id = profile.Id, UserName = profile.Email, Email = profile.Email };
            var result = await users.CreateAsync(account, password);
            if (!result.Succeeded) throw new InvalidOperationException("The dedicated administrator account could not be created.");
            db.Add(new AccountAccess { OwnerId = profile.Id, Role = StaffRole.Admin });
            db.Add(new AdminAuditEntry { Actor = "Trusted host provisioning", ActorId = profile.Id, Scope = "UserAccess", Action = "AdminCreated",
                TargetType = "User", TargetId = profile.Id, Target = profile.Email, Details = "Dedicated local administrator provisioned by explicit host command.", RecordedAt = DateTimeOffset.UtcNow });
            await db.CommitAsync(default);
            var adminUrl = app.Configuration["SENSEI_ADMIN_URL"] ?? "http://localhost:5175";
            var text = $"Sensei++ administration\nAdmin URL: {adminUrl}\nEmail: {profile.Email}\nPassword: {password}\nCreated (UTC): {DateTimeOffset.UtcNow:O}\n\nKeep this local credentials file private.\n";
            await file.WriteAsync(Encoding.UTF8.GetBytes(text)); await file.FlushAsync(); file.Flush(flushToDisk: true);
            await transaction.CommitAsync();
        }
        catch { await file.DisposeAsync(); File.Delete(path); throw; }
        Console.WriteLine($"Dedicated Admin account created. Credentials saved to {path}.");
    }

    public static async Task Run(WebApplication app, string email)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
        var account = await users.FindByEmailAsync(email.Trim()) ?? throw new InvalidOperationException("Register the explicitly selected account before granting Admin access.");
        var tx = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
        await tx.RunAsync(async () =>
        {
            await tx.LockAsync("administration:accounts", default);
            var access = await db.Set<AccountAccess>().SingleOrDefaultAsync(x => x.OwnerId == account.Id);
            if (access?.IsBlocked(DateTimeOffset.UtcNow) == true) throw new InvalidOperationException("This account is restricted. Resolve its restriction before assigning Admin access.");
            if (access?.Role == StaffRole.Admin) return true;
            if (access is null) { access = new AccountAccess { OwnerId = account.Id }; db.Add(access); }
            access.Role = StaffRole.Admin; access.Version++;
            var result = await users.UpdateSecurityStampAsync(account);
            if (!result.Succeeded) throw new InvalidOperationException("Account changed during bootstrap; retry the host command.");
            db.Add(new AdminAuditEntry { Actor = "Trusted host bootstrap", ActorId = account.Id, Scope = "UserAccess", Action = "AdminBootstrapped",
                TargetType = "User", TargetId = account.Id, Target = email.Trim(), Details = "Explicit host command; existing sessions revoked.", RecordedAt = DateTimeOffset.UtcNow });
            return true;
        }, default);
        Console.WriteLine($"Admin access assigned to {email.Trim()}. Sign in again in the admin application.");
    }
}
