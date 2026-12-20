using Microsoft.EntityFrameworkCore;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Host.GitLab;

public sealed record GitLabDiscoveredRepository(long Id, string Name, string Path, string Remote, Guid InstanceId);
public sealed record GitLabDiscoveredProject(Guid Id, string Name, GitLabDiscoveredRepository[] Repositories);
public sealed record GitLabProjectDiscovery(GitLabDiscoveredProject[] Projects, bool Incomplete, bool Connected,
    GitLabWorkIssue[]? InitialIssues = null);

public sealed partial class GitLabService
{
    private sealed record DiscoveryConnection(Guid InstanceId, string Origin, long UserId, int ConnectionVersion, int ConfigurationVersion);
    private sealed record DiscoveryPin(Guid InstanceId, Guid ProjectId, long ProviderProjectId, string Remote);
    private Task<DiscoveryPin[]> DiscoveryPins(Guid company, CancellationToken ct) =>
        (from identity in db.Set<GitLabRepositoryIdentity>().AsNoTracking()
         join link in db.Set<ProjectRepository>().AsNoTracking()
             on new { identity.OrganizationId, identity.RepositoryId } equals new { link.OrganizationId, link.RepositoryId }
         join repository in db.Set<RegisteredRepository>().AsNoTracking()
             on new { identity.OrganizationId, Id = identity.RepositoryId } equals new { repository.OrganizationId, repository.Id }
         where identity.OrganizationId == company
         select new DiscoveryPin(identity.InstanceId, link.ProjectId, identity.ProviderProjectId, repository.Remote)).ToArrayAsync(ct);
    private sealed record VerifiedRepository(DiscoveryConnection Connection, long GroupId, string GroupPath, Guid ProjectId, GitLabDiscoveredRepository Repository, bool FromMapping, DiscoveryPin[] Pins);

    private Task<DiscoveryConnection[]> DiscoveryConnections(Guid actor, Guid company, CancellationToken ct) =>
        (from settings in db.Set<GitLabConfiguration>().AsNoTracking()
         join connection in db.Set<GitLabConnection>().AsNoTracking()
             on new { settings.OrganizationId, settings.InstanceId } equals new { connection.OrganizationId, connection.InstanceId }
         where settings.OrganizationId == company && settings.Enabled && connection.OwnerId == actor &&
             connection.State == "Connected" && connection.ProviderUserId != null && connection.Instance == settings.Instance
         orderby settings.InstanceId
         select new DiscoveryConnection(settings.InstanceId, settings.Instance, connection.ProviderUserId!.Value,
             connection.Version, settings.Version)).ToArrayAsync(ct);

    public async Task<GitLabProjectDiscovery> DiscoverProjects(Guid actor, Guid company, CancellationToken ct,
        Guid? project = null, bool firstIssues = false)
    {
        await Work(actor, company, ct);
        var connections = await DiscoveryConnections(actor, company, ct);
        if (connections.Length == 0) return new([], false, false);

        // Only project pages supply a scope. Never fetch capabilities for unrelated repositories.
        var mappings = await db.Set<GitLabGroupMapping>().AsNoTracking()
            .Where(x => x.OrganizationId == company && (project == null || x.ProjectId == project)).ToArrayAsync(ct);
        var pins = (await DiscoveryPins(company, ct)).Where(p => project == null || p.ProjectId == project).ToArray();
        VerifiedRepository? first = null;
        GitLabWorkIssue[]? initialIssues = null;
        var relevant = connections.Where(c => mappings.Any(m => m.InstanceId == c.InstanceId && m.Origin == c.Origin) ||
            pins.Any(p => p.InstanceId == c.InstanceId && GitLabApi.RepositoryPath(p.Remote, c.Origin) is not null)).ToArray();
        const int instanceLimit = 4, repositoryLimit = 30;
        var remaining = repositoryLimit;
        var incomplete = relevant.Length > instanceLimit;
        var verified = new List<VerifiedRepository>();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));

        foreach (var connected in relevant.Take(instanceLimit))
        {
            if (deadline.IsCancellationRequested || remaining == 0)
            {
                incomplete = true;
                break;
            }
            var instanceMappings = mappings.Where(m => m.InstanceId == connected.InstanceId && m.Origin == connected.Origin)
                .ToDictionary(m => (m.ProviderGroupId, m.GroupPath));
            var instancePins = pins.Where(p => p.InstanceId == connected.InstanceId).ToLookup(p => p.ProviderProjectId);
            try
            {
                var external = await WithToken(actor, company, connected.InstanceId, async (provider, token) =>
                {
                    if (!StringComparer.Ordinal.Equals(provider.Instance, connected.Origin))
                        throw new GitLabRemoteException("configuration_required");
                    var catalog = await provider.ImportCatalog(token, deadline.Token);
                    var result = new List<VerifiedRepository>();
                    incomplete |= catalog.Truncated;
                    foreach (var repository in catalog.Repositories)
                    {
                        instanceMappings.TryGetValue((repository.ProviderGroupId, repository.Group), out var mapping);
                        var matchingPins = instancePins[repository.Id].Where(p =>
                            StringComparer.Ordinal.Equals(GitLabApi.RepositoryPath(p.Remote, connected.Origin), repository.Path)).ToArray();
                        if (mapping is null && matchingPins.Length == 0) continue;
                        if (remaining == 0 || deadline.IsCancellationRequested) { incomplete = true; break; }
                        remaining--;
                        try
                        {
                            var grant = await provider.Capability(token, repository.Path, connected.UserId, deadline.Token);
                            if (!grant.Active || !grant.Member || !grant.DownloadCode || grant.UserId != connected.UserId ||
                                grant.ProjectId != repository.Id) continue;
                            var discovered = new GitLabDiscoveredRepository(repository.Id, repository.Name, repository.Path, repository.Remote, connected.InstanceId);
                            var pinnedProjects = matchingPins.Select(p => p.ProjectId);
                            var projectIds = mapping is null ? pinnedProjects : pinnedProjects.Append(mapping.ProjectId);
                            foreach (var projectId in projectIds.Distinct())
                                result.Add(new(connected, repository.ProviderGroupId, repository.Group, projectId,
                                    discovered, mapping?.ProjectId == projectId, matchingPins.Where(p => p.ProjectId == projectId).ToArray()));
                        }
                        catch (GitLabRemoteException e) when (e.Code == "permission_denied") { }
                        catch (Exception e) when (e is not GitLabRemoteException { CredentialsInvalid: true } && RemoteFailure(e, ct))
                        { incomplete = true; }
                    }
                    // The first assigned page uses this request's verified grant. WithToken rechecks
                    // actor/connection/configuration after this read; mapping and pins are checked below.
                    if (project.HasValue && firstIssues && verified.Count == 0 && result.Count > 0)
                    {
                        first = result[0];
                        var repo = first.Repository;
                        initialIssues = await ReadOpenIssues(provider, token, repo.Path, repo.Id, true, 1, deadline.Token);
                    }
                    return result;
                }, deadline.Token);
                verified.AddRange(external);
            }
            catch (Exception e) when (RemoteFailure(e, ct)) { incomplete = true; }
        }

        await Work(actor, company, ct);
        var currentConnections = (await DiscoveryConnections(actor, company, ct)).ToHashSet();
        var currentMappings = (await db.Set<GitLabGroupMapping>().AsNoTracking().Where(x => x.OrganizationId == company).ToArrayAsync(ct))
            .Select(x => (x.InstanceId, x.Origin, x.ProviderGroupId, x.GroupPath, x.ProjectId)).ToHashSet();
        var currentPins = (await DiscoveryPins(company, ct)).ToHashSet();
        var valid = verified.Where(x => currentConnections.Contains(x.Connection) &&
            ((x.FromMapping && currentMappings.Contains((x.Connection.InstanceId, x.Connection.Origin, x.GroupId, x.GroupPath, x.ProjectId))) ||
             x.Pins.Any(currentPins.Contains))).ToArray();
        incomplete |= valid.Length != verified.Count;
        var ids = valid.Select(x => x.ProjectId).Distinct().ToArray();
        if (ids.Length == 0) return new([], incomplete, currentConnections.Count > 0);
        var names = await db.Set<ProductProject>().AsNoTracking().Where(x => x.OrganizationId == company && ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        return new(valid.GroupBy(x => x.ProjectId).Where(x => names.ContainsKey(x.Key)).Select(x =>
            new GitLabDiscoveredProject(x.Key, names[x.Key], x.Select(i => i.Repository).ToArray()))
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id).ToArray(), incomplete, currentConnections.Count > 0,
            ReferenceEquals(first, valid.FirstOrDefault()) ? initialIssues : null);
    }
}
