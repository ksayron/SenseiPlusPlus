using System.Text.RegularExpressions;

namespace Sensei.Modules.Evidence.Domain;

public static class WorkTechnologyPolicy
{
    // Only code references are scanned. Names in answers, feedback or topic titles
    // do not establish technology use. Unknown syntax produces no guess.
    private static readonly (string Name, string Pattern)[] Rules =
    [
        ("C#", @"\busing\s+System\b|\bnamespace\s+[\w.]+\s*[;{]|\binternal\s+(?:sealed\s+)?(?:class|record)\b|\b(?:public|private)\s+(?:static\s+)?Task<|\.cs\b"),
        (".NET", @"\busing\s+(?:System|Microsoft\.(?:AspNetCore|EntityFrameworkCore))\b|<TargetFramework>net[\w.]+</TargetFramework>"),
        ("ASP.NET Core", @"Microsoft\.AspNetCore\b|\b(?:app|group)\.Map(?:Get|Post|Put|Delete|Patch)\s*\(|\bWebApplication\.CreateBuilder\s*\("),
        ("Entity Framework Core", @"Microsoft\.EntityFrameworkCore\b|\bDbContext\b|\bModelBuilder\b"),
        ("React", @"(?:from\s*['""]react(?:/[^'""]*)?['""]|require\s*\(\s*['""]react['""]\s*\))"),
        ("TypeScript", @"\.tsx?\b|\b(?:interface|type)\s+\w+\s*(?:[<{=])|\b(?:const|let)\s+\w+\s*:\s*(?:string|number|boolean)\b"),
        ("Python", @"\.py\b|^\s*(?:async\s+)?def\s+\w+\s*\(.*\)\s*(?:->[^:]+)?:"),
        ("Go", @"\.go\b|^\s*func\s+(?:\([^)]*\)\s*)?\w+\s*\("),
        ("Java", @"\.java\b|\bimport\s+java\."),
        ("Kotlin", @"\.kt\b|\bfun\s+\w+\s*\("),
        ("Dart", @"\.dart\b|\bimport\s*['""]dart:"),
        ("Flutter", @"package:flutter/"),
        ("PostgreSQL", @"\bNpgsql\b|\busing\s+Npgsql\b|\bCREATE\s+EXTENSION\b|\bjsonb\b|\bpg_[a-z_]+\b"),
        ("SQL", @"\bSELECT\s+[\w.* ,]+\s+FROM\s+\w+|\bCREATE\s+TABLE\b|\bINSERT\s+INTO\b"),
        ("Unity", @"\busing\s+UnityEngine\b"),
        ("Docker", @"^\s*FROM\s+[\w./:-]+|\bDockerfile\b"),
        ("Rust", @"\.rs\b|\bfn\s+\w+\s*\([^)]*\)\s*(?:->|\{)")
    ];

    // The rule set exceeds the shared regex cache. Reuse only these fixed, time-limited patterns.
    private static readonly (string Name, Regex Expression)[] Matchers = Rules
        .Select(rule => (rule.Name, new Regex(rule.Pattern, RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))))
        .ToArray();

    public static string[] Detect(IEnumerable<string> codeReferences)
    {
        var code = string.Join("\n", codeReferences);
        return Matchers.Where(rule => rule.Expression.IsMatch(code))
            .Select(rule => rule.Name).ToArray();
    }
}
