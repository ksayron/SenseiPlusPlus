using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Sensei.Modules.Learning.Domain;

public enum PublicationState { Draft, Reviewed, Published }
public sealed record ReferenceDefinition(string Key, string Title, string Url, string Section, string SourceVersion, DateOnly CheckedOn, string Summary);
public sealed record RubricCriterion(string Key, string Expectation, string[] ReferenceKeys);
public sealed record RubricDefinition(RubricCriterion[] Criteria, string[] AcceptedAlternatives, string[] Misconceptions);
public sealed record ScenarioDefinition(string Key, string Family, string Title, ExerciseType Type, ContentBlock[] Prompt,
    Interaction Interaction, EvaluationDefinition Evaluation, string[] Hints, RubricDefinition Rubric, int EstimatedSeconds = 90);
public sealed record LearningPackDefinition(string Key, int Revision, string Title, string Locale, string ConceptKey,
    string ConceptName, string Description, ContentBlock[] Lesson, ReferenceDefinition[] References, ScenarioDefinition[] Scenarios,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ConceptDifficulty? Difficulty = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? MaterialKey = null)
{
    // Array order is meaningful (lesson blocks, scenarios and criteria); record property order is fixed.
    [System.Text.Json.Serialization.JsonIgnore]
    public string Digest => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ContentJson.Write(this))));
    public static Guid Identity(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes("sensei-curated-v1:" + key)).AsSpan(0, 16));
    public Guid VersionId(string suffix) => Identity($"{Key}:{Revision}:{suffix}");

    public void Validate(DateOnly today)
    {
        static void KeyValue(string value) { if (value is null || !Regex.IsMatch(value, "^[a-z0-9][a-z0-9-]{1,100}$")) throw new ArgumentException("Content keys must be stable lowercase identifiers."); }
        static void Text(string value, int maximum) { if (string.IsNullOrWhiteSpace(value) || value.Length > maximum) throw new ArgumentException("Missing or oversized authored text."); }
        if (MaterialKey is not null && (string.IsNullOrWhiteSpace(MaterialKey) || MaterialKey.Length > 240)) throw new ArgumentException("Invalid material key.");
        KeyValue(Key); KeyValue(ConceptKey); Text(Title, 240); Text(ConceptName, 240); Text(Description, 4000);
        if (Revision < 1 || Locale is null || !Regex.IsMatch(Locale, "^[a-z]{2}(-[A-Za-z0-9]{2,8})*$")) throw new ArgumentException("A positive revision and content locale are required.");
        if (Difficulty is { } difficulty && !Enum.IsDefined(difficulty)) throw new ArgumentException("Unsupported content difficulty.");
        if (Lesson is not { Length: > 0 } || References is not { Length: > 0 } || Scenarios is not { Length: <= 20 }) throw new ArgumentException("A pack requires a lesson, references and zero to twenty scenarios.");
        if (References.Any(x => x is null) || Scenarios.Any(x => x is null)) throw new ArgumentException("Missing authored content.");
        ContentValidation.Blocks(Lesson);
        if (References.Select(x => x.Key).Distinct().Count() != References.Length || Scenarios.Select(x => x.Key).Distinct().Count() != Scenarios.Length) throw new ArgumentException("Duplicate content keys.");
        foreach (var reference in References)
        {
            KeyValue(reference.Key); Text(reference.Title, 240); Text(reference.Section, 1000); Text(reference.SourceVersion, 160); Text(reference.Summary, 4000);
            if (!ContentValidation.SafeUrl(reference.Url) || reference.CheckedOn == default || reference.CheckedOn > today) throw new ArgumentException("References need an HTTPS source and a nonfuture source-check date.");
        }
        var keys = References.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var scenario in Scenarios)
        {
            KeyValue(scenario.Key); KeyValue(scenario.Family); Text(scenario.Title, 240);
            if (scenario.Prompt is not { Length: > 0 } || scenario.Hints is not { Length: > 0 } || scenario.Rubric is null || scenario.Rubric.Criteria is not { Length: > 0 }
                || scenario.Rubric.AcceptedAlternatives is null || scenario.Rubric.Misconceptions is null) throw new ArgumentException("Each scenario needs a prompt, authored hints and a source-grounded rubric.");
            if (scenario.Rubric.Criteria.Any(x => x is null)) throw new ArgumentException("Missing rubric criterion.");
            if (scenario.Rubric.Criteria.Select(x => x.Key).Distinct().Count() != scenario.Rubric.Criteria.Length) throw new ArgumentException("Duplicate rubric criteria.");
            foreach (var criterion in scenario.Rubric.Criteria)
            {
                KeyValue(criterion.Key); Text(criterion.Expectation, 2000);
                if (criterion.ReferenceKeys is not { Length: > 0 } || criterion.ReferenceKeys.Any(x => !keys.Contains(x))) throw new ArgumentException("Every criterion must cite a reference in this exact pack version.");
            }
            foreach (var text in scenario.Rubric.AcceptedAlternatives.Concat(scenario.Rubric.Misconceptions)) Text(text, 2000);
            ContentValidation.Exercise(Exercise(scenario, Guid.NewGuid()));
        }
    }

    public ExerciseVersion Exercise(ScenarioDefinition scenario, Guid conceptId) => new()
    {
        Id = VersionId("exercise:" + scenario.Key), ExerciseId = Identity(Key + ":exercise:" + scenario.Key), Revision = Revision,
        FamilyId = Identity(Key + ":family:" + scenario.Family), PrimaryConceptId = conceptId, MaterialVersionId = VersionId("lesson"),
        PackVersionId = VersionId("pack"), Type = scenario.Type, Difficulty = Difficulty ?? ConceptDifficulty.Intermediate, Locale = Locale, PromptJson = ContentJson.Write(scenario.Prompt), InteractionJson = ContentJson.Write(scenario.Interaction),
        EvaluationJson = ContentJson.Write(scenario.Evaluation), HintsJson = ContentJson.Write(scenario.Hints), EstimatedSeconds = scenario.EstimatedSeconds
    };
}

public sealed class LearningPackVersion
{
    public Guid Id { get; init; }
    public string Key { get; init; } = "";
    public int Revision { get; init; }
    public string Title { get; init; } = "";
    public string Locale { get; init; } = "en";
    public Guid ConceptId { get; init; }
    public string DefinitionJson { get; init; } = "{}";
    public string ContentDigest { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
    public PublicationState State { get; private set; }
    public string? Reviewer { get; private set; }
    public string? ReviewNotes { get; private set; }
    public string? ReviewedDigest { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset? WithdrawnAt { get; private set; }
    public int Version { get; private set; } = 1;

    public void Review(string digest, string reviewer, string notes, DateTimeOffset now)
    {
        if (State != PublicationState.Draft || digest != ContentDigest || now < CreatedAt) throw new InvalidOperationException("Review must name the exact draft digest.");
        if (string.IsNullOrWhiteSpace(reviewer) || reviewer.Length > 240 || string.IsNullOrWhiteSpace(notes) || notes.Length > 4000) throw new ArgumentException("An identified reviewer and substantive review notes are required.");
        Reviewer = reviewer.Trim(); ReviewNotes = notes.Trim(); ReviewedDigest = digest; ReviewedAt = now; State = PublicationState.Reviewed; Version++;
    }
    public void Withdraw(int expectedVersion, DateTimeOffset now)
    {
        if (Version != expectedVersion || State != PublicationState.Published || WithdrawnAt is not null)
            throw new InvalidOperationException("Only a current published revision can be withdrawn.");
        WithdrawnAt = now; Version++;
    }
    public void Publish(string digest, DateTimeOffset now)
    {
        if (State != PublicationState.Reviewed || digest != ContentDigest || digest != ReviewedDigest || now < ReviewedAt) throw new InvalidOperationException("Only the exact reviewed revision can be published.");
        State = PublicationState.Published; PublishedAt = now; Version++;
    }
}

public sealed class ReferenceVersion
{
    public Guid Id { get; init; }
    public Guid PackVersionId { get; init; }
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Url { get; init; } = "";
    public string Section { get; init; } = "";
    public string SourceVersion { get; init; } = "";
    public DateOnly CheckedOn { get; init; }
    public string Summary { get; init; } = "";
}
public sealed class RubricVersion
{
    public Guid Id { get; init; }
    public Guid PackVersionId { get; init; }
    public string Locale { get; init; } = "en";
    public string DefinitionJson { get; init; } = "{}";
}
public sealed class RubricReference
{
    public Guid Id { get; init; }
    public Guid PackVersionId { get; init; }
    public Guid RubricVersionId { get; init; }
    public Guid ReferenceVersionId { get; init; }
}
public sealed class ScenarioVersion
{
    public Guid Id { get; init; }
    public Guid PackVersionId { get; init; }
    public Guid ExerciseVersionId { get; init; }
    public Guid RubricVersionId { get; init; }
    public int Position { get; init; }
    public string Title { get; init; } = "";
}
