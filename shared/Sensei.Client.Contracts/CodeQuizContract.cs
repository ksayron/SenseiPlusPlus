using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sensei.Client.Contracts;

public sealed record CodeQuizQuestion(string Id, Guid ConceptId, string Prompt, string CodeReference,
    string Rubric, string Answer, double? Score, string Feedback,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid[]? AdditionalConceptIds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FollowsUpQuestionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? AssistanceUsed = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? AnswerAware = null);
public sealed record CodeQuizImport(Guid Id, int SchemaVersion, string StageFingerprint, string Title,
    string Model, CodeQuizQuestion[] Questions, bool Assisted, bool AnswerAware, DateTimeOffset CompletedAt, Guid? ReplacesId = null,
    Guid? AssessmentEpoch = null, WorkConceptUpdate[]? ExperienceUpdates = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReportPresentation? Presentation = null);
public sealed record ExperienceBaseline(Guid Epoch, WorkKnowledgeValue[] Concepts);
public sealed record CodeQuizReceipt(Guid Id, string Digest, string Path);

public static class CodeQuizContract
{
    public const int MaximumQuestions = 10;
    public static Guid[] Concepts(CodeQuizQuestion question) => new[] { question.ConceptId }.Concat(question.AdditionalConceptIds ?? []).ToArray();
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static void Validate(CodeQuizImport p)
    {
        if (p.Presentation is not null) ReportCardContract.ValidatePresentation(p.Presentation, portable: true);
        static bool Text(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s.Length <= max && !s.Contains('\0');
        if (p.Id == Guid.Empty || p.ReplacesId == Guid.Empty || p.ReplacesId == p.Id || p.SchemaVersion != 1 || p.StageFingerprint is null ||
            p.StageFingerprint.Length != 64 || p.StageFingerprint.Any(c => !Uri.IsHexDigit(c)) ||
            !Text(p.Title, 240) || !Text(p.Model, 160) || p.Questions is not { Length: >= 1 and <= MaximumQuestions } ||
            p.Questions.Any(q => q is null) || p.Questions.Select(q => q.Id).Distinct().Count() != p.Questions.Length ||
            p.CompletedAt == default || p.CompletedAt > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new ArgumentException("invalid_code_quiz");
        foreach (var q in p.Questions)
            if (!Text(q.Id, 40) || q.ConceptId == Guid.Empty || !Text(q.Prompt, 3000) ||
                !Text(q.CodeReference, 3000) || !Text(q.Rubric, 4000) || !Text(q.Answer, 6000) ||
                !Text(q.Feedback, 4000) || q.AdditionalConceptIds is { Length: > 7 } ||
                q.FollowsUpQuestionId is not null && (q.FollowsUpQuestionId == q.Id || !p.Questions.Any(x => x.Id == q.FollowsUpQuestionId)) ||
                Concepts(q).Any(id => id == Guid.Empty) || Concepts(q).Distinct().Count() != Concepts(q).Length ||
                q.Score is { } s && (!double.IsFinite(s) || s < 0 || s > 1))
                throw new ArgumentException("invalid_code_quiz_question");
    }
    public static string Digest(CodeQuizImport p) => Convert.ToHexStringLower(
        System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(p, Json)));
}
