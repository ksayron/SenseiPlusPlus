using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.Authentication;
using Sensei.Modules.Evidence.Application;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Integrations;

public sealed record CodeQuizImpact(Guid ConceptId, double? Before, double? After, double? Score, bool Applied, Guid? ObservationId);

internal sealed class CodeQuizOwnerMapping : IEntityTypeConfiguration<CodeQuizAssessment>
{
    public void Configure(EntityTypeBuilder<CodeQuizAssessment> b) => b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
}
internal sealed class CodeQuizConceptMapping : IEntityTypeConfiguration<CodeQuizConceptContribution>
{
    public void Configure(EntityTypeBuilder<CodeQuizConceptContribution> b) => b.HasOne<Concept>().WithMany().HasForeignKey(x => x.ConceptId).OnDelete(DeleteBehavior.Restrict);
}
internal sealed class FocusOwnerMapping : IEntityTypeConfiguration<DeveloperFocus>
{
    public void Configure(EntityTypeBuilder<DeveloperFocus> b) => b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
}

public static class CodeQuizEndpoints
{
    public static void MapCodeQuizzes(this WebApplication app)
    {
        app.MapGet("/api/v1/agent/code-check-concepts", async (SenseiDbContext db, CancellationToken ct) =>
        {
            // Assessment concepts describe the code, regardless of whether editorial
            // publication has made a lesson available for that concept yet.
            return await db.Set<Concept>().Where(x => x.IsActive).OrderBy(x => x.Key).Take(1000).Select(x => new AgentConcept(x.Id, x.Name)).ToArrayAsync(ct);
        }).WithName("GetCodeCheckConcepts").RequireAuthorization(AgentOAuth.ConceptPolicy).WithMetadata(new AgentBearerEndpoint());

        app.MapGet("/api/v1/agent/experience-baseline", async (HttpContext c, SenseiDbContext db, CancellationToken ct) =>
        {
            var epoch = await db.Set<AssessmentEpoch>().AsNoTracking().SingleAsync(ct);
            var owner = c.OwnerId();
            if (!await db.Set<UserAccount>().AnyAsync(x=>x.Id==owner&&x.AccountType==AccountType.Personal,ct))
                throw new ApiContractException("personal_account_required",403,"Personal account required","Own-project experience belongs to a Personal account.");
            var states = await db.Set<Sensei.Host.AccountLinks.RetainedWorkKnowledge>().AsNoTracking().Where(x => x.PersonalId == owner).ToArrayAsync(ct);
            var ids = await db.Set<Concept>().Where(x => x.IsActive).Select(x => x.Id).ToArrayAsync(ct);
            return new ExperienceBaseline(epoch.Token, ids.Select(id => { var state=states.SingleOrDefault(x=>x.ConceptId==id);return new WorkKnowledgeValue(id,state?.Value,state?.Version??0); }).ToArray());
        }).WithName("GetExperienceBaseline").RequireAuthorization(AgentOAuth.QuizPolicy).WithMetadata(new AgentBearerEndpoint());

        app.MapPost("/api/v1/agent/code-checks", async (HttpContext c, SenseiDbContext db, TransactionRunner tx, KnowledgeService knowledge, TimeProvider clock) =>
        {
            var p = await c.Request.ReadFromJsonAsync<CodeQuizImport>(CodeQuizContract.Json, c.RequestAborted) ?? throw new ArgumentException("code_quiz_required");
            CodeQuizContract.Validate(p);
            var owner = c.OwnerId(); var digest = CodeQuizContract.Digest(p); var created = false;
            if (!await db.Set<UserAccount>().AnyAsync(x=>x.Id==owner&&x.AccountType==AccountType.Personal,c.RequestAborted))
                throw new ApiContractException("personal_account_required",403,"Personal account required","Own-project experience belongs to a Personal account.");
            var receipt = await tx.RunAsync(async () =>
            {
                await tx.LockAsync("administration:accounts", c.RequestAborted);
                await tx.LockAsync("account-links:mutation", c.RequestAborted);
                await tx.LockAsync($"learning:owner:{owner}", c.RequestAborted);
                var previous = await db.Set<CodeQuizAssessment>().SingleOrDefaultAsync(x => x.Id == p.Id && x.OwnerId == owner, c.RequestAborted);
                if (previous is not null)
                {
                    if (previous.Digest != digest) throw new InvalidOperationException("code_quiz_identity_conflict");
                    // Older installed extensions accept this path; the client redirects it to Work.
                    return new CodeQuizReceipt(previous.Id, digest, $"/learn/code-checks?check={previous.Id}");
                }
                if (await db.Set<CodeQuizAssessment>().AnyAsync(x => x.Id == p.Id, c.RequestAborted)) throw new ResourceNotFoundException();
                var ids = p.Questions.SelectMany(CodeQuizContract.Concepts).Distinct().Order().ToArray();
                if (p.ReplacesId is { } replacedId)
                {
                    var replaced = await db.Set<CodeQuizAssessment>().SingleOrDefaultAsync(x => x.Id == replacedId && x.OwnerId == owner, c.RequestAborted)
                        ?? throw new ResourceNotFoundException();
                    var prior = JsonSerializer.Deserialize<CodeQuizImport>(replaced.PayloadJson, CodeQuizContract.Json)!;
                    if (replaced.StageFingerprint != p.StageFingerprint || !prior.Questions.SelectMany(CodeQuizContract.Concepts).Distinct().Order().SequenceEqual(ids))
                        throw new InvalidOperationException("code_check_replacement_changed");
                }
                if (await db.Set<Concept>().CountAsync(x => ids.Contains(x.Id) && x.IsActive, c.RequestAborted) != ids.Length)
                    throw new ArgumentException("unknown_code_quiz_concept");
                foreach (var id in ids) await tx.LockAsync($"knowledge:{owner}:{id}", c.RequestAborted);
                var now = clock.GetUtcNow();
                var assessment = new CodeQuizAssessment { Id = p.Id, OwnerId = owner, StageFingerprint = p.StageFingerprint,
                    Title = p.Title, Model = p.Model, PayloadJson = JsonSerializer.Serialize(p, CodeQuizContract.Json), Digest = digest, ReceivedAt = now };
                db.Add(assessment);
                var impacts = new List<CodeQuizImpact>();
                var epoch = await db.Set<AssessmentEpoch>().SingleAsync(c.RequestAborted);
                if (p.AssessmentEpoch != epoch.Token || p.CompletedAt < epoch.ResetAt || p.ExperienceUpdates is null)
                    throw new ApiContractException("assessment_epoch_changed", 409, "Refresh experience baseline and reassess", "Old test assessments cannot be imported.");
                var family = new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("own-project:" + p.StageFingerprint))[..16]);
                var previousReport = await db.Set<Sensei.Host.AccountLinks.PrivateKnowledgeReport>().SingleOrDefaultAsync(x=>x.PersonalId==owner&&x.FamilyId==family&&x.State=="Applied",c.RequestAborted);
                if (previousReport is null ? p.ReplacesId is not null : p.ReplacesId != previousReport.Id)
                    throw new InvalidOperationException("experience_replacement_required");
                var revision = previousReport is null ? 1 : JsonSerializer.Deserialize<WorkKnowledgeReport>(previousReport.Payload,WorkKnowledgeContract.Json)!.Revision+1;
                var experienceReport = new WorkKnowledgeReport(p.Id,p.ExperienceUpdates.All(x=>x.Evidence is not null)?2:1,p.Id,epoch.Token,family,revision,p.Model,"own-project-experience-v2",p.CompletedAt,p.ExperienceUpdates,p.ReplacesId,p.Presentation);
                WorkKnowledgeContract.Validate(experienceReport);
                if(previousReport is not null) { previousReport.State="Superseded";await db.SaveChangesAsync(c.RequestAborted); }
                db.Add(new Sensei.Host.AccountLinks.PrivateKnowledgeReport { Id=p.Id,PersonalId=owner,AuthorizationId=Guid.Empty,FamilyId=family,ReplacesId=p.ReplacesId,
                    Payload=JsonSerializer.Serialize(experienceReport,WorkKnowledgeContract.Json),Digest=WorkKnowledgeContract.Digest(experienceReport),State="Applied",CreatedAt=now,AppliedAt=now,
                    Sequence=(await db.Set<Sensei.Host.AccountLinks.PrivateKnowledgeReport>().Where(x=>x.PersonalId==owner).MaxAsync(x=>(long?)x.Sequence,c.RequestAborted)??0)+1 });
                if (!p.ExperienceUpdates.Select(x => x.ConceptId).Order().SequenceEqual(ids)) throw new ArgumentException("experience_updates_required");
                await tx.LockAsync($"retained-work:{owner}", c.RequestAborted);
                foreach (var update in p.ExperienceUpdates)
                {
                    var state = await db.Set<Sensei.Host.AccountLinks.RetainedWorkKnowledge>().SingleOrDefaultAsync(x => x.PersonalId == owner && x.ConceptId == update.ConceptId, c.RequestAborted);
                    if ((state?.Version ?? 0) != update.BaseVersion || state?.Value != update.PreviousValue)
                        throw new ApiContractException("experience_baseline_stale", 412, "Refresh experience baseline and reassess", "The experience estimate changed.");
                    if (update.NewValue is { } v && (!double.IsFinite(v) || v < 0 || v > 1) || update.Feedback is not { Length: > 0 and <= 4000 } || update.State is not ("Changed" or "Unchanged" or "Unassessed"))
                        throw new ArgumentException("invalid_experience_update");
                    if (update.State != "Changed" && update.NewValue != update.PreviousValue) throw new ArgumentException("invalid_unchanged_experience");
                    var applied = update.State == "Changed";
                    if (applied)
                    {
                        if (state is null) { state = new() { PersonalId = owner, ConceptId = update.ConceptId }; db.Add(state); }
                        state.Value = update.NewValue; state.Version++; state.ReportId = p.Id;
                    }
                    impacts.Add(new(update.ConceptId, update.PreviousValue, update.NewValue, null, applied, null));
                }
                assessment.ImpactJson = JsonSerializer.Serialize(impacts, CodeQuizContract.Json);
                created = true;
                return new CodeQuizReceipt(p.Id, digest, $"/learn/code-checks?check={p.Id}");
            }, c.RequestAborted);
            return Results.Json(receipt, CodeQuizContract.Json, statusCode: created ? 201 : 200);
        }).WithName("ImportCodeCheck").RequireAuthorization(AgentOAuth.QuizPolicy).WithMetadata(new AgentBearerEndpoint());

        app.MapGet("/api/v1/learning/code-checks", async (HttpContext c, SenseiDbContext db, KnowledgeService knowledge, Guid? check) =>
        {
            var owner = c.OwnerId(); var ct = c.RequestAborted;
            var checks = await db.Set<CodeQuizAssessment>().AsNoTracking().Where(x => x.OwnerId == owner).OrderByDescending(x => x.ReceivedAt).Take(30).ToArrayAsync(ct);
            if (check is { } requested && checks.All(x => x.Id != requested))
            {
                var selected = await db.Set<CodeQuizAssessment>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == requested && x.OwnerId == owner, ct);
                if (selected is not null) checks = [selected, ..checks];
            }
            var concepts = await db.Set<Concept>().AsNoTracking().Where(x => x.IsActive).ToArrayAsync(ct);
            var summaries = await knowledge.Summaries(owner, null, ct);
            var observations = await db.Set<EvidenceObservation>().AsNoTracking().Where(x => x.OwnerId == owner && x.Status == EvidenceStatus.Active).Select(x => x.Id).ToArrayAsync(ct);
            var activeCode = await db.Set<CodeQuizConceptContribution>().AsNoTracking().Where(x => x.OwnerId == owner && x.IsCurrent && observations.Contains(x.ObservationId)).ToArrayAsync(ct);
            var publishedPacks = await db.Set<LearningPackVersion>().Where(x => x.State == PublicationState.Published).Select(x => new { x.Id, x.ConceptId }).ToArrayAsync(ct);
            var published = publishedPacks.Select(x => x.Id).ToArray();
            var curatedConcepts = publishedPacks.Select(x => x.ConceptId).ToHashSet();
            var available = await db.Set<ExerciseVersion>().Where(x => x.Available && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value))).Select(x => x.PrimaryConceptId).Distinct().ToArrayAsync(ct);
            var focus = await db.Set<DeveloperFocus>().AsNoTracking().SingleOrDefaultAsync(x => x.OwnerId == owner, ct);
            var derivedFocus = new DeveloperFocus { Specialization = focus?.Specialization ?? "", Stack = string.Join(", ", (await WorkStack.Read(db, owner, ct)).Select(x => x.Name)) };
            var focusConcepts = new HashSet<Guid>();
            if (available.Length > 0 && (!string.IsNullOrWhiteSpace(DeveloperSpecializations.MatchingTerms(derivedFocus.Specialization))
                || !string.IsNullOrWhiteSpace(derivedFocus.Stack)))
            {
                var relations = await db.Set<ConceptRelation>().AsNoTracking().Where(x => x.Kind == RelationKind.PartOf).ToArrayAsync(ct);
                // Only exercise topics can be recommended; focus can also flow down from their ancestors.
                var scope = DeveloperFocusPolicy.RecommendationScope(available, relations);
                var focusMaterials = await db.Set<MaterialLocalization>().AsNoTracking()
                    .Where(x => x.Available && scope.Contains(x.ConceptId)
                        && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value))).ToArrayAsync(ct);
                focusConcepts = DeveloperFocusPolicy.MatchingConcepts(derivedFocus, concepts, relations, focusMaterials);
            }

            // A check counts once per concept, even across follow-ups and secondary IDs.
            // Keep this index request-local: the selection is already scoped to the owner.
            var reports = checks.Select(x => new
            {
                x.Id, x.Title, x.Model, x.ReceivedAt,
                payload = JsonSerializer.Deserialize<CodeQuizImport>(x.PayloadJson, CodeQuizContract.Json)
                    ?? throw new JsonException("Missing code check payload."),
                impacts = JsonSerializer.Deserialize<CodeQuizImpact[]>(x.ImpactJson, CodeQuizContract.Json)
            }).ToArray();
            var counts = new Dictionary<Guid, int>();
            foreach (var report in reports)
                foreach (var conceptId in report.payload.Questions.SelectMany(CodeQuizContract.Concepts).Distinct())
                    counts[conceptId] = counts.GetValueOrDefault(conceptId) + 1;
            var knowledgeByConcept = summaries.ToDictionary(x => x.ConceptId);
            var availableIds = available.ToHashSet();
            var activeCodeIds = activeCode.Select(x => x.ConceptId).ToHashSet();
            return Results.Ok(new
            {
                focus = new { specialization = focus?.Specialization ?? "", stack = derivedFocus.Stack },
                checks = reports,
                concepts = concepts.Where(x => counts.ContainsKey(x.Id) || knowledgeByConcept.ContainsKey(x.Id))
                    .Select(x => new
                    {
                        conceptId = x.Id, x.Name, estimate = knowledgeByConcept.GetValueOrDefault(x.Id)?.InternalEstimate,
                        learningFamilies = knowledgeByConcept.GetValueOrDefault(x.Id)?.FamilyCount ?? 0,
                        codeChecks = counts.GetValueOrDefault(x.Id), available = availableIds.Contains(x.Id)
                    }),
                recommendations = concepts.Where(x => availableIds.Contains(x.Id)).Select(x => new
                    {
                        concept = x, score = knowledgeByConcept.GetValueOrDefault(x.Id)?.InternalEstimate,
                        weak = activeCodeIds.Contains(x.Id) && knowledgeByConcept.GetValueOrDefault(x.Id)?.InternalEstimate is < .75,
                        profile = focusConcepts.Contains(x.Id)
                    })
                    .Where(x => x.weak || x.profile).OrderByDescending(x => x.weak).ThenByDescending(x => curatedConcepts.Contains(x.concept.Id)).ThenBy(x => x.score ?? .5).ThenBy(x => x.concept.Key).Take(6)
                    .Select(x => new { id = x.concept.Id, name = x.concept.Name, reason = x.weak ? "A code check found a gap in this concept." : "Matches your specialization and technology stack." })
            });
        }).WithName("ListCodeChecks").RequireAuthorization();

        // Kept as an explicit retirement response for old clients; stack is derived.
        app.MapPut("/api/v1/learning/developer-focus", () => Results.Problem(statusCode: 410, title: "Edit specialization in your profile; stack is derived from work evidence."))
            .RequireAuthorization().WithName("UpdateDeveloperFocus");
    }
}
