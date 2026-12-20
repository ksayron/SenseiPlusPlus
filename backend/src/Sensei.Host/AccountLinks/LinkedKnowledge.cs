using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Sensei.Client.Contracts;
using Sensei.Host.Authentication;
using Sensei.Host.Reports;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;
using static Sensei.Host.AccountLinks.AccountLinkService;

namespace Sensei.Host.AccountLinks;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LinkedKnowledgeRequest(Guid ReviewId, Guid[] ConceptIds, string ModelRecipient, Guid WorkOwnerId,
    Guid OrganizationId, Guid ProjectId, Guid RepositoryId, string Provider, int RecipientRevision, Guid? PriorAuthorizationId = null);
public sealed record LinkedKnowledgeAccess(Guid Id, string Capability, DateTimeOffset ExpiresAt);

public sealed partial class WorkKnowledgeService
{
    // Native polling uses a SHA-256 hex digest. This marker cannot match a poll secret.
    private const string LinkedMarker = "linked-v1";
    private sealed record LinkedScope(Guid Organization, Guid Project, Guid Repository, string Provider, int Revision,
        int PolicyVersion, Guid Grant, string Secret);
    private LinkedScope Scope(KnowledgeReviewAuthorization row) => Read<LinkedScope>(Protector.Unprotect(row.ProtectedCapability));
    private static WorkKnowledgeSnapshot Blind(WorkKnowledgeSnapshot snapshot) => snapshot with
    {
        Concepts = snapshot.Concepts.Select(x => new WorkKnowledgeValue(x.ConceptId, null, 0)).ToArray()
    };
    private static string ReceiptDigest(PrivateKnowledgeReport row) => string.IsNullOrEmpty(row.PreparationJson)
        ? row.Digest : Read<KnowledgePreparation>(row.PreparationJson).LinkedInputDigest ?? row.Digest;

    public Task<LinkedKnowledgeAccess> Linked(Guid actor, Guid grant, LinkedKnowledgeRequest input, CancellationToken ct)
        => tx.RunAsync<LinkedKnowledgeAccess>(async () =>
    {
        WorkKnowledgeContract.ValidateRequest(new(input.ReviewId, input.ConceptIds, input.ModelRecipient, input.WorkOwnerId));
        await links.Lock(ct);
        var account = await links.Account(actor, ct);
        if (account.AccountType != AccountType.Work || actor != input.WorkOwnerId || account.OrganizationId != input.OrganizationId)
            throw Error("knowledge_context_mismatch", 403);
        var link = await db.Set<PersonalWorkLink>().AsNoTracking().SingleOrDefaultAsync(x => x.Active && x.WorkId == actor, ct)
            ?? throw Error("account_link_required", 403);
        await Permit(link, ct);
        var policy = await Policy(input.OrganizationId, ct);
        var ids = input.ConceptIds.Order().ToArray();
        var row = await db.Set<KnowledgeReviewAuthorization>().SingleOrDefaultAsync(x => x.LinkId == link.Id &&
            x.WorkId == actor && x.ReviewId == input.ReviewId && x.PollHash == LinkedMarker, ct);
        if (input.PriorAuthorizationId.HasValue && row?.Id != input.PriorAuthorizationId)
            throw Error("knowledge_context_mismatch", 403);
        var scope = new LinkedScope(input.OrganizationId, input.ProjectId, input.RepositoryId, input.Provider,
            input.RecipientRevision, policy.Version, grant, Secret());
        if (row is null)
        {
            row = new KnowledgeReviewAuthorization { WorkId = actor, PersonalId = link.PersonalId, LinkId = link.Id,
                ReviewId = input.ReviewId, PollHash = LinkedMarker, ConceptIdsJson = Write(ids), ModelRecipient = input.ModelRecipient,
                State = "Approved", WorkStamp = await links.Stamp(actor), PersonalStamp = await links.Stamp(link.PersonalId) };
            db.Add(row);
        }
        else
        {
            if (row.State != "Approved" || row.PersonalId != link.PersonalId || row.ModelRecipient != input.ModelRecipient ||
                !Read<Guid[]>(row.ConceptIdsJson).SequenceEqual(ids) || row.WorkStamp != await links.Stamp(actor) ||
                row.PersonalStamp != await links.Stamp(link.PersonalId)) throw Error("knowledge_context_mismatch", 403);
            var old = Scope(row);
            if ((old with { Grant = grant, Secret = scope.Secret }) != scope) throw Error("knowledge_context_mismatch", 403);
            if (old.Grant == grant && row.ExpiresAt > Now.AddMinutes(1))
            {
                await CheckLinked(row, old, ct);
                return new(row.Id, old.Secret, row.ExpiresAt);
            }
        }
        await CheckLinked(row, scope, ct);
        row.ExpiresAt = Now.AddMinutes(10);
        row.CapabilityHash = Hash(scope.Secret);
        row.ProtectedCapability = Protector.Protect(Write(scope));
        row.SnapshotJson = Write(string.IsNullOrEmpty(row.SnapshotJson) ? await MakeSnapshot(row, ct)
            : Read<WorkKnowledgeSnapshot>(row.SnapshotJson) with { ExpiresAt = row.ExpiresAt });
        return new(row.Id, scope.Secret, row.ExpiresAt);
    }, ct);

    private async Task CheckLinked(KnowledgeReviewAuthorization row, LinkedScope scope, CancellationToken ct)
    {
        var actor = row.WorkId!.Value;
        if (!await db.Set<CliGrant>().AsNoTracking().AnyAsync(x => x.Id == scope.Grant && x.OwnerId == actor &&
            !x.Revoked && x.ExpiresAt > Now && x.SecurityStamp == row.WorkStamp, ct)) throw Error("knowledge_authorization_expired", 401);
        if ((await links.Account(actor, ct)).OrganizationId != scope.Organization ||
            (await Policy(scope.Organization, ct)).Version != scope.PolicyVersion) throw Error("knowledge_context_mismatch", 403);
        var options = await models.QuizModels(actor, scope.Organization, scope.Project, scope.Repository, ct);
        var model = scope.Provider switch { "gateway" => options.Gateway, "codex_cli" => options.Cli, _ => null };
        if (model is not { Enabled: true } || model.Endpoint != row.ModelRecipient || model.RecipientRevision != scope.Revision)
            throw Error("knowledge_context_mismatch", 403);
        var access = await permissions.InspectAsync(scope.Organization, actor, scope.Repository, ct);
        if (access.Decision != ExternalRepositoryDecision.Allowed || access.ExpiresAt is not { } expiry || expiry <= Now)
            throw Error("knowledge_context_mismatch", 403);
        if (await db.Set<WorkReport>().AnyAsync(x => x.Id == row.ReviewId && (x.AuthorId != actor ||
            x.OrganizationId != scope.Organization || x.ProjectId != scope.Project || x.RepositoryId != scope.Repository ||
            (x.Mode != "Quiz" && x.Mode != "Reviewed") || x.Model != model.Model), ct)) throw Error("knowledge_context_mismatch", 403);
        var ids = Read<Guid[]>(row.ConceptIdsJson);
        if (await db.Set<Concept>().CountAsync(x => x.IsActive && ids.Contains(x.Id), ct) != ids.Length)
            throw Error("unknown_knowledge_concept", 400);
    }

    private async Task<WorkKnowledgeReport> PrepareLinked(KnowledgeReviewAuthorization auth, WorkKnowledgeReport input, CancellationToken ct)
    {
        var scope = Scope(auth);
        var actual = Read<WorkKnowledgeSnapshot>(auth.SnapshotJson);
        WorkKnowledgeContract.ValidateAgainst(input, Blind(actual));
        if (input.SchemaVersion != 2 || input.AssessmentPolicy != "work-knowledge-agent-v2" ||
            input.Model != (scope.Provider == "codex_cli" ? "Codex CLI" : "Work model") ||
            input.FamilyId != auth.ReviewId || input.ReplacesId != null)
            throw Error("knowledge_context_mismatch", 403);
        if (await db.Set<PrivateKnowledgeReport>().AnyAsync(x => x.AuthorizationId == auth.Id, ct))
            throw Error("knowledge_report_conflict");
        string[] names = [
            await db.Set<Organization>().Where(x => x.Id == scope.Organization).Select(x => x.Name).SingleAsync(ct),
            await db.Set<ProductProject>().Where(x => x.Id == scope.Project).Select(x => x.Name).SingleAsync(ct),
            await db.Set<RegisteredRepository>().Where(x => x.Id == scope.Repository).Select(x => x.Name).SingleAsync(ct)
        ];
        foreach (var text in input.Concepts.Select(x => x.Feedback).Append(input.Presentation?.Title ?? "").Append(input.Presentation?.Summary ?? ""))
            if (ReportCardContract.Prohibited(text) || names.Any(n => !string.IsNullOrWhiteSpace(n) && text.Contains(n, StringComparison.OrdinalIgnoreCase)) ||
                Regex.IsMatch(text, @"[{}]|=>|\b(?:return|throw|var|const|let)\s+[^;]{1,160};|\b(?:answer|response|ответ|code|код)\s*:|\w+\.\w+\s*\(", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)))
                throw Error("knowledge_not_portable", 400);
        // Only Personal sees the real baseline. Unassessed observations cannot erase an existing estimate.
        // Private storage never receives free text from the developer, model, or employer.
        // The transport receipt still acknowledges the original submission, not this Personal-only projection.
        input = WorkKnowledgeContract.CanonicalLinked(input);
        return input with
        {
            Concepts = input.Concepts.Select(x =>
            {
                var previous = actual.Concepts.Single(c => c.ConceptId == x.ConceptId);
                return x with
                {
                    BaseVersion = previous.Version,
                    PreviousValue = previous.Value,
                    NewValue = x.State == "Changed" ? x.NewValue : previous.Value,
                    State = x.State == "Changed" && x.NewValue == previous.Value ? "Unchanged" : x.State
                };
            }).ToArray()
        };
    }
}
