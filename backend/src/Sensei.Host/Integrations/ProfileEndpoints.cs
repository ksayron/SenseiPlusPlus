using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Modules.Evidence.Application;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Integrations;

public static class ProfileEndpoints
{
    public sealed record UpdateProfile(string DisplayName, string Avatar, string Specialization, int Version);
    public static void MapDeveloperProfile(this WebApplication app)
    {
        app.MapGet("/api/v1/profile", async (HttpContext c, SenseiDbContext db, KnowledgeService knowledge, TransactionRunner tx, TimeProvider clock) =>
            await tx.RunConsistentAsync(async () =>
            {
                c.Response.Headers.CacheControl = "no-store";
                var owner = c.OwnerId(); var ct = c.RequestAborted;
                var account = await db.Set<UserAccount>().AsNoTracking().SingleAsync(x => x.Id == owner, ct);
                var focus = await db.Set<DeveloperFocus>().AsNoTracking().SingleOrDefaultAsync(x => x.OwnerId == owner, ct);
                var summaries = (await knowledge.Summaries(owner, null, ct)).ToDictionary(x => x.ConceptId);
                var concepts = await db.Set<Concept>().AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Key).ToArrayAsync(ct);
                var checkPayloads = await db.Set<CodeQuizAssessment>().AsNoTracking().Where(x=>x.OwnerId==owner).Select(x=>x.PayloadJson).ToArrayAsync(ct);
                var checkConcepts = checkPayloads.Select(json=>JsonSerializer.Deserialize<CodeQuizImport>(json,CodeQuizContract.Json)!).SelectMany(p=>p.Questions.SelectMany(CodeQuizContract.Concepts).Distinct()).ToArray();
                var changes = await KnowledgeHistory.Read(db, owner, null, ct);
                var technologies = await WorkStack.Read(db, owner, ct);
                var retainedWork = await Sensei.Host.AccountLinks.WorkKnowledgeProjection.Concepts(db, owner, ct);
                var retainedTechnologies = Sensei.Host.AccountLinks.WorkKnowledgeProjection.Technologies(retainedWork);
                var children = await db.Set<ConceptRelation>().AsNoTracking().Where(x => x.Kind == RelationKind.PartOf).Select(x => x.TargetId).ToArrayAsync(ct);
                var published = await db.Set<LearningPackVersion>().Where(x => x.State == PublicationState.Published && x.WithdrawnAt == null).Select(x => x.Id).ToArrayAsync(ct);
                var materialIds = await db.Set<MaterialLocalization>().Where(x => x.Available && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value))).Select(x => new { x.Id, x.ConceptId, x.MaterialId }).ToArrayAsync(ct);
                var materialLinks = await db.Set<MaterialConcept>().AsNoTracking().ToArrayAsync(ct);
                var exerciseConcepts = await db.Set<ExerciseVersion>().Where(x => x.Available && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value))).Select(x => x.PrimaryConceptId).Distinct().ToArrayAsync(ct);
                var practice = await db.Set<PracticeEvidence>().AsNoTracking().Where(x => x.OwnerId == owner).ToArrayAsync(ct);
                var topics = concepts.Select(x => new
                {
                    x.Id, x.Name, x.Key, x.Description,
                    isFolder = children.Contains(x.Id) && !materialIds.Any(m => m.ConceptId == x.Id || materialLinks.Any(l => l.MaterialId == m.MaterialId && l.ConceptId == x.Id)) && !exerciseConcepts.Contains(x.Id) && !summaries.ContainsKey(x.Id),
                    estimate = PracticeEstimatePolicy.Estimate(practice.Where(p => p.ConceptId == x.Id)),
                    practiceEstimate = PracticeEstimatePolicy.Estimate(practice.Where(p => p.ConceptId == x.Id)),
                    experienceEstimate = retainedWork.SingleOrDefault(w => w.ConceptId == x.Id)?.Value,
                    practiceHelpCount = practice.Count(p => p.ConceptId == x.Id && p.Weight < 1),
                    learningFamilies = practice.Where(p => p.ConceptId == x.Id).Select(p=>p.Family).Distinct().Count(),
                    codeChecks = checkConcepts.Count(id => id == x.Id)
                }).ToArray();
                return Results.Ok(new
                {
                    account = new { account.DisplayName, account.Email, account.CreatedAt, account.Version, avatar = focus?.Avatar ?? "robot" },
                    focus = new { specialization = focus?.Specialization ?? "", stack = string.Join(", ", technologies.Select(x => x.Name).Concat(retainedTechnologies.Select(x => x.Name)).Distinct().Order()) },
                    technologies,
                    retainedTechnologies,
                    specializations = DeveloperSpecializations.All,
                    statistics = new
                    {
                        assessedTopics = topics.Count(x => x.practiceEstimate is not null || x.experienceEstimate is not null), totalTopics = topics.Count(x => !x.isFolder),
                        codeChecks = await db.Set<CodeQuizAssessment>().CountAsync(x => x.OwnerId == owner, ct)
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
