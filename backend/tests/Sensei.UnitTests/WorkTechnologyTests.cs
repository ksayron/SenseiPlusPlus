using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.UnitTests;

public sealed class WorkTechnologyTests
{
    [Theory]
    [InlineData("/practice", true)]
    [InlineData("/practice/code-checks?check=test", true)]
    [InlineData("/learn/topics/id", true)]
    [InlineData("/practiceevil", false)]
    [InlineData("//example.com", false)]
    [InlineData("/practice/\\example.com", false)]
    public void Return_context_allows_personal_practice_and_legacy_learning_routes_only(string path, bool valid)
    {
        Assert.Equal(valid, PracticeNavigation.IsReturnContext(path));
    }
    [Theory]
    [InlineData("gamedev", "Unity game development")]
    [InlineData("data-engineering", "ETL pipelines")]
    [InlineData("fullstack", "Backend requests")]
    public void Catalog_specializations_match_topic_terms(string specialization, string topic)
    {
        Assert.True(DeveloperFocusPolicy.Matches(new DeveloperFocus { Specialization = specialization }, topic));
    }
    [Fact]
    public void Uses_concrete_code_signatures_and_returns_each_technology_once()
    {
        var found = WorkTechnologyPolicy.Detect(["using System;\nusing Microsoft.AspNetCore.Builder;\nusing Npgsql;", "using System;\napp.MapGet(\"/\", () => 1);"]);
        Assert.Equal(["C#", ".NET", "ASP.NET Core", "PostgreSQL"], found);
        Assert.DoesNotContain("Entity Framework Core", found);
    }

    [Fact]
    public void Does_not_guess_from_technology_names_or_generic_algorithms()
    {
        Assert.Empty(WorkTechnologyPolicy.Detect(["Discuss React, Python, PostgreSQL, Docker and Java.", "return items.FindIndex(predicate);"]));
        Assert.Empty(WorkTechnologyPolicy.Detect([]));
        Assert.DoesNotContain("C#", WorkTechnologyPolicy.Detect(["public class Main { public static void main(String[] args) {} }"]));
        Assert.DoesNotContain("React", WorkTechnologyPolicy.Detect(["src/App.tsx\nimport { createSignal } from 'solid-js';"]));
    }

    [Fact]
    public void Detects_multiple_languages_without_equating_sql_with_postgresql()
    {
        Assert.Equal(["React", "TypeScript", "Python", "SQL"], WorkTechnologyPolicy.Detect([
            "import { useState } from 'react';\nconst title: string = 'test';", "def save(item):\n  return item", "SELECT id FROM items"]));
    }
}
