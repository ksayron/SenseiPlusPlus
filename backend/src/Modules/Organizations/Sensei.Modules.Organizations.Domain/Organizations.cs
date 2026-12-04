namespace Sensei.Modules.Organizations.Domain;

public enum ProjectRole { Lead, Developer, Observer }

public sealed class Organization
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public int Version { get; private set; } = 1;
    public DateTimeOffset CreatedAt { get; private set; }
    private Organization() { }
    public static Organization Create(string name, DateTimeOffset now) => new() { Id = Guid.NewGuid(), Name = OrganizationText.Name(name), CreatedAt = now };
    public void Rename(string name) { Name = OrganizationText.Name(name); Version++; }
}

// Trusted provisioning assigns a manager; ordinary members cannot claim this authority.
public sealed class OrganizationManager
{
    public Guid OrganizationId { get; private set; }
    public Guid OwnerId { get; private set; }
    private OrganizationManager() { }
    public static OrganizationManager Assign(Guid organization, Guid owner) => new() { OrganizationId = organization, OwnerId = owner };
}

public sealed class ProductProject
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Name { get; private set; } = "";
    public string Summary { get; private set; } = "";
    public int Version { get; private set; } = 1;
    public DateTimeOffset CreatedAt { get; private set; }
    private ProductProject() { }
    public static ProductProject Create(Guid organization, string name, string summary, DateTimeOffset now) => new()
    { Id = Guid.NewGuid(), OrganizationId = organization, Name = OrganizationText.Name(name), Summary = OrganizationText.Summary(summary), CreatedAt = now };
    public void Update(string name, string summary) { Name = OrganizationText.Name(name); Summary = OrganizationText.Summary(summary); Touch(); }
    public void Touch() => Version++;
}

public sealed class ProjectMembership
{
    public Guid OrganizationId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid OwnerId { get; private set; }
    public ProjectRole Role { get; private set; }
    private ProjectMembership() { }
    public static ProjectMembership Assign(Guid organization, Guid project, Guid owner, ProjectRole role)
    { Validate(role); return new() { OrganizationId = organization, ProjectId = project, OwnerId = owner, Role = role }; }
    public void ChangeRole(ProjectRole role) { Validate(role); Role = role; }
    private static void Validate(ProjectRole role) { if (!Enum.IsDefined(role)) throw new ArgumentException("Unknown project role."); }
}

public sealed class RegisteredRepository
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Name { get; private set; } = "";
    public string Remote { get; private set; } = "";
    public int Version { get; private set; } = 1;
    public DateTimeOffset CreatedAt { get; private set; }
    private RegisteredRepository() { }
    public static RegisteredRepository Register(Guid organization, string name, string remote, DateTimeOffset now)
        => new() { Id = Guid.NewGuid(), OrganizationId = organization, Name = OrganizationText.Name(name), Remote = OrganizationText.Remote(remote), CreatedAt = now };
    // Changing identity/remotes is deliberately left to the provider/remote matching integration.
    public void Rename(string name) { Name = OrganizationText.Name(name); Version++; }
}

public sealed class ProjectRepository
{
    public Guid OrganizationId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid RepositoryId { get; private set; }
    private ProjectRepository() { }
    public static ProjectRepository Link(Guid organization, Guid project, Guid repository) => new() { OrganizationId = organization, ProjectId = project, RepositoryId = repository };
}

public sealed class RepositoryAssignment
{
    public Guid OrganizationId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid RepositoryId { get; private set; }
    public Guid OwnerId { get; private set; }
    private RepositoryAssignment() { }
    public static RepositoryAssignment Assign(Guid organization, Guid project, Guid repository, Guid owner) => new()
    { OrganizationId = organization, ProjectId = project, RepositoryId = repository, OwnerId = owner };
}

internal static class OrganizationText
{
    public static string Name(string value) => Required(value, 200);
    public static string Summary(string value)
    { if (value is null || value.Length > 2000 || value.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))) throw new ArgumentException("Invalid project summary."); return value.Trim(); }
    private static string Required(string value, int limit)
    { if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > limit || value.Any(char.IsControl)) throw new ArgumentException("Invalid organization resource text."); return value.Trim(); }
    public static string Remote(string value)
    {
        value = Required(value, 2048);
        // Registered configuration only: never fetch remote URLs on the server or accept embedded credentials.
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "ssh")
        {
            if (uri.Host.Length == 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.AbsolutePath is "" or "/" ||
                (uri.Scheme == "https" && uri.UserInfo.Length > 0) || uri.UserInfo.Contains(':')) throw new ArgumentException("Use a repository remote without credentials.");
            return value;
        }
        if (System.Text.RegularExpressions.Regex.IsMatch(value, @"^git@[a-zA-Z0-9.-]+:[^\s?#:]+$")) return value;
        throw new ArgumentException("Use an HTTPS or SSH repository remote without credentials.");
    }
}
