using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Sensei.Client.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportPresentation(string Title, string Summary);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinalReportQuestion(string Id, Guid[] ConceptIds, string Prompt, string Answer,
    double? Score, string Feedback, string Criterion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FollowsUpQuestionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? AssistanceUsed = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? AnswerAware = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinalReportFinding(string Id, string Path, int SourceLine, string Severity, string Message,
    string Reason, string SuggestedAction, string Confidence, string[] Limitations, string Resolution, string Explanation);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinalReportReview(Guid Id, int Revision, DateTimeOffset CompletedAt, int RulesRevision,
    string[] Limitations, FinalReportFinding[] Findings);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportFileChange(string Path, int Added, int Removed, string? Summary);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkReportSubmission(Guid Id, int SchemaVersion, Guid OrganizationId, Guid ProjectId,
    Guid RepositoryId, Guid CheckId, int CheckRevision, string Fingerprint, ReportPresentation Presentation,
    string Model, bool Assisted, bool AnswerAware, DateTimeOffset CompletedAt, FinalReportQuestion[] Questions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FinalReportReview? Review = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExternalContextSnapshot? ExternalContext = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? ContextWarningAccepted = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReportFileChange[]? FileChanges = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] VerificationResult? Verification = null);
public sealed record WorkReportReceipt(Guid Id, string Digest, string Path, DateTimeOffset SubmittedAt, DateTimeOffset DetailsExpireAt);

public static class ReportCardContract
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static string Digest<T>(T value) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, Json)));
    public static bool Text(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) && value.Length <= maximum &&
        !value.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));
    // Structural/recognizable-content guard, not a guarantee of semantic redaction.
    public static bool Prohibited(string text) => Regex.IsMatch(text,
        @"```|\b(?:sk-|ghp_|glpat-)[\w-]{8,}|-----BEGIN [A-Z ]*PRIVATE KEY|[A-Za-z]:\\|(?:^|\n)\s*(?:namespace\s+|using\s+\w+[.;]|(?:public|private|internal)\s+(?:static\s+)?(?:class|void|async|sealed)\b)|(?:^|\n)(?:diff --git|@@ |--- a/|\+\+\+ b/)",
        RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
    public static void ValidatePresentation(ReportPresentation value, bool portable = false)
    {
        if (value is null || !Text(value.Title, 240) || !Text(value.Summary, 2000) || Prohibited(value.Title + "\n" + value.Summary) ||
            portable && Regex.IsMatch(value.Title + " " + value.Summary, @"https?://|www\.|[\w.+-]+@[\w.-]+\.|(?:^|\s)/(?:home|Users|var|etc)/", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)))
            throw new ArgumentException("invalid_report_presentation");
    }
    public static bool ValidChange(ReportFileChange f) =>
        f is not null && Text(f.Path, 500) && !f.Path.Any(char.IsControl) && !f.Path.Contains('\\') &&
        !f.Path.Contains(':') && !f.Path.Split('/').Any(x => x is "." or ".." or "") && !Prohibited(f.Path) &&
        f.Added is >= 0 and <= 1000000 && f.Removed is >= 0 and <= 1000000 &&
        (f.Summary is null || Text(f.Summary, 320) && !f.Summary.Any(char.IsControl) && !Prohibited(f.Summary) &&
         !f.Summary.Contains("://") && f.Summary.IndexOfAny(['{','}',';','\u0060']) < 0);
    public static void Validate(WorkReportSubmission value)
    {
        if (value is null || value.Id == Guid.Empty || value.CheckId != value.Id || value.SchemaVersion is not (1 or 2 or 3) ||
            value.OrganizationId == Guid.Empty || value.ProjectId == Guid.Empty || value.RepositoryId == Guid.Empty || value.CheckRevision < 1 ||
            value.Fingerprint is not { Length: 64 } || value.Fingerprint.Any(c => !Uri.IsHexDigit(c)) ||
            value.Questions is not { Length: <= CodeQuizContract.MaximumQuestions } || value.Questions.Any(q => q is null) ||
            value.Questions.Select(q => q.Id).Distinct().Count() != value.Questions.Length)
            throw new ArgumentException("invalid_work_report");
        if ((value.SchemaVersion == 3) != (value.Verification is not null) ||
            value.SchemaVersion == 3 && (value.Mode != "Reviewed" || value.Review is null))
            throw new ArgumentException("invalid_verification");
        var hotfix = value.SchemaVersion == 2 && value.Mode == "HOTFIX";
        if (value.SchemaVersion == 1 && (value.Mode is not null || value.Review is not null) ||
            value.SchemaVersion == 2 && value.Mode is not ("Reviewed" or "HOTFIX") ||
            hotfix && (value.Questions.Length != 0 || value.Review is not null || value.CompletedAt != default || value.Model != "" || value.Assisted || value.AnswerAware) ||
            !hotfix && (value.Questions.Length == 0 || value.CompletedAt == default || !Text(value.Model, 200)) ||
            value.Mode == "Reviewed" && value.Review is null)
            throw new ArgumentException("invalid_work_report");
        if (value.ExternalContext is not null)
        {
            if (value.SchemaVersion is not (2 or 3) || value.Mode is not ("Reviewed" or "HOTFIX")) throw new ArgumentException("invalid_work_report_context");
            ExternalContextContract.Validate(value.ExternalContext);
            if (value.ExternalContext.OrganizationId != value.OrganizationId || value.ExternalContext.ProjectId != value.ProjectId || value.ExternalContext.RepositoryId != value.RepositoryId)
                throw new ArgumentException("invalid_work_report_context");
        }
        else if (value.ContextWarningAccepted is not null) throw new ArgumentException("invalid_work_report_context");
        if (value.FileChanges is { } files && (value.Mode != "Reviewed" || files.Length is < 1 or > 100 ||
            files.Any(f => !ValidChange(f)) || files.Select(f => f.Path).Distinct(StringComparer.Ordinal).Count() != files.Length))
            throw new ArgumentException("invalid_work_report_files");
        ValidatePresentation(value.Presentation);
        if (value.Review is { } r)
        {
            if (r.Id == Guid.Empty || r.Revision < 1 || r.RulesRevision < 0 || r.CompletedAt == default || r.CompletedAt > value.CompletedAt ||
                r.Findings is not { Length: <= 60 } || r.Limitations is not { Length: <= 120 } || r.Limitations.Any(x => !Text(x, 1000) || Prohibited(x)) ||
                r.Findings.Any(f => f is null) || r.Findings.Select(f => f.Id).Distinct().Count() != r.Findings.Length)
                throw new ArgumentException("invalid_report_review");
            foreach (var f in r.Findings)
                if (!Text(f.Id, 40) || !Text(f.Path, 500) || f.Path.StartsWith('/') || f.Path.Contains(':') || f.Path.Split('/').Any(x => x is "." or ".." or "") || f.SourceLine < 1 ||
                    f.Severity is not ("Info" or "Low" or "Medium" or "High") || f.Confidence is not ("High" or "Medium" or "Low") ||
                    !Text(f.Message, 1000) || !Text(f.Reason, 2000) || !Text(f.SuggestedAction, 2000) || !Text(f.Explanation, 2000) ||
                    f.Resolution is not ("Disputed" or "Left") || f.Limitations is not { Length: <= 30 } || f.Limitations.Any(x => !Text(x, 1000)) ||
                    Prohibited(JsonSerializer.Serialize(f, Json))) throw new ArgumentException("invalid_report_finding");
        }
        value.Verification?.Validate(value.Questions);
        foreach (var q in value.Questions)
            if (!Text(q.Id, 40) || q.ConceptIds is not { Length: >= 1 and <= 8 } || q.ConceptIds.Any(id => id == Guid.Empty) ||
                q.ConceptIds.Distinct().Count() != q.ConceptIds.Length || !Text(q.Prompt, 3000) || !Text(q.Answer, 6000) ||
                !Text(q.Feedback, 4000) || !Text(q.Criterion, 4000) ||
                q.Score is { } score && (!double.IsFinite(score) || score < 0 || score > 1) ||
                Prohibited(q.Prompt + "\n" + q.Answer + "\n" + q.Feedback + "\n" + q.Criterion))
                throw new ArgumentException("work_report_contains_prohibited_content");
    }
}
