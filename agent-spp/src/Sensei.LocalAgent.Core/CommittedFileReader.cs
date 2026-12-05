namespace Sensei.LocalAgent.Core;

public sealed record CommittedText(string? Text, string? Hash, string? UnavailableReason);

// Fixed read-only Git operations. Never follows repository scripts, filters or symlink blobs.
public sealed class CommittedFileReader(GitProcess? process = null)
{
    private readonly GitProcess git = process ?? new();
    public const int MaximumBytes = 64 * 1024;
    public async Task<string?> Exclusion(string root, string path, CancellationToken ct)
    {
        _ = SourcePolicy.Selection([path]);
        if (SourcePolicy.CredentialPath(path)) return "excluded_path";
        var ignored = await git.Run(root, ["check-ignore", "--no-index", "--", path], ct);
        if (ignored.ExitCode == 0) return "ignored_path";
        if (ignored.ExitCode != 1) throw new AgentException("ignore_rules_unavailable");
        return null;
    }
    public async Task<CommittedText> Read(string root, string? commit, string path, CancellationToken ct)
    {
        _ = SourcePolicy.Selection([path]);
        if (await Exclusion(root, path, ct) is { } excluded) return new(null, null, excluded);
        if (commit is null) return new(null, null, "no_head_commit");
        if (commit.Length is not (40 or 64) || !commit.All(char.IsAsciiHexDigit)) throw new AgentException("invalid_git_identity");
        try
        {
            var tree = await Required(root, ["ls-tree", "-z", commit, "--", path], ct);
            var entry = SourcePolicy.StrictUtf8.GetString(tree).TrimEnd('\0');
            if (entry.Length == 0) return new(null, null, "file_not_in_head");
            var tab = entry.IndexOf('\t');
            var parts = (tab < 0 ? "" : entry[..tab]).Split(' ');
            if (parts.Length != 3 || parts[0] is not ("100644" or "100755") || parts[1] != "blob")
                return new(null, null, "not_regular_file");
            var identity = parts[2];
            if (identity.Length is not (40 or 64) || !identity.All(char.IsAsciiHexDigit)) throw new AgentException("invalid_git_identity");
            var size = SourcePolicy.StrictUtf8.GetString(await Required(root, ["cat-file", "-s", identity], ct)).Trim();
            if (!int.TryParse(size, out var bytes) || bytes > MaximumBytes) return new(null, null, "file_too_large");
            var data = await Required(root, ["cat-file", "blob", identity], ct);
            if (data.Length > MaximumBytes || data.Contains((byte)0)) return new(null, null, "unsupported_file");
            var text = SourcePolicy.StrictUtf8.GetString(data);
            if (SecretGuard.Contains(text)) return new(null, null, "recognized_credential");
            return new(text, SourcePolicy.Hash(data), null);
        }
        catch (System.Text.DecoderFallbackException) { return new(null, null, "unsupported_encoding"); }
    }
    private async Task<byte[]> Required(string root, string[] arguments, CancellationToken ct)
    {
        var result = await git.Run(root, arguments, ct);
        if (result.ExitCode != 0) throw new AgentException("git_read_failed");
        return result.Bytes;
    }
    public async Task<string> StageFingerprint(string root, CancellationToken ct) =>
        SourcePolicy.Hash(await Required(root, ["diff", "--cached", "--raw", "--no-abbrev", "--no-ext-diff", "--no-textconv", "--no-color", "--no-renames", "-z"], ct));
}
