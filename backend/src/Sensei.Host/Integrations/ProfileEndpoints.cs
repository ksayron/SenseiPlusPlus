using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.AccountLinks;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Integrations;

public static class ProfileEndpoints
{
    public sealed record UpdateProfile(string DisplayName, string Avatar, string Specialization, int Version);
    public static void MapDeveloperProfile(this WebApplication app)
    {
        app.MapGet("/api/v1/profile", async (HttpContext c, SenseiDbContext db, string? view, TransactionRunner tx, TimeProvider clock) =>
            await tx.RunConsistentAsync(async () =>
            {
                c.Response.Headers.CacheControl = "no-store";
                var owner = c.OwnerId(); var ct = c.RequestAborted;
                var account = await db.Set<UserAccount>().Where(x => x.Id == owner)
                    .Select(x => new { x.DisplayName, x.Email, x.CreatedAt, x.Version }).SingleAsync(ct);
                var focus = await db.Set<DeveloperFocus>().Where(x => x.OwnerId == owner)
                    .Select(x => new { x.Avatar, x.Specialization }).SingleOrDefaultAsync(ct);
                var identity = new { account.DisplayName, account.Email, account.CreatedAt, account.Version, avatar = focus?.Avatar ?? "robot" };
                if (view == "header") return Results.Ok(new { account = identity });

                var (changes, practice) = await KnowledgeHistory.Read(db, owner, null, ct, includeAllConcepts: view != "dashboard");
                var active = db.Set<Concept>().Where(x => x.IsActive);
                if (view == "dashboard")
                {
                    var assessed = db.Set<PracticeEvidence>().Where(x => x.OwnerId == owner).Select(x => x.ConceptId)
                        .Union(db.Set<RetainedWorkKnowledge>().Where(x => x.PersonalId == owner && x.Value != null).Select(x => x.ConceptId));
                    return Results.Ok(new
                    {
                        account = identity,
                        statistics = new
                        {
                            assessedTopics = await active.CountAsync(x => assessed.Contains(x.Id), ct),
                            codeChecks = await db.Set<CodeQuizAssessment>().CountAsync(x => x.OwnerId == owner, ct)
                        },
                        recentChanges = changes
                    });
                }

                var concepts = await active.OrderBy(x => x.Key).Select(x => new { x.Id, x.Name, x.Key, x.Description }).ToArrayAsync(ct);
                var checks = await WorkStack.Profile(db, owner, ct);
                var technologies = checks.Technologies;
                var retainedWork = await WorkKnowledgeProjection.Concepts(db, owner, ct);
                var experience = retainedWork.ToDictionary(x => x.ConceptId, x => x.Value);
                var retainedTechnologies = WorkKnowledgeProjection.Technologies(retainedWork);

                var published = db.Set<LearningPackVersion>().Where(x => x.State == PublicationState.Published && x.WithdrawnAt == null).Select(x => x.Id);
                var materials = db.Set<MaterialLocalization>().Where(x => x.Available && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value)));
                var withContent = materials.Select(x => x.ConceptId)
                    .Concat(db.Set<MaterialConcept>().Where(x => materials.Any(m => m.MaterialId == x.MaterialId)).Select(x => x.ConceptId))
                    .Concat(db.Set<ExerciseVersion>().Where(x => x.Available && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value))).Select(x => x.PrimaryConceptId));
                var folders = await db.Set<ConceptRelation>().Where(x => x.Kind == RelationKind.PartOf)
                    .Select(x => x.TargetId).Except(withContent).ToHashSetAsync(ct);
                var topics = concepts.Select(x =>
                {
                    var counted = PracticeEstimatePolicy.Counted(practice[x.Id]);
                    var estimate = PracticeEstimatePolicy.EstimateCounted(counted);
                    return new
                    {
                        x.Id, x.Name, x.Key, x.Description,
                        isFolder = folders.Contains(x.Id) && counted.Length == 0,
                        estimate, practiceEstimate = estimate,
                        experienceEstimate = experience.GetValueOrDefault(x.Id),
                        practiceHelpCount = counted.Count(p => p.Weight < 1),
                        independentCount = counted.Count(p => p.Weight == 1),
                        hasFailedPractice = counted.Any(p => p.Score == 0),
                        learningFamilies = counted.Length,
                        codeChecks = checks.ByConcept.GetValueOrDefault(x.Id)
                    };
                }).ToArray();
                return Results.Ok(new
                {
                    account = identity,
                    focus = new { specialization = focus?.Specialization ?? "", stack = string.Join(", ", technologies.Select(x => x.Name).Concat(retainedTechnologies.Select(x => x.Name)).Distinct().Order()) },
                    technologies,
                    retainedTechnologies,
                    specializations = DeveloperSpecializations.All,
                    statistics = new
                    {
                        assessedTopics = topics.Count(x => x.practiceEstimate is not null || x.experienceEstimate is not null), totalTopics = topics.Count(x => !x.isFolder),
                        codeChecks = checks.Count
                    },
                    topics,
                    recentChanges = changes,
                    updatedAt = clock.GetUtcNow()
                });
            }, c.RequestAborted)).WithName("GetDeveloperProfile").WithTags("Profile").RequireAuthorization();

        app.MapPut("/api/v1/profile", async (UpdateProfile p, HttpContext c, SenseiDbContext db, TransactionRunner tx) =>
            await tx.RunAsync(async () =>
            {
                if (string.IsNullOrWhiteSpace(p.DisplayName) || p.DisplayName.Trim().Length > 200 || p.DisplayName.Any(char.IsControl) ||
                    p.Avatar is not ("robot" or "mentor") || p.Specialization is null ||
                    (p.Specialization != "" && !DeveloperSpecializations.All.Contains(p.Specialization)))
                    throw new ArgumentException("invalid_profile");
                var owner = c.OwnerId(); var ct = c.RequestAborted;
                await tx.LockAsync($"learning:owner:{owner}", ct);
                var account = await db.Set<UserAccount>().SingleAsync(x => x.Id == owner, ct);
                VersionPrecondition.RequireCurrent(account.Version, p.Version);
                account.Update(p.DisplayName, account.UiLocale, account.AnswerLanguage, account.TimeZone, p.Version);
                var focus = await db.Set<DeveloperFocus>().SingleOrDefaultAsync(x => x.OwnerId == owner, ct);
                if (focus is null) { focus = new DeveloperFocus { OwnerId = owner }; db.Add(focus); }
                focus.Specialization = p.Specialization;
                focus.Avatar = p.Avatar;
                // Legacy self-reported stack is no longer used or editable.
                focus.Stack = "";
                return Results.Ok(new { account.Version });
            }, c.RequestAborted)).WithName("UpdateDeveloperProfile").WithTags("Profile").RequireAuthorization();
    }
}
