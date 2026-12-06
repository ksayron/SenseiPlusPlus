namespace Sensei.LocalAgent.Core;

// Only supported, credential-free identities leave this boundary. Raw URLs can contain secrets.
public sealed record RepositoryRemote(string Name, string[] Identities, bool HasUnsupportedAddress);

public static class RepositoryRemoteIdentity
{
    public static string? Parse(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 2048 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            || value.Contains('%') || value.Contains('\\') || value.Split('/').Any(x => x is "." or "..")) return null;
        if (!value.Contains("://", StringComparison.Ordinal))
        {
            var colon = value.IndexOf(':');
            if (colon < 1 || !value[..colon].StartsWith("git@", StringComparison.Ordinal)) return null;
            value = "ssh://" + value[..colon] + "/" + value[(colon + 1)..];
        }
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "ssh")
            || uri.Host.Length == 0 || uri.AbsolutePath is "" or "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0
            || (uri.Scheme == "https" && uri.UserInfo.Length != 0) || (uri.Scheme == "ssh" && uri.UserInfo is not ("" or "git"))) return null;
        // Preserve path case and namespace. Do not guess host aliases, redirects or provider-specific rules.
        var path = uri.AbsolutePath[1..].TrimEnd('/');
        if (path.EndsWith(".git", StringComparison.Ordinal)) path = path[..^4];
        if (path.Split('/').Length < 2 || path.Split('/').Any(p => p is "" or "." or "..")) return null;
        // Custom SSH and HTTPS ports are different services, even when their port numbers coincide.
        var port = uri.IsDefaultPort || uri.Scheme == "ssh" && uri.Port is -1 or 22 ? "" : ":" + uri.Scheme + ":" + uri.Port;
        return uri.IdnHost.ToLowerInvariant() + port + "/" + path;
    }
}

public sealed class RepositoryRemotes
{
    private readonly GitProcess git = new(outputLimit: 256 * 1024);
    public async Task<RepositoryRemote[]> Read(string root, CancellationToken ct)
    {
        var config = await git.Run(root, ["config", "--null", "--get-regexp", @"^(remote\..*\.(url|pushurl)|url\..*\.insteadof)$"], ct);
        if (config.ExitCode is not (0 or 1)) throw new AgentException("work_repository_remote_unavailable");
        var entries = SourcePolicy.StrictUtf8.GetString(config.Bytes).Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(entry =>
        {
            var newline = entry.IndexOf('\n');
            if (newline < 0) throw new AgentException("work_repository_remote_unavailable");
            return (Key: entry[..newline], Value: entry[(newline + 1)..]);
        }).ToArray();
        var rewrites = entries.Where(x => x.Key.StartsWith("url.", StringComparison.Ordinal) && x.Key.EndsWith(".insteadof", StringComparison.Ordinal)).ToArray();
        var all = entries.Where(x => x.Key.StartsWith("remote.", StringComparison.Ordinal))
            .GroupBy(x => x.Key[7..x.Key.LastIndexOf('.')], StringComparer.Ordinal).ToArray();
        // Never resolve only a silently truncated subset.
        if (all.Length > 128) throw new AgentException("work_repository_remote_limit");
        var result = new List<RepositoryRemote>();
        foreach (var remote in all)
        {
            // Apply Git's longest insteadOf prefix locally. NUL framing keeps newlines inside unsafe URLs.
            var identities = remote.Where(x => x.Key.EndsWith(".url", StringComparison.Ordinal)).Select(x =>
            {
                var rewrite = rewrites.Where(r => x.Value.StartsWith(r.Value, StringComparison.Ordinal)).OrderByDescending(r => r.Value.Length).FirstOrDefault();
                var value = rewrite.Key is null ? x.Value : rewrite.Key[4..^10] + x.Value[rewrite.Value.Length..];
                return RepositoryRemoteIdentity.Parse(value);
            }).ToArray();
            result.Add(new(remote.Key, identities.OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                identities.Length == 0 || identities.Any(x => x is null)));
        }
        return result.OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
    }
}
