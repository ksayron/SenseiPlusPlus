using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Learning.Domain;
namespace Sensei.UnitTests;

public sealed class CodeQuizKnowledgeTests
{
    [Fact]
    public void Stack_focus_includes_nested_topics_but_not_unrelated_prerequisites()
    {
        Concept Topic(string key) => Concept.Create(key, key, "Topic", "en", ConceptDifficulty.Beginner, DateTimeOffset.UtcNow);
        var root = Topic("csharp"); var child = Topic("values"); var nested = Topic("copying"); var unrelated = Topic("orbital");
        var edges = new[] { new ConceptRelation { SourceId = child.Id, TargetId = root.Id, Kind = RelationKind.PartOf },
            new ConceptRelation { SourceId = nested.Id, TargetId = child.Id, Kind = RelationKind.PartOf },
            new ConceptRelation { SourceId = unrelated.Id, TargetId = root.Id, Kind = RelationKind.Prerequisite } };
        var matches = DeveloperFocusPolicy.MatchingConcepts(new DeveloperFocus { Stack = "C#, .NET" }, [root, child, nested, unrelated], edges);
        Assert.Equal(3, matches.Count); Assert.Contains(nested.Id, matches); Assert.DoesNotContain(unrelated.Id, matches);
        Assert.Empty(DeveloperFocusPolicy.MatchingConcepts(null, [root, child], edges));
        Assert.True(DeveloperFocusPolicy.Matches(new DeveloperFocus { Stack = "C#" }, "Your first C# program"));
        var languageTopic = Topic("collections");
        var material = new MaterialLocalization { ConceptId = languageTopic.Id, BlocksJson = ContentJson.Write(new[] { new ContentBlock("code", "var items = new List<int>();", "csharp") }) };
        Assert.Contains(languageTopic.Id, DeveloperFocusPolicy.MatchingConcepts(new DeveloperFocus { Stack = ".NET" }, [languageTopic], [], [material]));
    }
    [Fact]
    public void Code_checks_and_learning_share_a_bounded_estimate_without_changing_objective_coverage()
    {
        var now = DateTimeOffset.UtcNow;
        var lesson = new KnowledgeContribution { Id = Guid.NewGuid(), FamilyId = Guid.NewGuid(), Score = 1, ReceivedAt = now };
        var check = new CodeQuizConceptContribution { StageFingerprint = "same-stage", Score = 0, ReceivedAt = now.AddMinutes(1) };
        Assert.Equal(.5, KnowledgePolicy.CombinedEstimate([lesson], [check]));
        Assert.Equal(2d / 3, KnowledgePolicy.CombinedEstimate([lesson], [new() { StageFingerprint = "same-stage", Score = 0, Assisted = true, ReceivedAt = now }]));
        Assert.Equal(1, KnowledgePolicy.CombinedEstimate([lesson], [new() { StageFingerprint = "same-stage", Score = 0, AnswerAware = true }]));
        Assert.Single(KnowledgePolicy.Objective([lesson]));
        Assert.Equal(.5, KnowledgePolicy.CombinedEstimate([lesson], [check, check]));
        Assert.Null(KnowledgePolicy.CombinedEstimate([], []));
    }
}
