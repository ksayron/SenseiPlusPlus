using System.Text.Json;
using Sensei.Client.Contracts;

namespace Sensei.LocalAgent.Tests;

public sealed class ReportCardTests
{
    [Fact]
    public void File_changes_are_bounded_relative_prose_only()
    {
        var file = new ReportFileChange("src/worker.cs", 1, 0, "Checks message identity.");
        Assert.True(ReportCardContract.ValidChange(file));
        Assert.False(ReportCardContract.ValidChange(file with { Path = "../worker.cs" }));
        Assert.False(ReportCardContract.ValidChange(file with { Summary = "return message;" }));
        Assert.False(ReportCardContract.ValidChange(file with { Summary = "glpat-0123456789abcdef" }));
        Assert.False(ReportCardContract.ValidChange(file with { Removed = -1 }));
    }
    [Theory]
    [InlineData("```csharp\nreturn secret;\n```")]
    [InlineData("glpat-0123456789abcdef")]
    [InlineData("D:\\internal\\source.cs")]
    [InlineData("https://internal.example/task/42")]
    public void Portable_summary_rejects_recognizable_source_and_internal_context(string text) =>
        Assert.Throws<ArgumentException>(() => ReportCardContract.ValidatePresentation(new("Retry processing", text), portable: true));
    [Fact]
    public void Legacy_report_digest_is_unchanged_without_new_presentation_and_unknown_fields_are_rejected()
    {
        var report = new WorkKnowledgeReport(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, "model", "policy", DateTimeOffset.UtcNow,
            [new(Guid.NewGuid(), 0, null, null, "Unassessed", "Insufficient evidence.", "None", false)]);
        var json = JsonSerializer.Serialize(report, WorkKnowledgeContract.Json);
        Assert.DoesNotContain("presentation", json);
        Assert.Equal(WorkKnowledgeContract.Digest(report), WorkKnowledgeContract.Digest(JsonSerializer.Deserialize<WorkKnowledgeReport>(json, WorkKnowledgeContract.Json)!));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WorkKnowledgeReport>(json[..^1] + ",\"sourceCode\":\"private\"}", WorkKnowledgeContract.Json));
        var withSummary = report with { Presentation = new("Retry processing", "Added duplicate detection before processing messages.") };
        WorkKnowledgeContract.Validate(withSummary); Assert.NotEqual(WorkKnowledgeContract.Digest(report), WorkKnowledgeContract.Digest(withSummary));
        Assert.Null(withSummary.Concepts[0].NewValue);
    }
}
