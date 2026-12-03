namespace Sensei.Modules.Learning.Domain;

public static class DeveloperSpecializations
{
    // Stable identifiers; clients localize labels, never stored values.
    public static readonly string[] All = ["backend", "frontend", "fullstack", "mobile", "desktop", "gamedev", "embedded", "data-engineering", "data-science", "ml", "devops", "sre", "qa", "security", "architecture", "other"];
    public static string MatchingTerms(string value) => value switch
    {
        "fullstack" => "fullstack frontend backend", "gamedev" => "game unity unreal gamedev",
        "data-engineering" => "data engineering pipelines etl", "data-science" => "data science statistics",
        "ml" => "machine learning neural", "sre" => "reliability observability sre",
        "qa" => "testing automation qa", "other" => "", _ => value
    };
}
