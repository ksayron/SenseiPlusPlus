using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed class ReadingLibraryTests
{
    [Fact]
    public void Catalogue_has_independent_backend_subjects_and_resolved_material_coverage()
    {
        var bundle = ReadingLibrary.Load();
        bundle.Validate(DateOnly.FromDateTime(DateTime.UtcNow));
        Assert.True(bundle.Nodes.Count(n => n.Kind == "concept") > 400);
        var roots = bundle.Nodes.Where(n => n.Parent is null).Select(n => n.Key).ToHashSet();
        Assert.Equal(18, roots.Count);
        Assert.Subset(roots, new HashSet<string> { "csharp", "dotnet", "csharp-30-aspnet", "sql", "databases", "data-access", "networking", "http", "security", "messaging", "architecture", "caching", "docker", "kubernetes", "observability", "testing", "git", "cicd" });
        Assert.DoesNotContain(bundle.Nodes, n => n.Key.Contains("oracle") || n.Key.Contains("raft") || n.Key.Contains("frontend") || n.Key.Contains("mobile"));
        Assert.All(bundle.Packs, p => Assert.Empty(p.Scenarios));
        Assert.Equal("http-semantics", bundle.Nodes.Single(n => n.Key == "csharp-30-aspnet-01-01-http").Parent);
        Assert.Equal("sql-transactions", bundle.Nodes.Single(n => n.Key == "csharp-50-02-transactions").Parent);
        Assert.Equal("data-access", bundle.Nodes.Single(n => n.Key == "csharp-40-efcore").Parent);
        Assert.Equal(80, bundle.Packs.Count(p => p.Key.StartsWith("reading-csharp-")));
    }

    [Fact]
    public void An_unavailable_language_needs_an_explicit_gap_and_cannot_be_claimed_available()
    {
        var original = ReadingLibrary.Load();
        var english = original.Packs.First();
        var node = original.Nodes.Single(n => n.Key == english.ConceptKey) with { Parent = null, Prerequisites = [] };
        var bundle = new ReadingBundle([node], [english]);
        Assert.Throws<ArgumentException>(() => bundle.Validate(DateOnly.MaxValue));
        var withGap = bundle with { SourceGaps = [new(node.Key, "ru", "Native Russian source is unavailable.")] };
        withGap.Validate(DateOnly.MaxValue);
        Assert.Throws<ArgumentException>(() => (withGap with { SourceGaps = [new(node.Key, "en", "Contradictory gap.")] }).Validate(DateOnly.MaxValue));
        Assert.Throws<ArgumentException>(() => (withGap with { SourceGaps = [new(node.Key, "ru", "")] }).Validate(DateOnly.MaxValue));
    }

    [Fact]
    public void Shared_articles_cover_secondary_concepts_without_duplicating_their_text()
    {
        var original = ReadingLibrary.Load();
        var english = original.Packs.First();
        var russian = original.Packs.Single(p => p.Locale == "ru" && p.ConceptKey == english.ConceptKey);
        var first = original.Nodes.Single(n => n.Key == english.ConceptKey) with { Parent = null, Prerequisites = [] };
        var second = first with { Key = "shared-source-concept", Name = "Shared source" };
        var bundle = new ReadingBundle([first, second], [english, russian],
            [new(english.Key, [first.Key, second.Key]), new(russian.Key, [first.Key, second.Key])]);
        bundle.Validate(DateOnly.MaxValue);
        Assert.Throws<ArgumentException>(() => (bundle with { Associations = [new(english.Key, [second.Key])] }).Validate(DateOnly.MaxValue));
        Assert.Throws<ArgumentException>(() => (bundle with { Associations = [new(english.Key, [first.Key, "missing"])] }).Validate(DateOnly.MaxValue));
    }
}
