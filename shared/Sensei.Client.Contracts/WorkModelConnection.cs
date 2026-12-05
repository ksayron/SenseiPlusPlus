namespace Sensei.Client.Contracts;

public sealed record WorkAgentProfile(Guid OwnerId, string DisplayName, Guid OrganizationId);
public sealed record WorkModelMetadata(Guid OrganizationId, Guid ProjectId, Guid RepositoryId, string Endpoint, string Model, int RecipientRevision, bool Enabled);
public sealed record WorkModelRequest(int ExpectedRecipientRevision, Guid RequestId);

// Only the dedicated server/native exchange serializes this object. No generated secret-bearing ToString.
public sealed class WorkModelCredential : IDisposable
{
    private string key = "";
    public Guid OrganizationId { get; init; }
    public Guid ProjectId { get; init; }
    public Guid RepositoryId { get; init; }
    public string Endpoint { get; init; } = "";
    public string Model { get; init; } = "";
    public int RecipientRevision { get; init; }
    public int CredentialRevision { get; init; }
    public DateTimeOffset DispatchBefore { get; init; }
    public string ApiKey { get => key; init => key = value; }
    public void Dispose() => key = "";
}
