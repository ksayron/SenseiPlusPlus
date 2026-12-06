using System.Text.Json;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Tests;

public sealed class RepositoryRemoteTests
{
    [Theory]
    [InlineData("git@GitLab.com:company/product.git", "gitlab.com/company/product")]
    [InlineData("ssh://git@gitlab.com:22/company/product.git", "gitlab.com/company/product")]
    [InlineData("https://gitlab.com:443/company/product/", "gitlab.com/company/product")]
    [InlineData("https://gitlab.com/Company/product", "gitlab.com/Company/product")]
    [InlineData("https://other.test/company/product", "other.test/company/product")]
    [InlineData("https://gitlab.com/fork/product", "gitlab.com/fork/product")]
    [InlineData("ssh://git@gitlab.com:8443/company/product", "gitlab.com:ssh:8443/company/product")]
    [InlineData("https://gitlab.com:8443/company/product", "gitlab.com:https:8443/company/product")]
    [InlineData("file:///company/product", null)]
    [InlineData("C:\\company\\product", null)]
    [InlineData("ext::command", null)]
    [InlineData("ssh://git@gitlab.com", null)]
    [InlineData("https://token@gitlab.com/company/product", null)]
    [InlineData("ssh://git:token@gitlab.com/company/product", null)]
    [InlineData("https://gitlab.com/company/../product", null)]
    [InlineData("https://gitlab.com/company/%2e%2e/product", null)]
    [InlineData("https://gitlab.com//company/product", null)]
    [InlineData("https://gitlab.com/company/product?token=secret", null)]
    [InlineData("https://gitlab.com/company/product#fragment", null)]
    [InlineData("https://gitlab.com/company/product\nhttps://gitlab.com/other/product", null)]
    public void Identity_keeps_host_namespace_case_and_custom_services_separate(string value, string? expected) =>
        Assert.Equal(expected, RepositoryRemoteIdentity.Parse(value));

    [Fact]
    public async Task Reads_all_remotes_and_urls_without_touching_worktree_index_or_configuration()
    {
        using var f = new AgentFixture();
        for (var i = 0; i < 24; i++) f.Run("remote", "add", "remote" + i, $"https://gitlab.com/company/repository{i}.git");
        f.Run("remote", "add", "origin", "git@gitlab.com:fork/product.git");
        f.Run("remote", "add", "upstream", "https://gitlab.com/company/product.git");
        f.Run("config", "--add", "remote.upstream.url", "ssh://git@gitlab.com/company/product.git");
        f.Run("config", "remote.origin.pushurl", "https://elsewhere.test/company/product");
        f.Write("src/a.txt", "staged\n"); f.Run("add", "src/a.txt"); f.Write("src/a.txt", "unstaged\n");
        var files = new[] { ".git/config", ".git/index", "src/a.txt" };
        var before = files.Select(x => File.ReadAllBytes(Path.Combine(f.RepositoryRoot, x))).ToArray();
        var actual = await new RepositoryRemotes().Read(f.RepositoryRoot, default);
        Assert.Equal(26, actual.Length);
        Assert.Equal(["gitlab.com/fork/product"], actual.Single(x => x.Name == "origin").Identities);
        Assert.Equal(["gitlab.com/company/product"], actual.Single(x => x.Name == "upstream").Identities);
        for (var i = 0; i < files.Length; i++) Assert.Equal(before[i], File.ReadAllBytes(Path.Combine(f.RepositoryRoot, files[i])));
    }

    [Fact]
    public async Task Applies_longest_insteadOf_and_redacts_unsupported_and_multiline_addresses()
    {
        using var f = new AgentFixture();
        f.Run("remote", "add", "origin", "https://gitlab.com/company/product.git");
        f.Run("config", "url.https://other.test/.insteadOf", "https://gitlab.com/");
        f.Run("config", "url.ssh://git@correct.test/team/.insteadOf", "https://gitlab.com/company/");
        f.Run("remote", "add", "private", "https://secret-token@gitlab.com/company/product");
        f.Run("remote", "add", "newline", "https://evil.test/repo/name\nhttps://gitlab.com/company/product");
        f.Run("config", "remote.push-only.pushurl", "https://gitlab.com/company/product");
        var actual = await new RepositoryRemotes().Read(f.RepositoryRoot, default);
        Assert.Equal(["correct.test/team/product"], actual.Single(x => x.Name == "origin").Identities);
        Assert.Equal(RepositoryRemoteIdentity.Parse(f.Run("remote", "get-url", "origin").Trim()), Assert.Single(actual.Single(x => x.Name == "origin").Identities));
        Assert.True(actual.Single(x => x.Name == "private").HasUnsupportedAddress);
        Assert.True(actual.Single(x => x.Name == "newline").HasUnsupportedAddress);
        Assert.Empty(actual.Single(x => x.Name == "newline").Identities);
        Assert.True(actual.Single(x => x.Name == "push-only").HasUnsupportedAddress);
        Assert.Empty(actual.Single(x => x.Name == "push-only").Identities);
        Assert.DoesNotContain("secret-token", JsonSerializer.Serialize(actual));
    }

    [Fact]
    public async Task Monorepo_subdirectories_share_identity_but_nested_repositories_use_their_own_remotes()
    {
        using var f = new AgentFixture();
        f.Run("remote", "add", "parent", "https://gitlab.com/company/monorepo");
        Assert.Equal("parent", Assert.Single(await new RepositoryRemotes().Read(Path.Combine(f.RepositoryRoot, "src"), default)).Name);
        var child = Path.Combine(f.RepositoryRoot, "nested"); Directory.CreateDirectory(child);
        AgentFixture.RunAt(child, "init", "-b", "main");
        AgentFixture.RunAt(child, "remote", "add", "child", "https://gitlab.com/other/nested");
        Assert.Equal(child, await f.Git.ResolveRoot(child, default));
        var remote = Assert.Single(await new RepositoryRemotes().Read(child, default));
        Assert.Equal("child", remote.Name); Assert.Equal(["gitlab.com/other/nested"], remote.Identities);
    }

    [Fact]
    public async Task Matching_a_parent_does_not_mark_its_staged_gitlink_reviewed()
    {
        using var f = new AgentFixture();
        f.Run("remote", "add", "origin", "https://gitlab.com/company/product");
        var commit = f.Run("rev-parse", "HEAD").Trim();
        f.Run("update-index", "--add", "--cacheinfo", $"160000,{commit},vendor/module");
        Assert.Single(await new RepositoryRemotes().Read(f.RepositoryRoot, default));
        var registration = await f.Register(source: true, selection: ["vendor"]);
        var capture = await f.Git.Capture(registration, SourceKind.Staged, null, default);
        Assert.False(capture.Manifest.Complete);
        Assert.Equal("submodule", Assert.Single(capture.Manifest.Files).UnreviewedReason);
        Assert.Null(capture.SourceText);
    }

    [Fact]
    public async Task Empty_and_excessive_remote_sets_are_explicit()
    {
        using var f = new AgentFixture();
        Assert.Empty(await new RepositoryRemotes().Read(f.RepositoryRoot, default));
        // One config write rather than invoking Git 129 times.
        File.AppendAllText(Path.Combine(f.RepositoryRoot, ".git", "config"), string.Concat(Enumerable.Range(0, 129)
            .Select(i => $"\n[remote \"r{i}\"]\nurl = https://gitlab.com/company/r{i}\n")));
        Assert.Equal("work_repository_remote_limit", (await Assert.ThrowsAsync<AgentException>(() => new RepositoryRemotes().Read(f.RepositoryRoot, default))).Code);
    }
}
