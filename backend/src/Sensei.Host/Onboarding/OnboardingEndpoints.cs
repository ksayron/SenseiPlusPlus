using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Host.Authentication;

namespace Sensei.Host.Onboarding;

public static class OnboardingEndpoints
{
    public static void MapCompanyOnboarding(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/auth/company").WithTags("Company onboarding");
        g.MapPost("/requests", async (CompanyRequestInput body, OnboardingService s, CancellationToken ct) =>
        {
            var row = await s.Submit(body, ct);
            return Results.Accepted(value: new { row.Id, row.State });
        }).RequireRateLimiting("LocalAuthentication").WithName("SubmitCompanyRequest");
        g.MapGet("/invitations", async (HttpContext c, OnboardingService s, CancellationToken ct) => Results.Ok(await s.Mine(c.OwnerId(), ct)))
            .RequireAuthorization().WithName("ListOwnCompanyInvitations");
        g.MapPost("/invitations/{id:guid}/preview", async (Guid id, TokenInput body, OnboardingService s, CancellationToken ct) => Results.Ok(await s.Preview(id, body.Token, ct)))
            .RequireRateLimiting("LocalAuthentication").WithName("PreviewCompanyInvitation");
        g.MapPost("/invitations/{id:guid}/accept", async (Guid id, TokenInput body, HttpContext c, OnboardingService s, SignInManager<Sensei.Modules.Identity.Infrastructure.LoginAccount> signIn, CancellationToken ct) =>
        {
            var login = await s.Activate(id, body, c.User.Identity?.IsAuthenticated == true ? c.OwnerId() : null, false, ct);
            await AuthenticationEndpoints.SignIn(signIn, login!);
            return Results.Ok(new { login!.Id });
        }).RequireRateLimiting("LocalAuthentication").WithName("AcceptCompanyInvitation");
        g.MapPost("/invitations/{id:guid}/decline", async (Guid id, TokenInput body, HttpContext c, OnboardingService s, CancellationToken ct) =>
        { await s.Activate(id, body, c.OwnerId(), true, ct); return Results.NoContent(); }).RequireAuthorization().WithName("DeclineCompanyInvitation");
        g.MapGet("/recovery", async (HttpContext c, OnboardingService s, CancellationToken ct) => Results.Ok(await s.Recovery(c.OwnerId(), ct)))
            .RequireAuthorization().WithName("GetPrivateWorkspaceRecovery");
        g.MapPost("/recovery", async (RecoveryInput body, HttpContext c, OnboardingService s, CancellationToken ct) => Results.Ok(await s.StartRecovery(c.OwnerId(), body, ct)))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).RequireRateLimiting("LocalAuthentication").WithName("StartPrivateWorkspaceRecovery");
        g.MapPost("/recovery/complete", async (TokenInput body, HttpContext c, OnboardingService s, CancellationToken ct) =>
            Results.Ok(new { PersonalOwnerId = await s.FinishRecovery(c.OwnerId(), body, ct) }))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).RequireRateLimiting("LocalAuthentication").WithName("CompletePrivateWorkspaceRecovery");
        g.MapPost("/email", async (HttpContext c, OnboardingService s, CancellationToken ct) => Results.Ok(await s.VerifyEmail(c.OwnerId(), ct)))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).RequireRateLimiting("LocalAuthentication").WithName("RequestCompanyEmailVerification");
        g.MapPost("/email/confirm", async (TokenInput body, HttpContext c, OnboardingService s, SignInManager<Sensei.Modules.Identity.Infrastructure.LoginAccount> signIn, CancellationToken ct) =>
        {
            var login = await s.ConfirmEmail(c.OwnerId(), body.Token, ct);
            await AuthenticationEndpoints.SignIn(signIn, login); return Results.Ok(new { login.Id });
        }).RequireAuthorization().RequireRateLimiting("LocalAuthentication").WithName("ConfirmCompanyEmail");

        var admin = app.MapGroup("/api/v1/admin/companies").RequireAuthorization(StaffPolicies.Administration).WithTags("Company administration");
        admin.MapGet("/", async (OnboardingService s, CancellationToken ct) => Results.Ok(await s.Companies(ct))).WithName("ListAdminCompanies");
        admin.MapPost("/", async (CreateCompanyInput body, OnboardingService s, CancellationToken ct) => Results.Ok(await s.CreateCompany(body, ct))).WithName("CreateAdminCompany");
        admin.MapGet("/requests", async (OnboardingService s, CancellationToken ct) => Results.Ok((await s.Requests(ct)).Select(x => new { x.Id, x.Company, x.Email, x.Contact, x.Details, x.State, x.Review, x.CreatedAt, x.OrganizationId, VersionToken = HttpContract.VersionToken(x.Version) }))).WithName("ListCompanyRequests");
        admin.MapPost("/requests/{id:guid}/review", async (Guid id, ReviewCompanyInput body, HttpContext c, OnboardingService s, CancellationToken ct) =>
            Results.Ok(await s.Review(id, body, HttpContract.RequireVersion(c.Request), ct))).WithName("ReviewCompanyRequest");
        admin.MapGet("/domains", async (OnboardingService s, CancellationToken ct) => Results.Ok(await s.Domains(ct))).WithName("ListCompanyDomains");
        admin.MapPost("/{company:guid}/domains", async (Guid company, DomainInput body, HttpContext c, OnboardingService s, CancellationToken ct) =>
            Results.Ok(await s.ApproveDomain(c.OwnerId(), company, body, ct))).WithName("ApproveCompanyDomain");
        admin.MapDelete("/domains/{domain}", async (string domain, HttpContext c, OnboardingService s, CancellationToken ct) =>
        { await s.RevokeDomain(c.OwnerId(), domain, ct); return Results.NoContent(); }).WithName("RevokeCompanyDomain");
        admin.MapGet("/{company:guid}/invitations", async (Guid company, OnboardingService s, SenseiDbContext db, CancellationToken ct) =>
        {
            var rows = await db.Set<WorkInvitation>().AsNoTracking().Where(x => x.OrganizationId == company).ToArrayAsync(ct);
            return Results.Ok(rows.Select(x => new { x.Id, x.Email, x.DisplayName, x.State, x.ExpiresAt, x.DeliveryState, VersionToken = HttpContract.VersionToken(x.Version) }));
        }).WithName("ListAdminCompanyInvitations");
        admin.MapPost("/{company:guid}/invitations/{id:guid}/reissue", async (Guid company, Guid id, HttpContext c, OnboardingService s, CancellationToken ct) =>
            Results.Ok(await s.Reissue(c.OwnerId(), company, id, HttpContract.RequireVersion(c.Request), true, ct))).WithName("ReissueAdminCompanyInvitation");
        var employees = app.MapGroup("/api/v1/organizations/{company:guid}/invitations").RequireAuthorization().WithMetadata(new WorkAccountEndpoint()).WithTags("Employee provisioning");
        employees.MapGet("/", async (Guid company, HttpContext c, OnboardingService s, CancellationToken ct) => Results.Ok(await s.Invitations(c.OwnerId(), company, ct))).WithName("ListEmployeeInvitations");
        employees.MapPost("/", async (Guid company, ProvisionInput body, HttpContext c, OnboardingService s, CancellationToken ct) => Results.Ok(await s.Invite(c.OwnerId(), company, body, ct))).WithName("ProvisionEmployee");
        employees.MapPost("/{id:guid}/reissue", async (Guid company, Guid id, HttpContext c, OnboardingService s, CancellationToken ct) =>
            Results.Ok(await s.Reissue(c.OwnerId(), company, id, HttpContract.RequireVersion(c.Request), false, ct))).WithName("ReissueEmployeeInvitation");
    }
}
