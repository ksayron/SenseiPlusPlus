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

        app.MapPost("/api/v1/agent/code-checks", async (HttpContext c, SenseiDbContext db, TransactionRunner tx, KnowledgeService knowledge, TimeProvider clock) =>
        {
            var p = await c.Request.ReadFromJsonAsync<CodeQuizImport>(CodeQuizContract.Json, c.RequestAborted) ?? throw new ArgumentException("code_quiz_required");
            CodeQuizContract.Validate(p);
            var owner = c.OwnerId(); var digest = CodeQuizContract.Digest(p); var created = false;
            var receipt = await tx.RunAsync(async () =>
            {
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
                foreach (var concept in ids)
                {
                    var before = (await knowledge.Summaries(owner, concept, c.RequestAborted)).SingleOrDefault()?.InternalEstimate;
                    var graded = p.Questions.Where(q => CodeQuizContract.Concepts(q).Contains(concept) && q.Score != null).ToArray();
                    var score = graded.Length == 0 ? (double?)null : graded.Average(q => q.Score!.Value);
                    var duplicate = await db.Set<CodeQuizConceptContribution>().SingleOrDefaultAsync(x => x.OwnerId == owner && x.ConceptId == concept && x.StageFingerprint == p.StageFingerprint && x.IsCurrent, c.RequestAborted);
                    if (p.ReplacesId is { } expected && duplicate is not null && duplicate.AssessmentId != expected) throw new InvalidOperationException("code_check_replacement_changed");
                    if (duplicate is not null && p.ReplacesId is null || duplicate is null && (score is null || p.AnswerAware))
                    { impacts.Add(new(concept, before, before, score, false, null)); continue; }
                    if (duplicate is not null)
                    {
                        var old = await db.Set<EvidenceObservation>().SingleAsync(x => x.Id == duplicate.ObservationId && x.OwnerId == owner, c.RequestAborted);
                        if (old.Status is EvidenceStatus.Active or EvidenceStatus.Disputed) { old.ChangeStatus(EvidenceStatus.Superseded, old.Version); knowledge.RecordStatus(old); }
                        duplicate.IsCurrent = false;
                        // Release the active-group unique key within the same transaction before inserting its replacement.
                        await db.SaveChangesAsync(c.RequestAborted);
                    }
                    if (score is null || p.AnswerAware)
                    {
                        await knowledge.RebuildAsync(owner, concept, c.RequestAborted);
                        var unscored = db.ChangeTracker.Entries<KnowledgeState>().Single(x => x.Entity.OwnerId == owner && x.Entity.ConceptId == concept).Entity.Estimate;
                        impacts.Add(new(concept, before, unscored, score, true, null)); continue;
                    }
                    var observation = EvidenceObservation.Create(owner, concept, "Code understanding", EvidenceSignalKind.ClientReportedAssessment,
                        EvidenceSourceKind.CodeQuizAssessment, p.Id, p.Assisted ? AssistanceLevel.ReferenceReviewed : AssistanceLevel.None,
                        $"Local AI code check; model={p.Model}; knowledge-code-v1; client reported", now);
                    db.Add(observation);
                    var contribution = new CodeQuizConceptContribution { OwnerId = owner, AssessmentId = p.Id, ConceptId = concept,
                        ObservationId = observation.Id, StageFingerprint = p.StageFingerprint, Score = score.Value, Assisted = p.Assisted, ReceivedAt = now };
                    db.Add(contribution);
                    await knowledge.RebuildAsync(owner, concept, c.RequestAborted, pendingCode: contribution);
                    var after = db.ChangeTracker.Entries<KnowledgeState>().Single(x => x.Entity.OwnerId == owner && x.Entity.ConceptId == concept).Entity.Estimate;
                    impacts.Add(new(concept, before, after, score, true, observation.Id));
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
            var focusMaterials = await db.Set<MaterialLocalization>().AsNoTracking().Where(x => x.Available && (x.PackVersionId == null || published.Contains(x.PackVersionId.Value))).ToArrayAsync(ct);
            var derivedFocus = new DeveloperFocus { Specialization = focus?.Specialization ?? "", Stack = string.Join(", ", (await WorkStack.Read(db, owner, ct)).Select(x => x.Name)) };
            var focusConcepts = DeveloperFocusPolicy.MatchingConcepts(derivedFocus, concepts, await db.Set<ConceptRelation>().AsNoTracking().Where(x => x.Kind == RelationKind.PartOf).ToArrayAsync(ct), focusMaterials);
            return Results.Ok(new
            {
                focus = new { specialization = focus?.Specialization ?? "", stack = derivedFocus.Stack },
                checks = checks.Select(x => new { x.Id, x.Title, x.Model, x.ReceivedAt, payload = JsonSerializer.Deserialize<CodeQuizImport>(x.PayloadJson, CodeQuizContract.Json), impacts = JsonSerializer.Deserialize<CodeQuizImpact[]>(x.ImpactJson, CodeQuizContract.Json) }),
                concepts = summaries.Select(s => new { s.ConceptId, name = concepts.FirstOrDefault(x => x.Id == s.ConceptId)?.Name ?? "Concept", estimate = s.InternalEstimate,
                    learningFamilies = s.FamilyCount, codeChecks = activeCode.Count(x => x.ConceptId == s.ConceptId), available = available.Contains(s.ConceptId) }),
                recommendations = concepts.Where(x => available.Contains(x.Id)).Select(x => new { concept = x, score = summaries.FirstOrDefault(s => s.ConceptId == x.Id)?.InternalEstimate,
                    weak = activeCode.Any(q => q.ConceptId == x.Id) && summaries.FirstOrDefault(s => s.ConceptId == x.Id)?.InternalEstimate is < .75, profile = focusConcepts.Contains(x.Id) })
                    .Where(x => x.weak || x.profile).OrderByDescending(x => x.weak).ThenByDescending(x => curatedConcepts.Contains(x.concept.Id)).ThenBy(x => x.score ?? .5).ThenBy(x => x.concept.Key).Take(6)
                    .Select(x => new { id = x.concept.Id, name = x.concept.Name, reason = x.weak ? "A code check found a gap in this concept." : "Matches your specialization and technology stack." })
            });
        }).WithName("ListCodeChecks").RequireAuthorization();

        // Kept as an explicit retirement response for old clients; stack is derived.
        app.MapPut("/api/v1/learning/developer-focus", () => Results.Problem(statusCode: 410, title: "Edit specialization in your profile; stack is derived from work evidence."))
            .RequireAuthorization().WithName("UpdateDeveloperFocus");
    }
}
