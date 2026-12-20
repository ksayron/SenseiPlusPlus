using OpenIddict.Abstractions;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Sensei.BuildingBlocks.Api;
using Sensei.Client.Contracts;
using Sensei.Host.Authentication;

namespace Sensei.Host.AccountLinks;

public sealed class WorkKnowledgeBearerEndpoint;
public sealed record LinkCode(string Code);
public sealed record ConfirmDigest(string Digest, string? ApplicationDigest = null);
public sealed record ApproveRequest(bool Approve);
public sealed record TransferPolicyRequest(bool Enabled, int Version);

public static class LinkEndpoints
{
    public const string CapabilityScheme = "WorkKnowledgeCapability";
    public static void AddAccountLinks(this IServiceCollection services)
    {
        services.AddScoped<AccountLinkService>().AddScoped<WorkKnowledgeService>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, WorkKnowledgeAuthentication>(CapabilityScheme, _ => { });
        services.AddAuthorization(o => o.AddPolicy(CapabilityScheme, p => p.AddAuthenticationSchemes(CapabilityScheme).RequireAuthenticatedUser()));
    }
    public static void MapAccountLinks(this WebApplication app)
    {
        var links = app.MapGroup("/api/v1/auth/account-link").RequireAuthorization().WithTags("Personal and Work account link");
        links.MapGet("/", async (HttpContext c, AccountLinkService s) => Results.Ok(await s.Current(c.OwnerId(), c.RequestAborted))).WithName("GetAccountLink");
        links.MapPost("/requests", async (HttpContext c, AccountLinkService s) => Results.Ok(await s.Start(c.OwnerId(), c.RequestAborted)))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).RequireRateLimiting("LocalAuthentication").WithName("StartAccountLink");
        links.MapGet("/requests/{id:guid}", async (Guid id, HttpContext c, AccountLinkService s) => Results.Ok(await s.Read(c.OwnerId(), id, c.RequestAborted))).WithName("GetAccountLinkRequest");
        links.MapPost("/claim", async (LinkCode body, HttpContext c, AccountLinkService s) => Results.Ok(await s.Claim(c.OwnerId(), body.Code, c.RequestAborted)))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).RequireRateLimiting("LocalAuthentication").WithName("ClaimAccountLink");
        links.MapPost("/requests/{id:guid}/confirm", async (Guid id, HttpContext c, AccountLinkService s) =>
            Results.Ok(await s.Confirm(c.OwnerId(), id, HttpContract.RequireVersion(c.Request), c.RequestAborted)))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("ConfirmAccountLink");
        links.MapDelete("/{id:guid}", async (Guid id, HttpContext c, AccountLinkService s) =>
        { await s.Unlink(c.OwnerId(), id, HttpContract.RequireVersion(c.Request), c.RequestAborted); return Results.NoContent(); })
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("RemoveAccountLink");

        var organization = app.MapGroup("/api/v1/organizations/{company:guid}").RequireAuthorization().WithMetadata(new WorkAccountEndpoint()).WithTags("Knowledge transfer policy");
        organization.MapGet("/knowledge-transfer-policy", async (Guid company, HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.GetPolicy(c.OwnerId(), company, c.RequestAborted))).WithName("GetKnowledgeTransferPolicy");
        organization.MapPut("/knowledge-transfer-policy", async (Guid company, TransferPolicyRequest body, HttpContext c, WorkKnowledgeService s) =>
            Results.Ok(await s.SetPolicy(c.OwnerId(), company, body.Enabled, HttpContract.RequireVersion(c.Request), c.RequestAborted)))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("SetKnowledgeTransferPolicy");
        organization.MapGet("/offboarded-employees", async (Guid company, HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.Offboarded(c.OwnerId(), company, c.RequestAborted))).WithName("ListOffboardedEmployees");
        organization.MapPost("/employees/{owner:guid}/offboard", async (Guid company, Guid owner, HttpContext c, AccountLinkService s) =>
        {
            // Route company must match the authenticated actor, not just the target.
            var actor = await s.Account(c.OwnerId(), c.RequestAborted);
            if (actor.OrganizationId != company) throw AccountLinkService.Error("organization_not_found", 404);
            await s.Offboard(c.OwnerId(), owner, c.RequestAborted); return Results.NoContent();
        }).RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("OffboardWorkAccount");

        // Native bootstrap follows the OAuth boundary: no cookies, Personal data or token until owner approval.
        app.MapPost("/connect/work-knowledge/request", async (WorkKnowledgeRequest body, WorkKnowledgeService s, CancellationToken ct) => Results.Ok(await s.Request(body, ct)))
            .AllowAnonymous().RequireRateLimiting("LocalAuthentication").WithTags("Private review authorization").WithName("RequestWorkKnowledgeAuthorization");
        app.MapPost("/connect/work-knowledge/poll", async (WorkKnowledgePoll body, WorkKnowledgeService s, CancellationToken ct) => Results.Ok(await s.Poll(body, ct)))
            .AllowAnonymous().RequireRateLimiting("LocalAuthentication").WithTags("Private review authorization").WithName("PollWorkKnowledgeAuthorization");

        var personal = app.MapGroup("/api/v1/work-knowledge").RequireAuthorization().WithTags("Private Work knowledge");
        personal.MapGet("/requests/{id:guid}", async (Guid id, HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.RequestView(c.OwnerId(), id, c.RequestAborted))).WithName("GetWorkKnowledgeAuthorization");
        personal.MapPost("/requests/{id:guid}", async (Guid id, ApproveRequest body, HttpContext c, WorkKnowledgeService s) =>
        { await s.Decide(c.OwnerId(), id, body.Approve, c.RequestAborted); return Results.NoContent(); }).RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("DecideWorkKnowledgeAuthorization");
        personal.MapGet("/authorizations", async (HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.Authorizations(c.OwnerId(), c.RequestAborted))).WithName("ListWorkKnowledgeAuthorizations");
        personal.MapDelete("/authorizations/{id:guid}", async (Guid id, HttpContext c, WorkKnowledgeService s) =>
        { await s.Revoke(c.OwnerId(), id, c.RequestAborted); return Results.NoContent(); }).RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("RevokeWorkKnowledgeAuthorization");
        personal.MapGet("/values", async (HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.Values(c.OwnerId(), c.RequestAborted))).WithName("GetRetainedWorkKnowledge");
        personal.MapGet("/reports", async (int? limit, string? cursor, HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.History(c.OwnerId(), c.RequestAborted, limit, cursor))).WithName("ListPrivateKnowledgeReports");
        personal.MapPost("/reports/{id:guid}/apply", async (Guid id, ConfirmDigest body, HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.Apply(c.OwnerId(), id, body.Digest, c.RequestAborted, body.ApplicationDigest)))
            .RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("ApplyPrivateKnowledgeReport");
        personal.MapGet("/reports/{id:guid}/deletion", async (Guid id, HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.DeletionPreview(c.OwnerId(), id, c.RequestAborted))).WithName("PreviewPrivateKnowledgeDeletion");
        personal.MapPost("/reports/{id:guid}/withdraw", async (Guid id, ConfirmDigest body, HttpContext c, WorkKnowledgeService s) =>
        { await s.Delete(c.OwnerId(), id, body.Digest, c.RequestAborted); return Results.NoContent(); }).RequireAuthorization(AuthenticationSetup.RecentPolicy).WithName("WithdrawPrivateKnowledgeReport");

        app.MapPost("/api/v1/agent/work-knowledge/linked", async (HttpContext c, LinkedKnowledgeRequest input, WorkKnowledgeService service, CancellationToken ct) =>
        {
            if (!c.User.HasAudience("sensei-agent") || !c.User.HasPresenter(AgentOAuth.ClientId) ||
                !Guid.TryParse(c.User.FindFirst(AgentOAuth.GrantClaim)?.Value, out var grant))
                throw AccountLinkService.Error("knowledge_authorization_required", 403);
            return Results.Ok(await service.Linked(c.OwnerId(), grant, input, ct));
        }).RequireAuthorization(AgentOAuth.WorkReportPolicy).WithMetadata(new AgentBearerEndpoint(), new WorkAccountEndpoint())
            .WithName("AuthorizeLinkedKnowledge");
        var agent = app.MapGroup("/api/v1/agent/work-knowledge").RequireAuthorization(CapabilityScheme).WithMetadata(new WorkKnowledgeBearerEndpoint()).WithTags("Review agent private knowledge");
        agent.MapGet("/snapshot", async (HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.Snapshot(Token(c), false, c.RequestAborted))).WithName("GetReviewKnowledgeSnapshot");
        agent.MapGet("/reports/{id:guid}/receipt", async (Guid id, HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.NativeReceipt(Token(c), id, c.RequestAborted))).WithName("GetReviewKnowledgeReceipt");
        agent.MapPost("/snapshot/refresh", async (HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.Snapshot(Token(c), true, c.RequestAborted))).WithName("RefreshReviewKnowledgeSnapshot");
        agent.MapPost("/reports", async (WorkKnowledgeReport body, HttpContext c, WorkKnowledgeService s) => Results.Ok(await s.Stage(Token(c), body, c.RequestAborted))).WithName("StagePrivateKnowledgeReport");
        app.Use(async (c, next) =>
        {
            if (c.Request.Path.StartsWithSegments("/api/v1/work-knowledge") || c.Request.Path.StartsWithSegments("/api/v1/agent/work-knowledge") || c.Request.Path.StartsWithSegments("/api/v1/auth/account-link") || c.Request.Path.StartsWithSegments("/connect/work-knowledge"))
                c.Response.Headers.CacheControl = "no-store";
            await next(c);
        });
    }
    internal static string Token(HttpContext c) => c.Request.Headers.Authorization.ToString() is { } header && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : "";
}

public sealed class WorkKnowledgeAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, WorkKnowledgeService knowledge) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = LinkEndpoints.Token(Context);
        if (token.Length != 64) return AuthenticateResult.NoResult();
        try
        {
            var owner = await knowledge.AuthenticateCapability(token, Context.RequestAborted);
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, owner.ToString())], LinkEndpoints.CapabilityScheme));
            return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
        }
        catch (ApiContractException) { return AuthenticateResult.Fail("Review authorization is unavailable"); }
    }
}
