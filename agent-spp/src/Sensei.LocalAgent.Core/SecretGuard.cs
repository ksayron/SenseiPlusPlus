using System.Text.RegularExpressions;

namespace Sensei.LocalAgent.Core;

public static partial class SecretGuard
{
    // A conservative guard, never a guarantee that arbitrary prose is sanitized.
    [GeneratedRegex(@"(?:sk-or-v1-[a-zA-Z0-9_-]{8,}|gh[pousr]_[a-zA-Z0-9]{16,}|github_pat_[a-zA-Z0-9_]{16,}|AKIA[A-Z0-9]{16}|-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|(?i:password|api[_-]?key|secret|token)\s*[:=]\s*[^\s]{8,})", RegexOptions.CultureInvariant)]
    private static partial Regex Credentials();
    public static bool Contains(string text) => Credentials().IsMatch(text);
    // Match values rather than assignment names. All offsets refer to the original patch.
    [GeneratedRegex("""-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----[\s\S]*?-----END (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|sk-or-v1-[a-zA-Z0-9_-]{8,}|gh[pousr]_[a-zA-Z0-9]{16,}|github_pat_[a-zA-Z0-9_]{16,}|AKIA[A-Z0-9]{16}|(?i:password|api[_-]?key|secret|token)["']?\s*[:=]\s*["']?(?<value>[^\s"';,}]{8,})""", RegexOptions.CultureInvariant)]
    private static partial Regex Values();

    public static (string Text, ReviewOccurrence[] Occurrences) Mask(string text, string revision, string path, HashSet<string> approved)
    {
        var occurrences = new List<ReviewOccurrence>();
        var spans = Values().Matches(text).Select(m => m.Groups["value"].Success ? m.Groups["value"] : (Group)m).ToArray();
        var output = new System.Text.StringBuilder(text.Length);
        var fullyMasked = new System.Text.StringBuilder(text.Length);
        var previous = 0;
        var line = 1;
        foreach (var span in spans)
        {
            var prefix = text.AsSpan(previous, span.Index - previous);
            output.Append(prefix); fullyMasked.Append(prefix);
            foreach (var character in prefix) if (character == '\n') line++;
            var value = span.Value;
            var id = AgentJson.Digest(new { revision, path, span.Index, span.Length, value });
            var allowed = approved.Contains(id);
            occurrences.Add(new(id, line, "sensitive_value", allowed));
            fullyMasked.Append("***");
            output.Append(allowed ? value : "***");
            line += value.Count(c => c == '\n');
            previous = span.Index + span.Length;
        }
        output.Append(text.AsSpan(previous)); fullyMasked.Append(text.AsSpan(previous));
        if (Contains(fullyMasked.ToString())) throw new AgentException("recognized_credential");
        return (output.ToString(), occurrences.ToArray());
    }
}
