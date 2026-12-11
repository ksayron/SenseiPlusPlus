using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.GitLab;

public sealed record GitLabConfigInput(bool Enabled, string ClientId, string? ClientSecret, string? Instance = null);
public sealed record GitLabReviewInput(bool Approve, string Reason, int Version);
public sealed record GitLabConnectionView(string State, long? ProviderUserId, string Username, bool CorporateEmailMatched,
    DateTimeOffset? ConnectedAt, string LastError, int Version, bool Configured, string Instance, Guid InstanceId);
public sealed record GitLabConfigurationView(bool Enabled, string ClientId, bool HasSecret, string VersionToken, string? CallbackUrl, string Instance, bool InstanceLocked = false);
public sealed record GitLabPendingView(Guid OwnerId, string DisplayName, string Email, long? ProviderUserId, string Username, int Version);
public sealed record GitLabPermissionView(Guid RepositoryId, string Name, string Decision, string Error, DateTimeOffset? CheckedAt, DateTimeOffset? ExpiresAt, int Version);

public sealed partial class GitLabService(SenseiDbContext db, TransactionRunner tx, GitLabApi api, TimeProvider clock,
    IDataProtectionProvider protection, IConfiguration config, IHostEnvironment env, IStaffAudit audit)
{
    private IDataProtector Protector(Guid company, Guid owner, string purpose, Guid instanceId = default) => instanceId == Guid.Empty
        ? protection.CreateProtector("Sensei.GitLab.v1", company.ToString(), owner.ToString(), purpose)
        : protection.CreateProtector("Sensei.GitLab.v2", company.ToString(), owner.ToString(), instanceId.ToString(), purpose);
    private DateTimeOffset Now => clock.GetUtcNow();
    private static ApiContractException Error(string code, int status = 409) => new("gitlab_" + code, status, "GitLab connection failed", "GitLab: " + code);
    // Database advisory locks serialize refresh and connection mutations across host processes.
    private Task<T> Run<T>(Guid company, Func<Task<T>> body, CancellationToken ct) => tx.RunAsync(async () =>
    { await tx.LockAsync($"gitlab:{company}", ct); return await body(); }, ct);
    private async Task<UserAccount> Work(Guid owner, Guid company, CancellationToken ct)
    {
        var account = await db.Set<UserAccount>().SingleOrDefaultAsync(x => x.Id == owner && x.OrganizationId == company && x.AccountType == AccountType.Work, ct);
        if (account is null || await StaffAccess.IsBlocked(db, owner, Now, ct)) throw new ResourceNotFoundException();
        return account;
    }
    private async Task Manager(Guid actor, Guid company, CancellationToken ct)
    {
        await Work(actor, company, ct);
        if (!await db.Set<OrganizationManager>().AnyAsync(x => x.OrganizationId == company && x.OwnerId == actor, ct)) throw new AccessDeniedException();
    }
    public async Task<GitLabConfigurationView> Configuration(Guid actor, Guid company, CancellationToken ct, Guid instanceId = default)
    {
        await Manager(actor, company, ct);
        var row = await db.Set<GitLabConfiguration>().AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId, ct);
        return new(row?.Enabled ?? false, row?.ClientId ?? "", row?.ProtectedSecret.Length > 0,
            HttpContract.VersionToken(row?.Version ?? 1), Callback(company), row?.Instance ?? GitLabApi.Origin, row is not null);
    }
    public Task<int> Configure(Guid actor, Guid company, GitLabConfigInput input, int version, CancellationToken ct, Guid instanceId = default) => Run(company, async () =>
    {
        await Manager(actor, company, ct);
        if (input.ClientId is null || input.ClientId.Length > 256 || input.ClientId.Any(char.IsControl) || input.ClientSecret?.Length > 4096) throw new ArgumentException("Invalid GitLab client configuration.");
        var row = await db.Set<GitLabConfiguration>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId, ct);
        if ((row?.Version ?? 1) != version) throw new ConcurrencyConflictException("Reload GitLab configuration and retry.");
        var creating = row is null;
        if (row is null) { row = new() { OrganizationId = company, InstanceId = instanceId }; db.Add(row); }
        var origin = GitLabApi.NormalizeInstance(input.Instance ?? row.Instance);
        if (!creating && row.Instance != origin) throw Error("instance_immutable", 400);
        if (instanceId == Guid.Empty && origin != GitLabApi.Origin) throw Error("default_instance_immutable", 400);
        if (await db.Set<GitLabConfiguration>().AnyAsync(x => x.OrganizationId == company && x.InstanceId != instanceId && x.Instance == origin, ct)) throw Error("instance_already_configured", 400);
        var clientId = input.ClientId.Trim();
        var replaceSecret = !string.IsNullOrWhiteSpace(input.ClientSecret);
        if (!creating && row.Enabled == input.Enabled && row.ClientId == clientId && !replaceSecret)
            return row.Version;

        row.Instance = origin;
        if (replaceSecret) row.ProtectedSecret = Protector(company, Guid.Empty, "client", instanceId).Protect(input.ClientSecret!);
        if (input.Enabled && (clientId.Length == 0 || row.ProtectedSecret.Length == 0 || Callback(company) is null)) throw Error("configuration_required", 400);
        row.Enabled = input.Enabled; row.ClientId = clientId; row.Version++;
        foreach (var connection in await db.Set<GitLabConnection>().Where(x => x.OrganizationId == company && x.InstanceId == instanceId).ToArrayAsync(ct))
            Disable(connection, "configuration_changed");
        await audit.Record("GitLabConfigurationChanged", "Organization", company, row.Instance, $"enabled={row.Enabled}; version={row.Version}", ct);
        return row.Version;
    }, ct);

    public string? Callback(Guid company)
    {
        var value = config["GitLab:PublicOrigin"] ?? config["Authentication:External:PublicOrigin"];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var origin) || origin.UserInfo.Length != 0 || origin.AbsolutePath != "/" || origin.Query.Length != 0 || origin.Fragment.Length != 0 ||
            origin.Scheme != "https" && !((env.IsDevelopment() || env.IsEnvironment("Testing")) && origin.IsLoopback && origin.Scheme == "http")) return null;
        return origin.GetLeftPart(UriPartial.Authority) + $"/api/v1/organizations/{company}/gitlab/callback";
    }
    public async Task<Guid> CallbackInstance(Guid owner, Guid company, string state, CancellationToken ct)
    {
        await Work(owner, company, ct);
        return await db.Set<GitLabFlow>().AsNoTracking().Where(x => x.Id == state && x.OrganizationId == company && x.OwnerId == owner).Select(x => x.InstanceId).SingleOrDefaultAsync(ct);
    }
    public async Task<GitLabConnectionView> Status(Guid owner, Guid company, CancellationToken ct, Guid instanceId = default)
    {
        await Work(owner, company, ct);
        var row = await db.Set<GitLabConnection>().AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId && x.OwnerId == owner, ct);
        var configured = Callback(company) is not null && await db.Set<GitLabConfiguration>().AnyAsync(x => x.OrganizationId == company && x.InstanceId == instanceId && x.Enabled, ct);
        return new(row?.State ?? "Disconnected", row?.ProviderUserId, row?.Username ?? "", row?.CorporateEmailMatched ?? false, row?.ConnectedAt, row?.LastError ?? "", row?.Version ?? 0, configured, row?.Instance ?? (await db.Set<GitLabConfiguration>().AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId, ct))?.Instance ?? GitLabApi.Origin, instanceId);
    }
    private static string Random() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public Task<(string Id, string Binding, string Redirect)> Start(Guid owner, Guid company, CancellationToken ct, Guid instanceId = default) => Run(company, async () =>
    {
        await Work(owner, company, ct);
        var settings = await db.Set<GitLabConfiguration>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId && x.Enabled, ct) ?? throw Error("configuration_required", 400);
        api.Instance = settings.Instance;
        var callback = Callback(company) ?? throw Error("configuration_required", 400);
        var login = await db.Set<LoginAccount>().AsNoTracking().SingleAsync(x => x.Id == owner, ct);
        var row = await db.Set<GitLabConnection>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId && x.OwnerId == owner, ct);
        if (row is not null && MappingRejected(row)) throw Error("mapping_rejected", 403);
        if (row is null) { row = new() { OrganizationId = company, InstanceId = instanceId, OwnerId = owner }; db.Add(row); }
        row.Instance = settings.Instance;
        row.Version++; // Invalidates older callbacks and grants before replacing credentials.
        var id = Random(); var binding = Random(); var verifier = Random();
        db.Add(new GitLabFlow { Id = id, OrganizationId = company, InstanceId = instanceId, OwnerId = owner, ConnectionVersion = row.Version, ConfigurationVersion = settings.Version,
            SecurityStamp = login.SecurityStamp ?? "", BindingHash = Hash(binding), ProtectedVerifier = Protector(company, owner, "flow", instanceId).Protect(verifier), ExpiresAt = Now.AddMinutes(10) });
        // Bound the one-time flow store without extending outstanding authorizations.
        await db.Set<GitLabFlow>().Where(x => x.OrganizationId == company && x.InstanceId == instanceId && x.ExpiresAt < Now).ExecuteDeleteAsync(ct);
        return (id, binding, api.Authorize(settings.ClientId, callback, id, WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))));
    }, ct);

    public Task<string> Complete(Guid owner, Guid company, string state, string? binding, string? code, string? providerError, CancellationToken ct) => Run(company, async () =>
    {
        await Work(owner, company, ct);
        if (state.Length != 43 || binding?.Length != 43) return "callback_invalid";
        var flow = await db.Set<GitLabFlow>().SingleOrDefaultAsync(x => x.Id == state && x.OrganizationId == company && x.OwnerId == owner, ct);
        if (flow is null || flow.ConsumedAt is not null || flow.ExpiresAt <= Now ||
            !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(flow.BindingHash), Convert.FromHexString(Hash(binding)))) return "callback_invalid";
        var instanceId = flow.InstanceId;
        var row = await db.Set<GitLabConnection>().SingleAsync(x => x.OrganizationId == company && x.OwnerId == owner && x.InstanceId == instanceId, ct);
        var settings = await db.Set<GitLabConfiguration>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId && x.Enabled, ct);
        var login = await db.Set<LoginAccount>().AsNoTracking().SingleAsync(x => x.Id == owner, ct);
        flow.ConsumedAt = Now;
        if (row.Version != flow.ConnectionVersion || settings?.Version != flow.ConfigurationVersion || login.SecurityStamp != flow.SecurityStamp) return "callback_invalid";
        if (!string.IsNullOrEmpty(providerError)) return "cancelled";
        if (string.IsNullOrEmpty(code) || code.Length > 4096) return "callback_invalid";
        api.Instance = settings!.Instance;
        try
        {
            var tokens = await api.Token(settings.ClientId, Protector(company, Guid.Empty, "client", instanceId).Unprotect(settings.ProtectedSecret),
                new() { ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Callback(company)!, ["code_verifier"] = Protector(company, owner, "flow", instanceId).Unprotect(flow.ProtectedVerifier) }, ct);
            var identity = await api.Identity(tokens.AccessToken, ct);
            if (!identity.Active || identity.Id <= 0) return "identity_inactive";
            if (MappingRejected(row)) return "mapping_rejected";
            if (row.ProviderUserId is { } previous && previous != identity.Id || await db.Set<GitLabConnection>().AnyAsync(x => x.OrganizationId == company && x.InstanceId == instanceId && x.ProviderUserId == identity.Id && x.OwnerId != owner, ct))
                return "identity_conflict";
            row.ProviderUserId = identity.Id; row.Username = identity.Username;
            row.CorporateEmailMatched = false; // Legacy display metadata; new OAuth links do not read private addresses.
            // This browser-bound OAuth exchange proves control of both accounts. A verified GitLab
            // ID, not a mutable name or an email match, identifies this owner's provider account.
            row.State = "Connected";
            row.ProtectedTokens = Protector(company, owner, "tokens", instanceId).Protect(JsonSerializer.Serialize(tokens));
            row.TokenExpiresAt = tokens.ExpiresAt; row.ConnectedAt = Now; row.LastError = ""; row.Version++;
            await audit.Record("GitLabAccountConnected", "Organization", company, row.Instance, $"owner={owner}; providerUser={identity.Id}; mapping={row.State}", ct);
            return "connected";
        }
        catch (Exception ex) when (RemoteFailure(ex, ct)) { row.LastError = FailureCode(ex); return row.LastError; }
    }, ct);

    public async Task<GitLabPendingView[]> Pending(Guid actor, Guid company, CancellationToken ct, Guid instanceId = default)
    {
        await Manager(actor, company, ct);
        return await (from connection in db.Set<GitLabConnection>().AsNoTracking() join user in db.Set<UserAccount>() on connection.OwnerId equals user.Id
            where connection.OrganizationId == company && connection.InstanceId == instanceId && user.OrganizationId == company && connection.State == "PendingReview"
            select new GitLabPendingView(connection.OwnerId, user.DisplayName, user.Email, connection.ProviderUserId, connection.Username, connection.Version)).ToArrayAsync(ct);
    }
    public Task<bool> Review(Guid actor, Guid company, Guid owner, GitLabReviewInput input, CancellationToken ct, Guid instanceId = default) => Run(company, async () =>
    {
        await Manager(actor, company, ct); await Work(owner, company, ct);
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000 || input.Reason.Any(c => char.IsControl(c))) throw new ArgumentException("A review reason of up to 1000 characters is required.");
        var row = await db.Set<GitLabConnection>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId && x.OwnerId == owner, ct) ?? throw new ResourceNotFoundException();
        if (row.Version != input.Version) throw new ConcurrencyConflictException("Reload pending GitLab mappings and retry.");
        if (row.State != "PendingReview" || row.ProviderUserId is null || row.ProtectedTokens.Length == 0) throw Error("mapping_not_pending");
        if (input.Approve) { row.State = "Connected"; row.Version++; } else Disable(row, "mapping_rejected");
        await audit.Record(input.Approve ? "GitLabMappingApproved" : "GitLabMappingRejected", "Organization", company, row.Instance,
            $"owner={owner}; providerUser={row.ProviderUserId}; reason={input.Reason.Trim()}", ct);
        return true;
    }, ct);
    public Task<bool> Disconnect(Guid owner, Guid company, CancellationToken ct, Guid instanceId = default) => Run(company, async () =>
    {
        await Work(owner, company, ct);
        var row = await db.Set<GitLabConnection>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId && x.OwnerId == owner, ct);
        if (row is null) return true;
        var revoked = false;
        var settings = await db.Set<GitLabConfiguration>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instanceId, ct);
        if (settings is not null) api.Instance = settings.Instance;
        try
        {
            if (row.ProtectedTokens.Length > 0 && settings is not null)
                revoked = await api.Revoke(settings.ClientId, Protector(company, Guid.Empty, "client", instanceId).Unprotect(settings.ProtectedSecret), Tokens(row).AccessToken, ct);
        }
        catch (Exception ex) when (RemoteFailure(ex, ct)) { revoked = false; }
        Disable(row, revoked ? "" : "revocation_unconfirmed"); if (!MappingRejected(row)) row.State = "Disconnected";
        await audit.Record("GitLabAccountDisconnected", "Organization", company, row.Instance, $"owner={owner}; providerRevocationConfirmed={revoked}", ct);
        return revoked;
    }, ct);
    private static bool MappingRejected(GitLabConnection row) => row.LastError == "mapping_rejected" || row.State == "Rejected";
    private void Disable(GitLabConnection row, string error)
    {
        var rejected = error == "mapping_rejected" || MappingRejected(row);
        row.State = rejected ? "Rejected" : "ReconnectRequired"; row.ProtectedTokens = ""; row.TokenExpiresAt = null;
        row.LastError = rejected ? "mapping_rejected" : error; row.Version++;
    }
    private GitLabTokens Tokens(GitLabConnection row) => JsonSerializer.Deserialize<GitLabTokens>(Protector(row.OrganizationId, row.OwnerId, "tokens", row.InstanceId).Unprotect(row.ProtectedTokens))!;
    private static bool RemoteFailure(Exception ex, CancellationToken ct) => ex is GitLabRemoteException or HttpRequestException or JsonException or CryptographicException or KeyNotFoundException or InvalidOperationException or FormatException || ex is OperationCanceledException && !ct.IsCancellationRequested;
    private static string FailureCode(Exception ex) => ex is GitLabRemoteException remote ? remote.Code : "provider_unavailable";

    private static GitLabConfiguration? SelectConfiguration(GitLabConfiguration[] configurations, string? remote)
    {
        if (remote is null) return null;
        var candidates = configurations.Where(x => GitLabApi.RepositoryPath(remote, x.Instance) is not null).OrderByDescending(x => x.Instance.Length).ToArray();
        return remote.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? candidates.FirstOrDefault() : candidates.Length == 1 ? candidates[0] : null;
    }

    // Presence of an enabled configuration alone never creates a repository grant.
    internal async Task<IReadOnlySet<Guid>> Managed(Guid company, IReadOnlyCollection<Guid> candidates, CancellationToken ct)
    {
        if (candidates.Count == 0) return new HashSet<Guid>();
        var ids = candidates.ToArray();
        var pins = await (from pin in db.Set<GitLabRepositoryIdentity>().AsNoTracking()
            join r in db.Set<RegisteredRepository>().AsNoTracking() on pin.RepositoryId equals r.Id
            where pin.OrganizationId == company && r.OrganizationId == company && ids.Contains(r.Id) && pin.ProviderProjectId > 0
            select new { r.Id, r.Remote, pin.InstanceId }).ToArrayAsync(ct);
        if (pins.Length == 0) return new HashSet<Guid>();
        var settings = await db.Set<GitLabConfiguration>().AsNoTracking().Where(x => x.OrganizationId == company && x.Enabled).ToArrayAsync(ct);
        return pins.Where(x => SelectConfiguration(settings, x.Remote)?.InstanceId == x.InstanceId).Select(x => x.Id).ToHashSet();
    }

    public Task<ExternalRepositoryDecision> Permission(Guid company, Guid owner, Guid repository, bool force, CancellationToken ct) => Run(company, async () =>
    {
        await Work(owner, company, ct);
        var registered = await db.Set<RegisteredRepository>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == repository && x.OrganizationId == company, ct);
        var configurations = await db.Set<GitLabConfiguration>().AsNoTracking().Where(x => x.OrganizationId == company && x.Enabled).ToArrayAsync(ct);
        var settings = SelectConfiguration(configurations, registered?.Remote);
        if (settings is null) return configurations.Length == 0 ? ExternalRepositoryDecision.Unknown : ExternalRepositoryDecision.Denied;
        api.Instance = settings.Instance;
        var connection = await db.Set<GitLabConnection>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.OwnerId == owner && x.InstanceId == settings.InstanceId, ct);
        // A sync can check several repositories in one request; re-read after each acquired
        // lock so an intervening disconnect/configuration change cannot leave tracked tokens usable.
        if (connection is not null) await db.Entry(connection).ReloadAsync(ct);
        if (settings is null || connection?.State != "Connected" || connection.Instance != settings.Instance || connection.ProviderUserId is null || registered is null) return ExternalRepositoryDecision.Unknown;
        var path = GitLabApi.RepositoryPath(registered.Remote, settings.Instance);
        if (path is null) return ExternalRepositoryDecision.Denied;
        var cached = await db.Set<GitLabPermission>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.OwnerId == owner && x.RepositoryId == repository, ct);
        if (cached is not null) await db.Entry(cached).ReloadAsync(ct);
        if (!force && cached is not null && cached.InstanceId == settings.InstanceId && cached.ConnectionVersion == connection.Version && cached.ConfigurationVersion == settings.Version && cached.CheckedAt <= Now && cached.ExpiresAt > Now)
            return Enum.Parse<ExternalRepositoryDecision>(cached.Decision);
        if (cached is null) { cached = new() { OrganizationId = company, OwnerId = owner, RepositoryId = repository }; db.Add(cached); }
        var decision = ExternalRepositoryDecision.Unknown; var error = "";
        try
        {
            var tokens = Tokens(connection);
            if (tokens.ExpiresAt <= Now.AddSeconds(30))
            {
                tokens = await api.Token(settings.ClientId, Protector(company, Guid.Empty, "client", settings.InstanceId).Unprotect(settings.ProtectedSecret),
                    new() { ["grant_type"] = "refresh_token", ["refresh_token"] = tokens.RefreshToken }, ct);
                connection.ProtectedTokens = Protector(company, owner, "tokens", settings.InstanceId).Protect(JsonSerializer.Serialize(tokens)); connection.TokenExpiresAt = tokens.ExpiresAt;
            }
            var capability = await api.Capability(tokens.AccessToken, path, connection.ProviderUserId.Value, ct);
            var identity = await db.Set<GitLabRepositoryIdentity>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.RepositoryId == repository, ct);
            var remoteMatches = capability.Member && capability.DownloadCode && capability.Active && capability.UserId == connection.ProviderUserId && await api.RemoteMatches(capability.ProjectId, registered.Remote, tokens.AccessToken, ct);
            if (identity is null && remoteMatches) db.Add(new GitLabRepositoryIdentity { OrganizationId = company, RepositoryId = repository, InstanceId = settings.InstanceId, ProviderProjectId = capability.ProjectId });
            decision = remoteMatches && (identity is null || identity.InstanceId == settings.InstanceId && identity.ProviderProjectId == capability.ProjectId) && capability.Member && capability.DownloadCode && capability.Active && capability.UserId == connection.ProviderUserId
                ? ExternalRepositoryDecision.Allowed : ExternalRepositoryDecision.Denied;
            if (decision == ExternalRepositoryDecision.Denied) error = "permission_denied";
        }
        catch (Exception ex) when (RemoteFailure(ex, ct))
        {
            error = FailureCode(ex);
            if (ex is GitLabRemoteException { CredentialsInvalid: true } || ex is CryptographicException) Disable(connection, error);
            if (ex is GitLabRemoteException { Code: "permission_denied" }) decision = ExternalRepositoryDecision.Denied;
        }
        cached.InstanceId = settings.InstanceId; cached.Decision = decision.ToString(); cached.Error = error; cached.ConnectionVersion = connection.Version; cached.ConfigurationVersion = settings.Version;
        // Unknown never retains an older Allowed timestamp, including after a forced synchronization.
        cached.CheckedAt = Now; cached.ExpiresAt = decision == ExternalRepositoryDecision.Unknown ? Now : Now.AddMinutes(5); cached.Version++;
        connection.LastError = error;
        return decision;
    }, ct);

    // Roster reads validate stored verification, but never refresh another employee's tokens
    // or contact GitLab. Only the existing permission check/sync paths can verify access.
    public Task<ExternalRepositoryPermission> InspectPermission(Guid company, Guid owner, Guid repository, CancellationToken ct) => Run(company, async () =>
    {
        await Work(owner, company, ct);
        var registered = await db.Set<RegisteredRepository>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == repository && x.OrganizationId == company, ct);
        var configurations = await db.Set<GitLabConfiguration>().AsNoTracking().Where(x => x.OrganizationId == company && x.Enabled).ToArrayAsync(ct);
        var settings = SelectConfiguration(configurations, registered?.Remote);
        var source = settings?.Instance == GitLabApi.Origin ? "GitLab.com" : settings?.Instance ?? "GitLab";
        if (registered is null) return new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, source, "verification_required");
        if (settings is null) return configurations.Length == 0
            ? new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, source, "provider_not_configured")
            : new ExternalRepositoryPermission(ExternalRepositoryDecision.Denied, source, "unsupported_repository");
        var connection = await db.Set<GitLabConnection>().AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == company && x.OwnerId == owner && x.InstanceId == settings.InstanceId, ct);
        if (connection?.State != "Connected" || connection.Instance != settings.Instance || connection.ProviderUserId is null)
            return new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, source, "connection_required");
        if (registered is null) return new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, source, "verification_required");
        if (GitLabApi.RepositoryPath(registered.Remote, settings.Instance) is null)
            return new ExternalRepositoryPermission(ExternalRepositoryDecision.Denied, source, "unsupported_repository");
        var cached = await db.Set<GitLabPermission>().AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == company && x.OwnerId == owner && x.RepositoryId == repository, ct);
        if (cached is null || cached.InstanceId != settings.InstanceId || cached.ConnectionVersion != connection.Version || cached.ConfigurationVersion != settings.Version || cached.CheckedAt > Now)
            return new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, source, "verification_required");
        if (cached.Decision == nameof(ExternalRepositoryDecision.Unknown))
            return new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, source, "provider_unavailable", cached.CheckedAt);
        if (cached.CheckedAt is null || cached.ExpiresAt is null || cached.ExpiresAt <= Now)
            return new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, source, "verification_expired", cached.CheckedAt, cached.ExpiresAt);
        var decision = cached.Decision == nameof(ExternalRepositoryDecision.Allowed) ? ExternalRepositoryDecision.Allowed : ExternalRepositoryDecision.Denied;
        return new ExternalRepositoryPermission(decision, source, decision == ExternalRepositoryDecision.Denied ? "permission_denied" : "", cached.CheckedAt, cached.ExpiresAt);
    }, ct);

    public async Task<GitLabPermissionView[]> Synchronize(Guid owner, Guid company, CancellationToken ct)
    {
        await Work(owner, company, ct);
        var candidates = await (from link in db.Set<ProjectRepository>()
            join member in db.Set<ProjectMembership>() on link.ProjectId equals member.ProjectId
            where link.OrganizationId == company && member.OwnerId == owner && (member.Role == ProjectRole.Lead || member.Role == ProjectRole.Developer)
            select new { link.RepositoryId, Assigned = db.Set<RepositoryAssignment>().Any(a => a.OrganizationId == company &&
                a.ProjectId == link.ProjectId && a.RepositoryId == link.RepositoryId && a.OwnerId == owner) }).ToArrayAsync(ct);
        var managed = await Managed(company, candidates.Select(x => x.RepositoryId).Distinct().ToArray(), ct);
        var ids = candidates.Where(x => x.Assigned || managed.Contains(x.RepositoryId)).Select(x => x.RepositoryId).Distinct().ToArray();
        foreach (var id in ids) await Permission(company, owner, id, true, ct);
        return await (from permission in db.Set<GitLabPermission>().AsNoTracking() join repository in db.Set<RegisteredRepository>() on permission.RepositoryId equals repository.Id
            where permission.OrganizationId == company && permission.OwnerId == owner && ids.Contains(permission.RepositoryId)
            select new GitLabPermissionView(permission.RepositoryId, repository.Name, permission.Decision, permission.Error, permission.CheckedAt, permission.ExpiresAt, permission.Version)).ToArrayAsync(ct);
    }
}

// Isolate commits from callers' transactions: refresh token rotation cannot be rolled back
// by a subsequent denied project assignment. Never resolves another employee's token.
public sealed class GitLabRepositoryPermissions(IServiceScopeFactory scopes) : IExternalRepositoryPermissions
{
    public async Task<IReadOnlySet<Guid>> ManagedAsync(Guid organization, IReadOnlyCollection<Guid> candidates, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GitLabService>().Managed(organization, candidates, ct);
    }
    public async Task<ExternalRepositoryPermission> InspectAsync(Guid organization, Guid owner, Guid repository, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GitLabService>().InspectPermission(organization, owner, repository, ct);
    }
    public async Task<ExternalRepositoryDecision> ReadAsync(Guid organization, Guid owner, Guid repository, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GitLabService>().Permission(organization, owner, repository, false, ct);
    }
}
