using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Infrastructure;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Sensei.Host.Authentication;

public sealed class MobileGrant
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public string AuthorizationId { get; set; } = "";
    public string SecurityStamp { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public bool Revoked { get; set; }
}

public sealed class MobileGrantMapping : IEntityTypeConfiguration<MobileGrant>
{
    public void Configure(EntityTypeBuilder<MobileGrant> b)
    {
        b.ToTable("mobile_grants", "identity");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.OwnerId, x.Id }).IsUnique();
        b.HasOne<LoginAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.SecurityStamp).HasMaxLength(256);
    }
}

public static class MobileAuthentication
{
    public const string ClientId = "sensei-mobile-android";
    public const string Audience = "sensei-mobile";
    public const string Callback = "com.senseiplusplus.mobile:/oauth/callback";
    public const string GrantClaim = "sensei:mobile-grant";
    public const string ProfileScope = "account:read";
    public const string ReadScope = "learning:read";
    public const string PracticeScope = "learning:practice";
    public const string SelectorScheme = "SenseiClient";
    public const string ValidatedKey = "sensei.mobile.validated";
    public static readonly string[] AllowedScopes = [Scopes.OpenId, Scopes.Profile, Scopes.OfflineAccess, ProfileScope, ReadScope, PracticeScope];

    // Explicit operation names, never a path-prefix exemption: authoring, AI, offline sync and administration stay cookie-only.
    public static readonly HashSet<string> ReadOperations = ["BrowseLearningTopics", "GetLearningTopic", "GetLearningMaterial", "ListLearningSessions", "GetLearningSession", "GetLearningSummary", "GetLearningItem", "GetAcknowledgedAssistance", "GetLearningAttempt", "GetPinnedAttemptRubric", "ListLearningActivity"];
    public static readonly HashSet<string> PracticeOperations = ["RecordMaterialView", "PreviewLearningSession", "StartLearningSession", "LearningSession_pause", "LearningSession_resume", "LearningSession_end", "LearningSession_advance", "SaveLearningDraft", "LearningItem_attempts", "LearningItem_self-reviews", "LearningItem_skip", "LearningItem_assistance"];

    public static async Task<bool> ValidGrant(ClaimsPrincipal principal, SenseiDbContext db, UserManager<LoginAccount> users, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.GetClaim(GrantClaim), out var id)) return false;
        var grant = await db.Set<MobileGrant>().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (grant is null || grant.Revoked || grant.ExpiresAt <= DateTimeOffset.UtcNow || principal.GetClaim(Claims.Subject) != grant.OwnerId.ToString()) return false;
        var user = await users.FindByIdAsync(grant.OwnerId.ToString());
        return user is not null && grant.SecurityStamp == await users.GetSecurityStampAsync(user) &&
            !await Sensei.Host.Administration.StaffAccess.IsBlocked(db, user.Id, DateTimeOffset.UtcNow, ct);
    }

    public static async Task ValidateRequest(HttpContext c, RequestDelegate next)
    {
        var access = c.GetEndpoint()?.Metadata.GetMetadata<MobileEndpoint>();
        if (access is not null && c.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var auth = await c.AuthenticateAsync(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
            if (!auth.Succeeded || !auth.Principal!.HasAudience(Audience) || !auth.Principal.HasPresenter(ClientId) ||
                !await ValidGrant(auth.Principal, c.RequestServices.GetRequiredService<SenseiDbContext>(),
                    c.RequestServices.GetRequiredService<UserManager<LoginAccount>>(), c.RequestAborted))
            { await HttpContract.Problem(c, "authentication_required", 401, "Sign in required").ExecuteAsync(c); return; }
            if (!auth.Principal.HasScope(access.Scope))
            { await HttpContract.Problem(c, "access_denied", 403, "This connection does not have permission").ExecuteAsync(c); return; }
            c.User = auth.Principal;
            c.Items[ValidatedKey] = true;
        }
        await next(c);
    }
}
