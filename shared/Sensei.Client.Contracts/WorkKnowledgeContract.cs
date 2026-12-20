using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Sensei.Client.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkKnowledgeRequest(Guid ReviewId, Guid[] ConceptIds, string ModelRecipient,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? WorkOwnerId = null);
public sealed record WorkKnowledgeConnection(Guid Id, string PollSecret, string AuthorizationPath, DateTimeOffset ExpiresAt);
public sealed record WorkKnowledgePoll(Guid Id, string PollSecret);
public sealed record WorkKnowledgeAccess(string State, string? Capability, DateTimeOffset ExpiresAt);
public sealed record WorkKnowledgeValue(Guid ConceptId, double? Value, long Version);
public sealed record WorkKnowledgeSnapshot(Guid Id, Guid ReviewId, WorkKnowledgeValue[] Concepts, string ModelRecipient, DateTimeOffset ExpiresAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkConceptUpdate(Guid ConceptId, long BaseVersion, double? PreviousValue, double? NewValue,
    string State, string Feedback, string Assistance, bool AnswerAware,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkEvidenceFact[]? Evidence = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkEvidenceFact(string Kind, string Result, string Assistance, bool AnswerAware, bool FreshCase = false);

// Deliberately contains no code, question/answer, repository, employer or lead-report fields.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkKnowledgeReport(Guid Id, int SchemaVersion, Guid ReviewId, Guid SnapshotId, Guid FamilyId,
    int Revision, string Model, string AssessmentPolicy, DateTimeOffset AssessedAt,
    WorkConceptUpdate[] Concepts, Guid? ReplacesId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReportPresentation? Presentation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkEvidenceFact[]? Activities = null);
public sealed record WorkKnowledgeReceipt(Guid Id, string Digest, string State);

public static class WorkKnowledgeContract
{
    public const int MaximumConcepts = 40;
    // A linked transfer is structured evidence only. Apply this before transport and
    // independently at the server boundary: no user/model prose crosses into Personal.
    public static WorkKnowledgeReport CanonicalLinked(WorkKnowledgeReport report) => report with
    {
        Presentation = new("Knowledge assessment", "Concepts assessed during a code review."),
        Concepts = report.Concepts.Select(x => x with
        {
            Feedback = x.State == "Changed" ? "Independent assessment." : "No new estimate."
        }).ToArray()
    };

    public static bool SupportsEstimate(WorkEvidenceFact[] facts)
    {
        var helped = facts.Any(x => x.Kind == "UnderstandingAssessed" && x.Assistance != "None");
        return facts.Any(x => x.Kind == "UnderstandingAssessed" && x.Result is "Correct" or "Partial" or "Incorrect" &&
            !x.AnswerAware && x.Assistance == "None" && (!helped || x.FreshCase));
    }
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    public static string Digest(WorkKnowledgeReport value) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Json))));

    public static void ValidateRequest(WorkKnowledgeRequest value)
    {
        if (value.ReviewId == Guid.Empty || value.WorkOwnerId == Guid.Empty || value.ConceptIds is null || value.ConceptIds.Length is < 1 or > MaximumConcepts ||
            value.ConceptIds.Any(x => x == Guid.Empty) || value.ConceptIds.Distinct().Count() != value.ConceptIds.Length ||
            !Text(value.ModelRecipient, 200)) throw new ArgumentException("invalid_knowledge_request");
    }
    public static void Validate(WorkKnowledgeReport value)
    {
        if (value.Presentation is not null) ReportCardContract.ValidatePresentation(value.Presentation, portable: true);
        if (value.Activities is not null && (value.SchemaVersion != 2 || value.Activities.Length > 30 ||
            value.Activities.Any(e => e is null || e.Kind is not ("ExplanationReceived" or "CorrectionReported" or "FindingRejected" or "ModelAssistance" or "IndependentApplication") ||
                e.Result is not ("Observed" or "Unknown") || e.Assistance is not ("None" or "HintUsed" or "AnswerReviewed" or "ModelAssisted" or "AssistanceUsed" or "Unspecified"))))
            throw new ArgumentException("invalid_knowledge_activity");
        if (value.Id == Guid.Empty || value.ReviewId == Guid.Empty || value.SnapshotId == Guid.Empty || value.FamilyId == Guid.Empty ||
            value.SchemaVersion is not (1 or 2) || value.Revision < 1 || value.ReplacesId == Guid.Empty || value.ReplacesId == value.Id ||
            !Text(value.Model, 160) || !Text(value.AssessmentPolicy, 80) || value.AssessedAt == default ||
            value.Concepts is null || value.Concepts.Length is < 1 or > MaximumConcepts ||
            value.Concepts.Any(x => x is null) || value.Concepts.Select(x => x.ConceptId).Distinct().Count() != value.Concepts.Length)
            throw new ArgumentException("invalid_knowledge_report");
        foreach (var x in value.Concepts)
        {
            if (value.SchemaVersion == 1 && x.Evidence is not null || value.SchemaVersion == 2 &&
                (x.Evidence is not { Length: >= 1 and <= 100 } || x.Evidence.Any(e => e is null ||
                    e.Kind is not ("TechnologyObserved" or "ExplanationReceived" or "CorrectionReported" or "FindingRejected" or "ModelAssistance" or "UnderstandingAssessed" or "IndependentApplication") ||
                    e.Result is not ("Correct" or "Partial" or "Incorrect" or "Unassessed" or "Observed" or "Unknown") ||
                    e.Assistance is not ("None" or "HintUsed" or "AnswerReviewed" or "ModelAssisted" or "AssistanceUsed" or "Unspecified")) ||
                 x.State == "Changed" && !SupportsEstimate(x.Evidence)))
                throw new ArgumentException("invalid_knowledge_evidence");
            if (x.ConceptId == Guid.Empty || x.BaseVersion < 0 || !Number(x.PreviousValue) || !Number(x.NewValue) ||
                !Text(x.Feedback, 800) || x.State is not ("Changed" or "Unchanged" or "Unassessed") ||
                x.Assistance is not ("None" or "HintUsed" or "AnswerReviewed" or "ModelAssisted" or "AssistanceUsed" or "Unspecified") ||
                x.State == "Changed" && (x.NewValue is null || x.NewValue == x.PreviousValue) ||
                x.State != "Changed" && x.NewValue != x.PreviousValue ||
                // General concept feedback only; never accept copied links, code fences, paths or credentials.
                Regex.IsMatch(x.Feedback, @"https?://|www\.|[\w.+-]+@[\w.-]+\.|```|[A-Za-z]:\\|(?:^|\s)/(?:home|Users|var|etc)/|\b(?:sk-|ghp_|glpat-)[\w-]{8,}", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)))
                throw new ArgumentException("invalid_knowledge_concept");
        }
    }
    public static void ValidateAgainst(WorkKnowledgeReport value, WorkKnowledgeSnapshot snapshot)
    {
        Validate(value);
        if (value.SnapshotId != snapshot.Id || value.ReviewId != snapshot.ReviewId || value.Concepts.Length != snapshot.Concepts.Length ||
            value.Concepts.Any(x => !snapshot.Concepts.Any(s => s.ConceptId == x.ConceptId && s.Version == x.BaseVersion && s.Value == x.PreviousValue)))
            throw new ArgumentException("knowledge_snapshot_mismatch");
    }
    private static bool Number(double? x) => x is null || double.IsFinite(x.Value) && x.Value is >= 0 and <= 1;
    private static bool Text(string? x, int max) => !string.IsNullOrWhiteSpace(x) && x.Length <= max && !x.Any(char.IsControl);
}
