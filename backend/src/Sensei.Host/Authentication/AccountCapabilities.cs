using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;

namespace Sensei.Host.Authentication;

// Organization endpoints are explicitly work-only; shared reading operations are enumerated,
// rather than granting an entire learning prefix containing personal exercises and attempts.
public static class AccountCapabilities
{
    private static readonly HashSet<string> WorkReading = [
        "GetReadingCatalogue", "GetRetiredLearningConcepts", "BrowseLearningTopics", "GetLearningTopic",
        "ListReadingMaterials", "GetReadingMaterial", "UpdateReadingState", "RecordMaterialView",
        "GetLearningMaterial", "ListConcepts", "GetConcept", "GetUser", "ListUsers", "UpdateUser"
    ];

    public static async Task ValidateRequest(HttpContext c, RequestDelegate next)
    {
        var endpoint = c.GetEndpoint();
        if (endpoint is null || c.User.Identity?.IsAuthenticated != true) { await next(c); return; }
        var path = c.Request.Path;
        if (!path.StartsWithSegments("/api") && !path.StartsWithSegments("/connect") && !path.StartsWithSegments("/media") && !path.StartsWithSegments("/realtime")) { await next(c); return; }
        var db = c.RequestServices.GetRequiredService<SenseiDbContext>();
        var owner = c.OwnerId();
        var account = await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == owner, c.RequestAborted);
        // Existing test-owner fixtures can exercise profile creation. Real credentials always have a profile FK.
        if (account is null) { await next(c); return; }
        if (await db.Set<Sensei.Host.Onboarding.PersonalWorkspaceMove>().AnyAsync(x => x.PrivateOwnerId == owner && x.State == "Pending", c.RequestAborted))
        {
            await HttpContract.Problem(c, "workspace_recovery_required", 401, "Sign in with the corporate email to recover the private workspace.").ExecuteAsync(c);
            return;
        }
        var workEndpoint = endpoint.Metadata.GetMetadata<WorkAccountEndpoint>() is not null;
        var auth = path.StartsWithSegments("/api/v1/auth") && !path.StartsWithSegments("/api/v1/auth/cli-consent");
        var name = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? "";
        var workAuthorization = path == "/connect/authorize" && c.Request.Query["scope"].ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(AgentOAuth.WorkModelScope);
        // Interview endpoints enforce owner eligibility or a separate guest capability themselves.
        var interviewEndpoint = endpoint.Metadata.GetMetadata<Sensei.Modules.Interviews.Api.InterviewEndpoint>() is not null;
        var shared = auth || workAuthorization || WorkReading.Contains(name) || interviewEndpoint;
        var denied = account.AccountType == AccountType.Personal ? workEndpoint : !workEndpoint && !shared;
        if (denied)
        {
            await HttpContract.Problem(c, "account_type_forbidden", 403,
                "This function is unavailable for this account type").ExecuteAsync(c);
            return;
        }
        await next(c);
    }
}
