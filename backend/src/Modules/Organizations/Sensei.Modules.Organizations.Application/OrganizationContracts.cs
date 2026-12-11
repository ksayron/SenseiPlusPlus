using Sensei.Modules.Organizations.Domain;
using Sensei.Client.Contracts;

namespace Sensei.Modules.Organizations.Application;

public sealed record OrganizationView(Guid Id, string Name, bool IsManager, int Version);
public sealed record ProjectView(Guid Id, string Name, string Summary, ProjectRole? Role, int Version);
public sealed record EmployeeView(Guid Id, string DisplayName, string Email);
public sealed record MembershipView(Guid Id, string DisplayName, ProjectRole Role);
public sealed record RepositoryView(Guid Id, string Name, string Remote, int Version, DateTimeOffset? PermissionExpiresAt = null);
public sealed record RepositoryLinkView(Guid Id, string Name, bool ProviderManaged = false);
public sealed record ReviewRulesView(ProjectReviewRules Rules, int Version);

public enum ExternalRepositoryDecision { Unknown, Denied, Allowed }
public sealed record ExternalRepositoryPermission(ExternalRepositoryDecision Decision, string Source, string Reason,
    DateTimeOffset? CheckedAt = null, DateTimeOffset? ExpiresAt = null);
public sealed record RepositoryAccessView(Guid Id, string DisplayName, ProjectRole Role, bool Active, bool Assigned,
    ExternalRepositoryPermission Permission, bool EffectiveAccess, bool ProviderManaged = false);
public interface IExternalRepositoryPermissions
{
    // Only an existing provider pin on an enabled instance can replace a manual repository assignment.
    Task<IReadOnlySet<Guid>> ManagedAsync(Guid organization, IReadOnlyCollection<Guid> candidates, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
    Task<ExternalRepositoryDecision> ReadAsync(Guid organization, Guid owner, Guid repository, CancellationToken ct);
    // Inspect current verification without initiating provider calls for other employees.
    Task<ExternalRepositoryPermission> InspectAsync(Guid organization, Guid owner, Guid repository, CancellationToken ct);
}
public interface IOrganizationAccountAccess
{
    Task<bool> ActiveAsync(Guid owner, CancellationToken ct);
    Task<Guid?> OrganizationAsync(Guid owner, CancellationToken ct);
    Task<IReadOnlyCollection<EmployeeView>> EmployeesAsync(Guid organization, CancellationToken ct);
}

public interface IOrganizationService
{
    Task<ReviewRulesView> ReviewRules(Guid actor, Guid organization, Guid project, CancellationToken ct);
    Task<IReadOnlyCollection<ProjectReviewRules>> ReviewRulesHistory(Guid actor, Guid organization, Guid project, CancellationToken ct);
    Task<ReviewRulesView> SaveReviewRules(Guid actor, Guid organization, Guid project, ReviewRulesSettings settings, int version, CancellationToken ct);
    Task<OrganizationView> Current(Guid actor, CancellationToken ct);
    Task<OrganizationView> Rename(Guid actor, Guid organization, string name, int version, CancellationToken ct);
    Task<IReadOnlyCollection<EmployeeView>> Employees(Guid actor, Guid organization, Guid? project, CancellationToken ct);
    Task<IReadOnlyCollection<ProjectView>> Projects(Guid actor, Guid organization, CancellationToken ct);
    Task<ProjectView> Project(Guid actor, Guid organization, Guid project, CancellationToken ct);
    Task<ProjectView> CreateProject(Guid actor, Guid organization, string name, string summary, CancellationToken ct);
    Task<ProjectView> UpdateProject(Guid actor, Guid organization, Guid project, string name, string summary, int version, CancellationToken ct);
    Task<IReadOnlyCollection<MembershipView>> Members(Guid actor, Guid organization, Guid project, CancellationToken ct);
    Task<ProjectView> AssignMember(Guid actor, Guid organization, Guid project, Guid owner, ProjectRole role, int version, CancellationToken ct);
    Task<ProjectView> RemoveMember(Guid actor, Guid organization, Guid project, Guid owner, int version, CancellationToken ct);
    Task<IReadOnlyCollection<RepositoryView>> RegisteredRepositories(Guid actor, Guid organization, CancellationToken ct);
    Task<RepositoryView> GetRegisteredRepository(Guid actor, Guid organization, Guid repository, CancellationToken ct);
    Task<RepositoryView> RegisterRepository(Guid actor, Guid organization, string name, string remote, CancellationToken ct);
    Task<RepositoryView> RenameRepository(Guid actor, Guid organization, Guid repository, string name, int version, CancellationToken ct);
    Task<IReadOnlyCollection<RepositoryLinkView>> RepositoryLinks(Guid actor, Guid organization, Guid project, CancellationToken ct);
    Task<IReadOnlyCollection<RepositoryLinkView>> RepositoryOptions(Guid actor, Guid organization, Guid project, CancellationToken ct);
    Task<IReadOnlyCollection<RepositoryAccessView>> RepositoryAccess(Guid actor, Guid organization, Guid project, Guid repository, CancellationToken ct);
    Task<ProjectView> LinkRepository(Guid actor, Guid organization, Guid project, Guid repository, bool link, int version, CancellationToken ct);
    Task<ProjectView> AssignRepository(Guid actor, Guid organization, Guid project, Guid repository, Guid owner, bool grant, int version, CancellationToken ct);
    Task<IReadOnlyCollection<RepositoryView>> Repositories(Guid actor, Guid organization, Guid project, CancellationToken ct);
    Task<RepositoryView> Repository(Guid actor, Guid organization, Guid project, Guid repository, CancellationToken ct);
}
