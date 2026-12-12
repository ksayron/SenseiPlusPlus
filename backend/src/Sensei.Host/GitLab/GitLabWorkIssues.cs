using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Application;

namespace Sensei.Host.GitLab;

public sealed record GitLabWorkIssue(long Iid, string Title, string Url, DateTimeOffset? UpdatedAt, string[] Assignees);

public sealed partial class GitLabService
{
    // Deliberately independent of report readership: GitLab-only team members may read issues,
    // but this endpoint does not create a Sensei role or return any report data.
    public async Task<GitLabWorkIssue[]> WorkIssues(Guid actor, Guid company, Guid project, Guid instance,
        long repository, bool mine, int page, CancellationToken ct)
    {
        if (page is < 1 or > 1000 || repository <= 0) throw new ArgumentException("invalid_issue_query");
        await Work(actor, company, ct);
        var connection = (await DiscoveryConnections(actor, company, ct)).SingleOrDefault(x => x.InstanceId == instance)
            ?? throw new ResourceNotFoundException();

        // A group mapping can expose an unregistered repository. Never trust a path or URL from the browser.
        async Task<bool> Linked(GitLabImportRepository repo, CancellationToken token)
        {
            if (await db.Set<GitLabGroupMapping>().AsNoTracking().AnyAsync(m => m.OrganizationId == company &&
                m.ProjectId == project && m.InstanceId == instance && m.Origin == connection.Origin &&
                m.ProviderGroupId == repo.ProviderGroupId && m.GroupPath == repo.Group, token)) return true;
            return (await DiscoveryPins(company, token)).Any(p => p.ProjectId == project && p.InstanceId == instance &&
                p.ProviderProjectId == repository && GitLabApi.RepositoryPath(p.Remote, connection.Origin) == repo.Path);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        var stop = deadline.Token;
        try
        {
            var result = await WithToken(actor, company, instance, async (provider, token) =>
            {
                if (provider.Instance != connection.Origin) throw new ResourceNotFoundException();
                var catalog = await provider.ImportCatalog(token, stop);
                var repo = catalog.Repositories.SingleOrDefault(x => x.Id == repository);
                if (repo is null || !await Linked(repo, stop)) throw new ResourceNotFoundException();
                var grant = await provider.Capability(token, repo.Path, connection.UserId, stop);
                if (!grant.Active || !grant.Member || !grant.DownloadCode || grant.UserId != connection.UserId ||
                    grant.ProjectId != repository) throw new ResourceNotFoundException();
                var issues = await ReadOpenIssues(provider, token, repo.Path, repository, mine, page, stop);
                return (repo, issues);
            }, stop);
            if (!(await DiscoveryConnections(actor, company, stop)).Contains(connection) || !await Linked(result.repo, stop))
                throw new ResourceNotFoundException();
            return result.issues;
        }
        catch (GitLabRemoteException e) when (e.CredentialsInvalid || e.Code is "permission_denied" or "connection_required" or "configuration_required")
        {
            throw new ResourceNotFoundException();
        }
        catch (Exception e) when (RemoteFailure(e, ct)) { throw Error("issues_unavailable", 503); }
    }

    private static async Task<GitLabWorkIssue[]> ReadOpenIssues(GitLabApi client, string token, string path,
        long repository, bool mine, int page, CancellationToken ct)
    {
        var scope = mine ? "assigned_to_me" : "all";
        var prefix = "/api/v4/projects/" + repository.ToString(CultureInfo.InvariantCulture);
        using var issues = await client.Get($"{prefix}/issues?state=opened&scope={scope}&order_by=updated_at&sort=desc&per_page=25&page={page}", token, ct);
        return issues.RootElement.EnumerateArray().Take(25).Where(i => i.GetProperty("project_id").GetInt64() == repository &&
            i.GetProperty("iid").GetInt64() > 0 && i.GetProperty("state").GetString() == "opened").Select(i =>
        {
            var iid = i.GetProperty("iid").GetInt64();
            var title = i.GetProperty("title").GetString() ?? "";
            var length = Math.Min(title.Length, 400);
            if (length > 0 && char.IsHighSurrogate(title[length - 1])) length--;
            var url = client.Instance + "/" + path + "/-/issues/" + iid.ToString(CultureInfo.InvariantCulture);
            DateTimeOffset? updated = i.TryGetProperty("updated_at", out var date) && date.ValueKind == System.Text.Json.JsonValueKind.String &&
                date.TryGetDateTimeOffset(out var timestamp) ? timestamp : null;
            // Show provider handles only. A matching name or email is not a Sensei account link.
            var assignees = i.TryGetProperty("assignees", out var people) && people.ValueKind == System.Text.Json.JsonValueKind.Array
                ? people.EnumerateArray().Where(p => p.ValueKind == System.Text.Json.JsonValueKind.Object && p.TryGetProperty("username", out var user) &&
                    user.ValueKind == System.Text.Json.JsonValueKind.String).Select(p => p.GetProperty("username").GetString()!)
                    .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToArray()
                : Array.Empty<string>();
            return new GitLabWorkIssue(iid, title[..length], url, updated, assignees);
        }).ToArray();
    }
}
