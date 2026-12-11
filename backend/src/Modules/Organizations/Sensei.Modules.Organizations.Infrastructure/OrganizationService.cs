using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

namespace Sensei.Modules.Organizations.Infrastructure;

internal sealed partial class OrganizationService(SenseiDbContext db, TransactionRunner tx,
    IOrganizationAccountAccess accounts, IExternalRepositoryPermissions external, TimeProvider clock) : IOrganizationService
{
    private async Task RequireActor(Guid actor, Guid organization, CancellationToken ct)
    {
        if (await accounts.OrganizationAsync(actor, ct) != organization
            || !await accounts.ActiveAsync(actor, ct)) throw new ResourceNotFoundException();
    }
    private Task<bool> IsManager(Guid actor, Guid organization, CancellationToken ct) =>
        db.Set<OrganizationManager>().AnyAsync(x => x.OrganizationId == organization && x.OwnerId == actor, ct);
    private Task<ProjectRole?> Role(Guid actor, Guid project, CancellationToken ct) =>
        db.Set<ProjectMembership>().Where(x => x.ProjectId == project && x.OwnerId == actor).Select(x => (ProjectRole?)x.Role).SingleOrDefaultAsync(ct);
    private async Task RequireManager(Guid actor, Guid organization, CancellationToken ct)
    { await RequireActor(actor, organization, ct); if (!await IsManager(actor, organization, ct)) throw new AccessDeniedException(); }
    private async Task<ProductProject> Accessible(Guid actor, Guid organization, Guid project, bool manage, CancellationToken ct)
    {
        await RequireActor(actor, organization, ct);
        var value = await db.Set<ProductProject>().SingleOrDefaultAsync(x => x.Id == project && x.OrganizationId == organization, ct) ?? throw new ResourceNotFoundException();
        var manager = await IsManager(actor, organization, ct);
        var role = await Role(actor, project, ct);
        if (!manager && role is null) throw new ResourceNotFoundException();
        if (manage && !manager && role != ProjectRole.Lead) throw new AccessDeniedException();
        return value;
    }
    private async Task RequireEmployee(Guid organization, Guid owner, CancellationToken ct)
    {
        if (await accounts.OrganizationAsync(owner, ct) != organization
            || !await accounts.ActiveAsync(owner, ct)) throw new ResourceNotFoundException();
    }
    // The company lock orders all membership/configuration mutations. Authorization is read only after it is held.
    private async Task Lock(Guid organization, CancellationToken ct) => await tx.LockAsync($"organization:{organization}", ct);
    private async Task<ProjectView> View(ProductProject p, Guid actor, CancellationToken ct) => new(p.Id, p.Name, p.Summary, await Role(actor, p.Id, ct), p.Version);
    private static RepositoryView View(RegisteredRepository r) => new(r.Id, r.Name, r.Remote, r.Version);
    private async Task<RegisteredRepository> Registered(Guid organization, Guid repository, CancellationToken ct) =>
        await db.Set<RegisteredRepository>().SingleOrDefaultAsync(x => x.Id == repository && x.OrganizationId == organization, ct) ?? throw new ResourceNotFoundException();

    public async Task<OrganizationView> Current(Guid actor, CancellationToken ct)
    {
        var organization = await accounts.OrganizationAsync(actor, ct) ?? throw new ResourceNotFoundException();
        await RequireActor(actor, organization, ct);
        var value = await db.Set<Organization>().SingleAsync(x => x.Id == organization, ct);
        return new(value.Id, value.Name, await IsManager(actor, organization, ct), value.Version);
    }
    public Task<OrganizationView> Rename(Guid actor, Guid organization, string name, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(organization, ct); await RequireManager(actor, organization, ct);
        var value = await db.Set<Organization>().SingleAsync(x => x.Id == organization, ct);
        VersionPrecondition.RequireCurrent(value.Version, version); value.Rename(name);
        return new OrganizationView(value.Id, value.Name, true, value.Version);
    }, ct);
    public async Task<IReadOnlyCollection<EmployeeView>> Employees(Guid actor, Guid organization, Guid? project, CancellationToken ct)
    {
        if (project is { } id) await Accessible(actor, organization, id, true, ct); else await RequireManager(actor, organization, ct);
        var users = await accounts.EmployeesAsync(organization, ct);
        var active = new List<EmployeeView>();
        foreach (var user in users) if (await accounts.ActiveAsync(user.Id, ct)) active.Add(user);
        return active;
    }
    public async Task<IReadOnlyCollection<ProjectView>> Projects(Guid actor, Guid organization, CancellationToken ct)
    {
        await RequireActor(actor, organization, ct);
        var manager = await IsManager(actor, organization, ct);
        return await (from p in db.Set<ProductProject>()
            where p.OrganizationId == organization && (manager || db.Set<ProjectMembership>().Any(m => m.ProjectId == p.Id && m.OwnerId == actor))
            orderby p.Id
            select new ProjectView(p.Id, p.Name, p.Summary, db.Set<ProjectMembership>().Where(m => m.ProjectId == p.Id && m.OwnerId == actor).Select(m => (ProjectRole?)m.Role).SingleOrDefault(), p.Version)).ToArrayAsync(ct);
    }
    public async Task<ProjectView> Project(Guid actor, Guid organization, Guid project, CancellationToken ct) => await View(await Accessible(actor, organization, project, false, ct), actor, ct);
    public Task<ProjectView> CreateProject(Guid actor, Guid organization, string name, string summary, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(organization, ct); await RequireManager(actor, organization, ct);
        var p = ProductProject.Create(organization, name, summary, clock.GetUtcNow()); db.Add(p);
        return new ProjectView(p.Id, p.Name, p.Summary, null, p.Version);
    }, ct);
    private Task<ProjectView> Change(Guid actor, Guid organization, Guid project, int version, Func<ProductProject, Task> action, CancellationToken ct, bool manage = true) => tx.RunAsync(async () =>
    {
        await Lock(organization, ct); var p = await Accessible(actor, organization, project, manage, ct);
        VersionPrecondition.RequireCurrent(p.Version, version); await action(p);
        await db.CommitAsync(ct);
        return await View(p, actor, ct);
    }, ct);
    public Task<ProjectView> UpdateProject(Guid actor, Guid organization, Guid project, string name, string summary, int version, CancellationToken ct) =>
        Change(actor, organization, project, version, p => { p.Update(name, summary); return Task.CompletedTask; }, ct);
    public async Task<IReadOnlyCollection<MembershipView>> Members(Guid actor, Guid organization, Guid project, CancellationToken ct)
    {
        await Accessible(actor, organization, project, true, ct);
        var employees = await accounts.EmployeesAsync(organization, ct);
        var members = await db.Set<ProjectMembership>().AsNoTracking().Where(m => m.ProjectId == project && m.OrganizationId == organization).OrderBy(m => m.OwnerId).ToArrayAsync(ct);
        return (from m in members join employee in employees on m.OwnerId equals employee.Id
            select new MembershipView(m.OwnerId, employee.DisplayName, m.Role)).ToArray();
    }
    public Task<ProjectView> AssignMember(Guid actor, Guid organization, Guid project, Guid owner, ProjectRole role, int version, CancellationToken ct) =>
        Change(actor, organization, project, version, async p =>
        {
            await RequireEmployee(organization, owner, ct);
            var m = await db.Set<ProjectMembership>().SingleOrDefaultAsync(x => x.ProjectId == project && x.OwnerId == owner, ct);
            if (m is null) db.Add(ProjectMembership.Assign(organization, project, owner, role)); else m.ChangeRole(role);
            // Downgrading to Observer cannot leave a dormant repository grant to revive on a later promotion.
            if (role == ProjectRole.Observer) db.RemoveRange(await db.Set<RepositoryAssignment>().Where(x => x.ProjectId == project && x.OwnerId == owner).ToArrayAsync(ct));
            p.Touch();
        }, ct);
    public Task<ProjectView> RemoveMember(Guid actor, Guid organization, Guid project, Guid owner, int version, CancellationToken ct) =>
        Change(actor, organization, project, version, async p =>
        {
            var m = await db.Set<ProjectMembership>().SingleOrDefaultAsync(x => x.ProjectId == project && x.OwnerId == owner, ct) ?? throw new ResourceNotFoundException();
            db.Remove(m); p.Touch(); // FK cascade revokes repository assignments; no successor is selected.
        }, ct, manage: actor != owner);
    public async Task<IReadOnlyCollection<RepositoryView>> RegisteredRepositories(Guid actor, Guid organization, CancellationToken ct)
    {
        await RequireManager(actor, organization, ct);
        return await db.Set<RegisteredRepository>().Where(x => x.OrganizationId == organization).OrderBy(x => x.Id).Select(x => new RepositoryView(x.Id, x.Name, x.Remote, x.Version)).ToArrayAsync(ct);
    }
    public async Task<RepositoryView> GetRegisteredRepository(Guid actor, Guid organization, Guid repository, CancellationToken ct)
    { await RequireManager(actor, organization, ct); return View(await Registered(organization, repository, ct)); }
    public Task<RepositoryView> RegisterRepository(Guid actor, Guid organization, string name, string remote, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(organization, ct); await RequireManager(actor, organization, ct);
        var r = RegisteredRepository.Register(organization, name, remote, clock.GetUtcNow()); db.Add(r); return View(r);
    }, ct);
    public Task<RepositoryView> RenameRepository(Guid actor, Guid organization, Guid repository, string name, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await Lock(organization, ct); await RequireManager(actor, organization, ct); var r = await Registered(organization, repository, ct);
        VersionPrecondition.RequireCurrent(r.Version, version); r.Rename(name); return View(r);
    }, ct);
    public async Task<IReadOnlyCollection<RepositoryLinkView>> RepositoryLinks(Guid actor, Guid organization, Guid project, CancellationToken ct)
    {
        await Accessible(actor, organization, project, true, ct);
        var links = await (from link in db.Set<ProjectRepository>() join r in db.Set<RegisteredRepository>() on link.RepositoryId equals r.Id
            where link.OrganizationId == organization && link.ProjectId == project && r.OrganizationId == organization orderby r.Id
            select new RepositoryLinkView(r.Id, r.Name, false)).ToArrayAsync(ct);
        var managed = await external.ManagedAsync(organization, links.Select(x => x.Id).ToArray(), ct);
        return links.Select(x => x with { ProviderManaged = managed.Contains(x.Id) }).ToArray();
    }
    public Task<ProjectView> LinkRepository(Guid actor, Guid organization, Guid project, Guid repository, bool link, int version, CancellationToken ct) =>
        Change(actor, organization, project, version, async p =>
        {
            await Registered(organization, repository, ct);
            var existing = await db.Set<ProjectRepository>().SingleOrDefaultAsync(x => x.ProjectId == project && x.RepositoryId == repository, ct);
            if (link && existing is null) db.Add(ProjectRepository.Link(organization, project, repository));
            if (!link && existing is not null) db.Remove(existing);
            p.Touch();
        }, ct);
    public async Task<IReadOnlyCollection<RepositoryLinkView>> RepositoryOptions(Guid actor, Guid organization, Guid project, CancellationToken ct)
    {
        await Accessible(actor, organization, project, true, ct);
        return await db.Set<RegisteredRepository>().AsNoTracking().Where(x => x.OrganizationId == organization)
            .OrderBy(x => x.Id).Select(x => new RepositoryLinkView(x.Id, x.Name, false)).ToArrayAsync(ct);
    }
    public async Task<IReadOnlyCollection<RepositoryAccessView>> RepositoryAccess(Guid actor, Guid organization, Guid project, Guid repository, CancellationToken ct)
    {
        await Accessible(actor, organization, project, true, ct);
        if (!await db.Set<ProjectRepository>().AnyAsync(x => x.OrganizationId == organization && x.ProjectId == project && x.RepositoryId == repository, ct))
            throw new ResourceNotFoundException();
        var members = await Members(actor, organization, project, ct);
        var assigned = await db.Set<RepositoryAssignment>().AsNoTracking()
            .Where(x => x.OrganizationId == organization && x.ProjectId == project && x.RepositoryId == repository).Select(x => x.OwnerId).ToArrayAsync(ct);
        var managed = (await external.ManagedAsync(organization, [repository], ct)).Contains(repository);
        var result = new List<RepositoryAccessView>();
        foreach (var member in members)
        {
            var active = await accounts.ActiveAsync(member.Id, ct);
            var permission = active ? await external.InspectAsync(organization, member.Id, repository, ct)
                : new ExternalRepositoryPermission(ExternalRepositoryDecision.Unknown, "GitLab.com", "account_inactive");
            var hasAssignment = assigned.Contains(member.Id);
            result.Add(new(member.Id, member.DisplayName, member.Role, active, hasAssignment, permission,
                active && member.Role != ProjectRole.Observer && (managed || hasAssignment) && permission.Decision == ExternalRepositoryDecision.Allowed
                && permission.ExpiresAt > clock.GetUtcNow(), managed));
        }
        // Recheck after collecting permission data: an intervening role change must not return a privileged roster.
        await Accessible(actor, organization, project, true, ct);
        return result;
    }
    public Task<ProjectView> AssignRepository(Guid actor, Guid organization, Guid project, Guid repository, Guid owner, bool grant, int version, CancellationToken ct) =>
        Change(actor, organization, project, version, async p =>
        {
            if (!await db.Set<ProjectRepository>().AnyAsync(x => x.OrganizationId == organization && x.ProjectId == project && x.RepositoryId == repository, ct)) throw new ResourceNotFoundException();
            var membership = await db.Set<ProjectMembership>().SingleOrDefaultAsync(x => x.ProjectId == project && x.OwnerId == owner, ct) ?? throw new ResourceNotFoundException();
            var existing = await db.Set<RepositoryAssignment>().SingleOrDefaultAsync(x => x.ProjectId == project && x.RepositoryId == repository && x.OwnerId == owner, ct);
            if (grant)
            {
                await RequireEmployee(organization, owner, ct);
                if (membership.Role == ProjectRole.Observer || await external.ReadAsync(organization, owner, repository, ct) != ExternalRepositoryDecision.Allowed) throw new AccessDeniedException("Repository permission is not verified.");
                if (existing is null) db.Add(RepositoryAssignment.Assign(organization, project, repository, owner));
            }
            else if (existing is not null) db.Remove(existing);
            p.Touch();
        }, ct);
    public async Task<IReadOnlyCollection<RepositoryView>> Repositories(Guid actor, Guid organization, Guid project, CancellationToken ct)
    {
        await Accessible(actor, organization, project, false, ct);
        if (await Role(actor, project, ct) is not (ProjectRole.Lead or ProjectRole.Developer)) return Array.Empty<RepositoryView>();
        var candidates = await (from link in db.Set<ProjectRepository>() join r in db.Set<RegisteredRepository>() on link.RepositoryId equals r.Id
            where link.OrganizationId == organization && link.ProjectId == project && r.OrganizationId == organization orderby r.Id
            select new RepositoryView(r.Id, r.Name, r.Remote, r.Version)).ToArrayAsync(ct);
        var managed = await external.ManagedAsync(organization, candidates.Select(x => x.Id).ToArray(), ct);
        var assigned = await db.Set<RepositoryAssignment>().Where(x => x.OrganizationId == organization && x.ProjectId == project && x.OwnerId == actor)
            .Select(x => x.RepositoryId).ToHashSetAsync(ct);
        var allowed = new List<RepositoryView>();
        foreach (var r in candidates)
        {
            if (!managed.Contains(r.Id) && !assigned.Contains(r.Id)) continue;
            if (await external.ReadAsync(organization, actor, r.Id, ct) != ExternalRepositoryDecision.Allowed) continue;
            var permission = await external.InspectAsync(organization, actor, r.Id, ct);
            if (permission.Decision == ExternalRepositoryDecision.Allowed && permission.ExpiresAt > clock.GetUtcNow())
                allowed.Add(r with { PermissionExpiresAt = permission.ExpiresAt });
        }
        return allowed;
    }
    public async Task<RepositoryView> Repository(Guid actor, Guid organization, Guid project, Guid repository, CancellationToken ct)
    {
        await Accessible(actor, organization, project, false, ct);
        if (await Role(actor, project, ct) is not (ProjectRole.Developer or ProjectRole.Lead) ||
            !await db.Set<ProjectRepository>().AnyAsync(x => x.OrganizationId == organization && x.ProjectId == project && x.RepositoryId == repository, ct))
            throw new ResourceNotFoundException();
        var providerManaged = (await external.ManagedAsync(organization, [repository], ct)).Contains(repository);
        if (!providerManaged &&
            !await db.Set<RepositoryAssignment>().AnyAsync(x => x.OrganizationId == organization && x.ProjectId == project && x.RepositoryId == repository && x.OwnerId == actor, ct))
            throw new ResourceNotFoundException();
        if (await external.ReadAsync(organization, actor, repository, ct) != ExternalRepositoryDecision.Allowed) throw new AccessDeniedException("Repository permission is not verified.");
        var view = View(await Registered(organization, repository, ct));
        if (!providerManaged) return view;
        var verified = await external.InspectAsync(organization, actor, repository, ct);
        if (verified.Decision != ExternalRepositoryDecision.Allowed || verified.ExpiresAt is null || verified.ExpiresAt <= clock.GetUtcNow())
            throw new AccessDeniedException("Repository permission is not verified.");
        return view with { PermissionExpiresAt = verified.ExpiresAt };
    }
}
