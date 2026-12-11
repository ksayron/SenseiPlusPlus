using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.GitLab;

public sealed record GitLabImportRepository(long Id, string Name, string Group, string Path, string Remote, long ProviderGroupId);
public sealed record GitLabImportCatalog(GitLabImportRepository[] Repositories, bool Truncated, GitLabImportGroupMapping[]? GroupMappings = null);
public sealed record GitLabImportMapping(long RepositoryId, Guid ProjectId);
public sealed record GitLabImportGroupMapping(string GroupPath, Guid ProjectId);
public sealed record GitLabImportInput(GitLabImportMapping[]? Mappings = null,
    GitLabImportGroupMapping[]? GroupMappings = null, string[]? RemovedGroupPaths = null);
public sealed record GitLabImportResult(int Registered, int Linked, int MappedGroups = 0);

public sealed partial class GitLabApi
{
    internal async Task<GitLabImportCatalog> ImportCatalog(string token, CancellationToken ct)
    {
        const int size = 50, maxPages = 6;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        var projects = new Dictionary<long, GitLabImportRepository>();
        var groups = new Dictionary<string, long>(StringComparer.Ordinal);
        var paths = new Dictionary<string, long>(StringComparer.Ordinal);
        for (var page = 1; page <= maxPages; page++)
        {
            using var response = await Get($"/api/v4/projects?membership=true&archived=false&order_by=id&sort=asc&per_page={size}&page={page}",
                token, deadline.Token);
            var items = response.RootElement;
            if (items.GetArrayLength() > size) throw new GitLabRemoteException("provider_response_invalid");
            foreach (var item in items.EnumerateArray())
            {
                var id = item.GetProperty("id").GetInt64();
                var name = item.GetProperty("name").GetString();
                var path = item.GetProperty("path_with_namespace").GetString();
                var ns = item.GetProperty("namespace");
                if (ns.GetProperty("kind").GetString() != "group") continue;
                var group = ns.GetProperty("full_path").GetString();
                var groupId = ns.GetProperty("id").GetInt64();
                var remote = Instance + "/" + path + ".git";
                if (id <= 0 || groupId <= 0 || group?.Length > 1024 || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200 || name.Any(char.IsControl) ||
                    string.IsNullOrEmpty(group) || string.IsNullOrEmpty(path) || !path.StartsWith(group + "/", StringComparison.Ordinal) ||
                    path.LastIndexOf('/') != group.Length || remote.Length > 2048 || RepositoryPath(remote, Instance) != path ||
                    item.GetProperty("http_url_to_repo").GetString() != remote)
                    throw new GitLabRemoteException("provider_response_invalid");
                if ((groups.TryGetValue(group, out var previousGroup) && previousGroup != groupId) ||
                    (paths.TryGetValue(path, out var previousId) && previousId != id) ||
                    (projects.TryGetValue(id, out var previous) && previous.Path != path))
                    throw new GitLabRemoteException("provider_response_invalid");
                groups[group] = groupId;
                paths[path] = id;
                projects[id] = new(id, name.Trim(), group, path, remote, groupId);
            }
            if (items.GetArrayLength() < size) return View(false);
        }
        return View(true);

        GitLabImportCatalog View(bool truncated) =>
            new(projects.Values.OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToArray(), truncated);
    }
}

public sealed partial class GitLabService
{
    public async Task<GitLabImportCatalog> DiscoverRepositories(Guid actor, Guid company, Guid instance, CancellationToken ct)
    {
        await Manager(actor, company, ct);
        var catalog = await ReadImportCatalog(actor, company, instance, ct);
        await Manager(actor, company, ct);
        var mappings = await db.Set<GitLabGroupMapping>().AsNoTracking()
            .Where(x => x.OrganizationId == company && x.InstanceId == instance).OrderBy(x => x.GroupPath)
            .Select(x => new GitLabImportGroupMapping(x.GroupPath, x.ProjectId)).ToArrayAsync(ct);
        return catalog with { GroupMappings = mappings };
    }

    public async Task<GitLabImportResult> ImportRepositories(Guid actor, Guid company, Guid instance, GitLabImportInput input, CancellationToken ct)
    {
        await Manager(actor, company, ct);
        var selected = input.Mappings ?? [];
        var groupMappings = input.GroupMappings ?? [];
        var removed = input.RemovedGroupPaths ?? [];
        if (selected.Length + groupMappings.Length + removed.Length is < 1 or > 100 ||
            selected.Any(x => x is null || x.RepositoryId <= 0 || x.ProjectId == Guid.Empty) ||
            selected.Select(x => x.RepositoryId).Distinct().Count() != selected.Length ||
            groupMappings.Any(x => x is null || !ValidGroupPath(x.GroupPath) || x.ProjectId == Guid.Empty) ||
            removed.Any(x => !ValidGroupPath(x)) ||
            groupMappings.Select(x => x.GroupPath).Concat(removed).Distinct(StringComparer.Ordinal).Count() != groupMappings.Length + removed.Length)
            throw Error("invalid_import_selection", 400);

        var stamp = await ImportStamp(actor, company, instance, ct);
        var catalog = selected.Length + groupMappings.Length > 0 ? await ReadImportCatalog(actor, company, instance, ct) : new GitLabImportCatalog([], false);
        var visible = catalog.Repositories.ToDictionary(x => x.Id);
        var groups = catalog.Repositories.GroupBy(x => x.Group, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First().ProviderGroupId, StringComparer.Ordinal);
        if (selected.Any(x => !visible.ContainsKey(x.RepositoryId)) || groupMappings.Any(x => !groups.ContainsKey(x.GroupPath)))
            throw Error("import_selection_changed");

        return await tx.RunAsync(async () =>
        {
            // Match the existing organization mutation lock order; no provider calls under either lock.
            await tx.LockAsync($"organization:{company}", ct);
            await tx.LockAsync($"gitlab:{company}", ct);
            await Manager(actor, company, ct);
            if (selected.Length + groupMappings.Length > 0 && (stamp is null || stamp != await ImportStamp(actor, company, instance, ct)))
                throw Error("connection_required");

            var projectIds = selected.Select(x => x.ProjectId).Concat(groupMappings.Select(x => x.ProjectId)).Distinct().ToArray();
            var projects = await db.Set<ProductProject>().Where(x => x.OrganizationId == company && projectIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
            if (projects.Count != projectIds.Length) throw new ResourceNotFoundException();

            var repos = await db.Set<RegisteredRepository>().Where(x => x.OrganizationId == company).ToArrayAsync(ct);
            var identities = await db.Set<GitLabRepositoryIdentity>().Where(x => x.OrganizationId == company).ToArrayAsync(ct);
            var links = await db.Set<ProjectRepository>().Where(x => x.OrganizationId == company && projectIds.Contains(x.ProjectId)).ToArrayAsync(ct);
            var created = 0;
            var linked = 0;
            foreach (var mapping in selected)
            {
                var source = visible[mapping.RepositoryId];
                var pinned = identities.Where(x => x.InstanceId == instance && x.ProviderProjectId == source.Id).ToArray();
                var matches = repos.Where(x => GitLabApi.RepositoryPath(x.Remote, stamp!.Origin) == source.Path).ToArray();
                // A moved repository or a path reused by a different project must not silently inherit old assignments.
                if (pinned.Length > 1 || matches.Length > 1 || (pinned.Length == 1 && (matches.Length != 1 || matches[0].Id != pinned[0].RepositoryId)))
                    throw Error("import_repository_conflict");
                var repo = matches.SingleOrDefault();
                if (repo is null)
                {
                    repo = RegisteredRepository.Register(company, source.Name, source.Remote, Now);
                    db.Add(repo);
                    created++;
                }
                var identity = identities.SingleOrDefault(x => x.RepositoryId == repo.Id);
                if (identity is not null && (identity.InstanceId != instance || identity.ProviderProjectId != source.Id))
                    throw Error("import_repository_conflict");
                if (identity is null)
                    db.Add(new GitLabRepositoryIdentity { OrganizationId = company, InstanceId = instance, RepositoryId = repo.Id, ProviderProjectId = source.Id });
                if (links.Any(x => x.RepositoryId == repo.Id && x.ProjectId == mapping.ProjectId)) continue;
                db.Add(ProjectRepository.Link(company, mapping.ProjectId, repo.Id));
                projects[mapping.ProjectId].Touch();
                linked++;
            }
            var mappings = await db.Set<GitLabGroupMapping>()
                .Where(x => x.OrganizationId == company && x.InstanceId == instance).ToArrayAsync(ct);
            var mapped = 0;
            foreach (var mapping in groupMappings)
            {
                var providerId = groups[mapping.GroupPath];
                if (mappings.Any(x => x.ProviderGroupId == providerId && x.GroupPath != mapping.GroupPath))
                    throw Error("import_repository_conflict");
                var prior = mappings.SingleOrDefault(x => x.GroupPath == mapping.GroupPath);
                if (prior is null)
                {
                    db.Add(new GitLabGroupMapping { OrganizationId = company, InstanceId = instance, ProviderGroupId = providerId,
                        GroupPath = mapping.GroupPath, Origin = stamp!.Origin, ProjectId = mapping.ProjectId });
                    mapped++;
                }
                else if (prior.ProviderGroupId != providerId || prior.Origin != stamp!.Origin)
                    throw Error("import_repository_conflict");
                else if (prior.ProjectId != mapping.ProjectId) { prior.ProjectId = mapping.ProjectId; mapped++; }
            }
            var removedMappings = mappings.Where(x => removed.Contains(x.GroupPath, StringComparer.Ordinal)).ToArray();
            db.RemoveRange(removedMappings);
            if (mapped > 0 || removedMappings.Length > 0)
                await audit.Record("GitLabGroupsMapped", "Organization", company, "GitLab", $"mapped={mapped}; removed={removedMappings.Length}", ct);
            if (created > 0 || linked > 0)
                await audit.Record("GitLabRepositoriesImported", "Organization", company, stamp!.Origin, $"registered={created}; linked={linked}", ct);
            return new GitLabImportResult(created, linked, mapped);
        }, ct);
    }

    private static bool ValidGroupPath(string? value) =>
        value is { Length: > 0 and <= 1024 } && !value.Any(char.IsControl);

    private async Task<GitLabImportCatalog> ReadImportCatalog(Guid actor, Guid company, Guid instance, CancellationToken ct)
    {
        try { return await WithToken(actor, company, instance, (provider, token) => provider.ImportCatalog(token, ct), ct); }
        catch (Exception e) when (RemoteFailure(e, ct))
        {
            var code = FailureCode(e);
            throw Error(code, code == "permission_denied" ? 403 : code is "provider_unavailable" or "provider_response_invalid" ? 502 : 409);
        }
    }

    private sealed record GitLabImportStamp(string Origin, int ConfigurationVersion, int ConnectionVersion);
    private Task<GitLabImportStamp?> ImportStamp(Guid actor, Guid company, Guid instance, CancellationToken ct) =>
        (from settings in db.Set<GitLabConfiguration>().AsNoTracking()
         join connection in db.Set<GitLabConnection>().AsNoTracking()
             on new { settings.OrganizationId, settings.InstanceId } equals new { connection.OrganizationId, connection.InstanceId }
         where settings.OrganizationId == company && settings.InstanceId == instance && settings.Enabled &&
             connection.OwnerId == actor && connection.State == "Connected" && connection.Instance == settings.Instance
         select new GitLabImportStamp(settings.Instance, settings.Version, connection.Version)).SingleOrDefaultAsync(ct);
}
