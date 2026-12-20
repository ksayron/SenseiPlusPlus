using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Administration;

public sealed record TopicInput(string Key, string Name, string Description, string Locale, ConceptDifficulty Difficulty);
public sealed record TopicAvailabilityInput(bool Active);
public sealed record DraftInput(LearningPackDefinition Definition);
public sealed record PublishInput(string Digest, string Notes);
public sealed record AdminRelationInput(Guid SourceId, Guid TargetId, RelationKind Kind);

public static class AdminEndpoints
{
    private static IResult Versioned(HttpContext c, object resource, string token, string? location = null)
    {
        c.Response.Headers.ETag = $"\"{token}\"";
        return location is null ? Results.Ok(resource) : Results.Created(location, resource);
    }
    public static void MapAdministration(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/admin").WithTags("Administration").RequireAuthorization(StaffPolicies.Content);
        PracticeAuthoring.Map(g);
        g.MapGet("/session", async (HttpContext c, StaffAccess access, SenseiDbContext db, CancellationToken ct) =>
        {
            var id = c.OwnerId();
            var account = await db.Set<UserAccount>().Where(x => x.Id == id).Select(x => new { x.Id, x.Email, x.DisplayName }).SingleOrDefaultAsync(ct) ?? throw new ResourceNotFoundException();
            return Results.Ok(new { Account = account, Role = await access.Role(c.User, ct) });
        }).WithName("GetStaffSession");
        g.MapGet("/topics", async (string? search, string? state, int? limit, string? cursor, AdminContent content, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await content.Topics(search, state, ct), limit, cursor, $"admin-topics:{search}:{state}", x => x.Key, x => x.Id))).WithName("ListAdminTopics");
        g.MapPost("/topics", async (TopicInput body, HttpContext c, AdminContent content, CancellationToken ct) =>
        {
            var result = await content.SaveTopic(null, body.Key, body.Name, body.Description, body.Locale, body.Difficulty, null, ct);
            return Versioned(c, result, result.VersionToken, $"/api/v1/admin/topics/{result.Id}");
        }).WithName("CreateAdminTopic");
        g.MapPut("/topics/{id:guid}", async (Guid id, TopicInput body, HttpContext c, AdminContent content, CancellationToken ct) =>
        {
            var result = await content.SaveTopic(id, body.Key, body.Name, body.Description, body.Locale, body.Difficulty, HttpContract.RequireVersion(c.Request), ct);
            return Versioned(c, result, result.VersionToken);
        }).WithName("UpdateAdminTopic");
        g.MapPost("/topics/{id:guid}/availability", async (Guid id, TopicAvailabilityInput body, HttpContext c, AdminContent content, CancellationToken ct) =>
        {
            var result = await content.TopicAvailability(id, HttpContract.RequireVersion(c.Request), body.Active, ct);
            return Versioned(c, result, result.VersionToken);
        }).WithName("ChangeAdminTopicAvailability");
        g.MapGet("/topics/{id:guid}/usage", async (Guid id, AdminContent content, CancellationToken ct) => Results.Ok(await content.Usage(id, true, ct))).WithName("GetAdminTopicUsage");
        g.MapGet("/relations", async (AdminContent content, CancellationToken ct) => Results.Ok(await content.Relations(ct))).WithName("ListAdminTopicRelations");
        g.MapPost("/relations", async (AdminRelationInput body, AdminContent content, CancellationToken ct) => Results.Ok(await content.AddRelation(body.SourceId, body.TargetId, body.Kind, ct))).WithName("CreateAdminTopicRelation");
        g.MapDelete("/relations/{id:guid}", async (Guid id, AdminContent content, CancellationToken ct) => { await content.DeleteRelation(id, ct); return Results.NoContent(); }).WithName("RemoveAdminTopicRelation");
        g.MapGet("/drafts", async (int? limit, string? cursor, AdminContent content, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await content.Drafts(ct), limit, cursor, "admin-drafts", x => x.UpdatedAt.ToString("O"), x => x.Id))).WithName("ListAdminContentDrafts");
        g.MapGet("/drafts/{id:guid}", async (Guid id, HttpContext c, AdminContent content, CancellationToken ct) =>
        { var result = await content.Draft(id, ct); return Versioned(c, result, result.VersionToken); }).WithName("GetAdminContentDraft");
        g.MapPost("/drafts", async (DraftInput body, HttpContext c, AdminContent content, CancellationToken ct) =>
        { var result = await content.CreateDraft(body.Definition, c.OwnerId(), ct); return Versioned(c, result, result.VersionToken, $"/api/v1/admin/drafts/{result.Id}"); }).WithName("CreateAdminContentDraft");
        g.MapPut("/drafts/{id:guid}", async (Guid id, DraftInput body, HttpContext c, AdminContent content, CancellationToken ct) =>
        { var result = await content.SaveDraft(id, HttpContract.RequireVersion(c.Request), body.Definition, ct); return Versioned(c, result, result.VersionToken); }).WithName("SaveAdminContentDraft");
        g.MapDelete("/drafts/{id:guid}", async (Guid id, HttpContext c, AdminContent content, CancellationToken ct) =>
        { await content.DeleteDraft(id, HttpContract.RequireVersion(c.Request), ct); return Results.NoContent(); }).WithName("DeleteAdminContentDraft");
        g.MapGet("/drafts/{id:guid}/validation", async (Guid id, AdminContent content, CancellationToken ct) => Results.Ok(await content.Validate(id, ct))).WithName("ValidateAdminContentDraft");
        g.MapPost("/drafts/{id:guid}/publish", async (Guid id, PublishInput body, HttpContext c, AdminContent content, CancellationToken ct) =>
        { var result = await content.Publish(id, HttpContract.RequireVersion(c.Request), body.Digest, body.Notes, c.OwnerId().ToString(), ct); return Versioned(c, result, result.VersionToken); }).WithName("PublishAdminContentDraft");
        g.MapGet("/packs", async (int? limit, string? cursor, AdminContent content, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await content.Packs(ct), limit, cursor, "admin-packs", x => x.Key + ":" + x.Revision.ToString("D8"), x => x.Id))).WithName("ListAdminContentRevisions");
        g.MapGet("/packs/{id:guid}/definition", async (Guid id, AdminContent content, CancellationToken ct) => Results.Ok(await content.Definition(id, ct))).WithName("GetAdminContentDefinition");
        g.MapPost("/packs/{id:guid}/revisions", async (Guid id, HttpContext c, AdminContent content, CancellationToken ct) =>
        { var result = await content.Revise(id, c.OwnerId(), ct); return Versioned(c, result, result.VersionToken, $"/api/v1/admin/drafts/{result.Id}"); }).WithName("ReviseAdminContent");
        g.MapPost("/packs/{id:guid}/withdraw", async (Guid id, HttpContext c, AdminContent content, CancellationToken ct) =>
        { var result = await content.Withdraw(id, HttpContract.RequireVersion(c.Request), ct); return Versioned(c, result, result.VersionToken); }).WithName("WithdrawAdminContent");
        g.MapGet("/packs/{id:guid}/usage", async (Guid id, AdminContent content, CancellationToken ct) => Results.Ok(await content.Usage(id, false, ct))).WithName("GetAdminContentUsage");

        g.MapGet("/users", async (string? search, int? limit, string? cursor, AdminUsers users, CancellationToken ct) =>
            Results.Ok(HttpContract.Page(await users.List(search, ct), limit, cursor, $"admin-users:{search}", x => x.Email, x => x.Id)))
            .RequireAuthorization(StaffPolicies.Administration).WithName("ListAdminUsers");
        g.MapPut("/users/{id:guid}/access", async (Guid id, UserAccessRequest body, HttpContext c, AdminUsers users, CancellationToken ct) =>
        { var result = await users.Change(id, HttpContract.RequireVersion(c.Request), body, ct); return Versioned(c, result, result.VersionToken); })
            .RequireAuthorization(StaffPolicies.Administration).WithName("ChangeAdminUserAccess");
        g.MapGet("/analytics", async (DateOnly? from, DateOnly? to, Guid? topic, AdminAnalytics analytics, CancellationToken ct) => Results.Ok(await analytics.Dashboard(from, to, topic, ct)))
            .RequireAuthorization(StaffPolicies.Administration).WithName("GetAdminAnalytics");
        g.MapGet("/audit", async (Guid? targetId, string? search, int? limit, string? cursor, HttpContext c, StaffAccess access, SenseiDbContext db, CancellationToken ct) =>
        {
            var admin = await access.Role(c.User, ct) == StaffRole.Admin;
            var query = db.Set<AdminAuditEntry>().AsNoTracking().Where(x => (admin || x.Scope == "Content") && (targetId == null || x.TargetId == targetId));
            if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLowerInvariant(); query = query.Where(x => x.Target.ToLower().Contains(term) || x.Action.ToLower().Contains(term) || x.Actor.ToLower().Contains(term)); }
            var rows = await query.OrderByDescending(x => x.RecordedAt).ThenBy(x => x.Id).ToArrayAsync(ct);
            return Results.Ok(HttpContract.Page(rows, limit, cursor, $"admin-audit:{admin}:{targetId}:{search}", x => x.RecordedAt.ToString("O"), x => x.Id));
        }).WithName("ListAdminAuditHistory");
    }
}
