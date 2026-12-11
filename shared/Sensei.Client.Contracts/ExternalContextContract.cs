using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Sensei.Client.Contracts;

// Provider identifiers are opaque. A document or conversation provider need not implement tasks.
public sealed record GitLabIssueChoice(long Iid, string Title, string Locator, Guid InstanceId);
public sealed record ExternalResourceRef(string Provider, Guid InstanceId, string ContainerId, string Kind, string ResourceId);
public sealed record ExternalContextProvider(string Provider, Guid InstanceId, string Instance, string[] Kinds);
public sealed record ExternalContextSource(ExternalResourceRef Reference, string Url, string Title, string Author,
    string Revision, DateTimeOffset FetchedAt, string Text, string Hash, string[] Limitations,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ContentHash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RepositoryContent = false);
public sealed record ExternalContextSelection(ExternalResourceRef Reference, string ExpectedHash, int Start = 0, int? Length = null);
public sealed record ExternalContextSnapshot(Guid Id, Guid OwnerId, Guid OrganizationId, Guid ProjectId, Guid RepositoryId,
    DateTimeOffset ApprovedAt, ExternalContextSource[] Sources,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Proof = null);
public sealed record ExternalContextStatus(ExternalResourceRef Reference, string State);
public sealed record ExternalContextFreshness(DateTimeOffset CheckedAt, ExternalContextStatus[] Sources)
{
    public bool Changed => Sources.Any(x => x.State != "Current");
    public bool Accessible => Sources.All(x => x.State is "Current" or "Changed");
}
public sealed record ExternalContextResolve(Guid InstanceId, string Locator);
public sealed record ExternalContextCapture(ExternalContextSelection[] Sources);

public static class ExternalContextContract
{
    public const int MaximumSources = 20, MaximumSourceLength = 24000, MaximumTotalLength = 120000;
    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(new UTF8Encoding(false, true).GetBytes(text)));
    public static void Validate(ExternalContextSnapshot value)
    {
        if (value.Id == Guid.Empty || value.OwnerId == Guid.Empty || value.OrganizationId == Guid.Empty || value.ProjectId == Guid.Empty ||
            value.RepositoryId == Guid.Empty || value.ApprovedAt == default || value.Proof?.Length > 4 * 1024 * 1024 || value.Sources is not { Length: > 0 and <= MaximumSources } ||
            value.Sources.Any(x => x is null || x.Reference is null || !ReportCardContract.Text(x.Reference.Provider, 80) ||
                !ReportCardContract.Text(x.Reference.ContainerId, 500) || !ReportCardContract.Text(x.Reference.Kind, 80) ||
                !ReportCardContract.Text(x.Reference.ResourceId, 1000) || !ReportCardContract.Text(x.Url, 2000) ||
                x.Title is null || x.Title.Length > 1000 || x.Author is null || x.Author.Length > 1000 ||
                x.Revision is null || x.Revision.Length > 1000 || !ReportCardContract.Text(x.Text, MaximumSourceLength) ||
                x.Hash != Hash(x.Text) || x.ContentHash is not null && (x.ContentHash.Length != 64 || x.ContentHash.Any(c => !Uri.IsHexDigit(c))) ||
                x.FetchedAt == default || x.Limitations is not { Length: <= 20 } ||
                x.Limitations.Any(l => !ReportCardContract.Text(l, 500))) ||
            value.Sources.Sum(x => x.Text.Length) > MaximumTotalLength ||
            value.Sources.Select(x => x.Reference).Distinct().Count() != value.Sources.Length)
            throw new ArgumentException("invalid_external_context");
    }
}
