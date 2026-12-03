namespace Sensei.Modules.Learning.Domain;

public static class PracticeNavigation
{
    public static bool IsReturnContext(string? path) => !string.IsNullOrWhiteSpace(path) && !path.Contains('\\') && !path.Any(char.IsControl) &&
        new[] { "/learn", "/practice", "/profile/concepts" }.Any(root => path == root || path.StartsWith(root + "/", StringComparison.Ordinal) || path.StartsWith(root + "?", StringComparison.Ordinal));
}
