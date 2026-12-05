using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;
using Sensei.Client.Contracts;
using System.Security.Cryptography;

namespace Sensei.Host.ModelConnections;

// A class avoids a generated record.ToString() containing the supplied key.
public sealed class ModelConnectionInput
{
    public string Endpoint { get; init; } = "";
    public string Model { get; init; } = "";
    public string? ApiKey { get; init; }
    public bool Enabled { get; init; }
}
public sealed record ModelConnectionView(string Endpoint, string Model, bool Enabled, bool HasKey, bool KeyAvailable,
    int RecipientRevision, int CredentialRevision, string VersionToken);

public sealed class CompanyModelService(SenseiDbContext db, TransactionRunner tx, IOrganizationAccountAccess accounts,
    ModelCredentialProtection protection, IStaffAudit audit, IOrganizationService organizations, TimeProvider clock)
{
    private async Task Manager(Guid actor, Guid company, CancellationToken ct)
    {
        if (await accounts.OrganizationAsync(actor, ct) != company || !await accounts.ActiveAsync(actor, ct))
            throw new ResourceNotFoundException();
        if (!await db.Set<OrganizationManager>().AnyAsync(x => x.OrganizationId == company && x.OwnerId == actor, ct))
            throw new AccessDeniedException();
    }
    private ModelConnectionView View(Guid company, CompanyModelConnection? row) => new(row?.Endpoint ?? "", row?.Model ?? "",
        row?.Enabled ?? false, row?.ProtectedKey.Length > 0, row is not null && protection.Readable(company, row.ProtectedKey),
        row?.RecipientRevision ?? 0, row?.CredentialRevision ?? 0, HttpContract.VersionToken(row?.Version ?? 1));

    public Task<ModelConnectionView> Read(Guid actor, Guid company, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync($"organization:{company}", ct);
        await Manager(actor, company, ct);
        return View(company, await db.Set<CompanyModelConnection>().AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == company, ct));
    }, ct);

    public Task<ModelConnectionView> Configure(Guid actor, Guid company, ModelConnectionInput input, int version, CancellationToken ct) => tx.RunAsync(async () =>
    {
        await tx.LockAsync($"organization:{company}", ct);
        await Manager(actor, company, ct);
        var row = await db.Set<CompanyModelConnection>().SingleOrDefaultAsync(x => x.OrganizationId == company, ct);
        VersionPrecondition.RequireCurrent(row?.Version ?? 1, version);
        var endpoint = Endpoint(input.Endpoint);
        var model = input.Model?.Trim();
        if (string.IsNullOrWhiteSpace(model) || model.Length > 160 || model.Any(char.IsControl)) throw Invalid("model_invalid");
        if (input.ApiKey is { } key && (key.Length == 0 || key.Length > 4096 || key.Any(c => c < 33 || c > 126)))
            throw Invalid("key_invalid");
        if (row is null) { row = new() { OrganizationId = company }; db.Add(row); }
        if (row.Endpoint != endpoint || row.Model != model) row.RecipientRevision++;
        if (input.ApiKey is not null)
        {
            row.ProtectedKey = protection.Protect(company, input.ApiKey);
            row.CredentialRevision++;
        }
        if (input.Enabled && !protection.Readable(company, row.ProtectedKey)) throw Invalid("key_required");
        row.Endpoint = endpoint; row.Model = model; row.Enabled = input.Enabled; row.Version++;
        await audit.Record("ModelConnectionConfigured", "Organization", company, "Company model connection",
            $"enabled={row.Enabled}; version={row.Version}; recipientRevision={row.RecipientRevision}; credentialRevision={row.CredentialRevision}", ct);
        return View(company, row);
    }, ct);

    private async Task<CompanyModelConnection> AuthorizedConnection(Guid actor, Guid company, Guid project, Guid repository, CancellationToken ct)
    {
        await tx.LockAsync($"organization:{company}", ct);
        await organizations.Repository(actor, company, project, repository, ct);
        if (!await db.Set<ProjectRepository>().AnyAsync(x => x.OrganizationId == company && x.ProjectId == project && x.RepositoryId == repository, ct))
            throw new ResourceNotFoundException();
        return await db.Set<CompanyModelConnection>().AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == company, ct)
            ?? throw new ApiContractException("model_connection_unavailable", 409, "Model connection unavailable", "The company manager must configure the model connection.");
    }
    public Task<WorkModelMetadata> Metadata(Guid actor, Guid company, Guid project, Guid repository, CancellationToken ct) => tx.RunAsync(async () =>
    {
        var row = await AuthorizedConnection(actor, company, project, repository, ct);
        return new WorkModelMetadata(company, project, repository, row.Endpoint, row.Model, row.RecipientRevision, row.Enabled && protection.Readable(company, row.ProtectedKey));
    }, ct);

    public async Task<WorkModelCredential> Issue(Guid actor, Guid company, Guid project, Guid repository, WorkModelRequest request, CancellationToken ct)
    {
        try
        {
            return await tx.RunAsync(async () =>
            {
                var row = await AuthorizedConnection(actor, company, project, repository, ct);
                if (request.RequestId == Guid.Empty || request.ExpectedRecipientRevision < 1) throw Invalid("request_invalid");
                if (!row.Enabled) throw new ApiContractException("model_connection_disabled", 409, "Model connection disabled", "The company model connection is disabled.");
                if (row.RecipientRevision != request.ExpectedRecipientRevision) throw new ApiContractException("model_recipient_changed", 409, "Model recipient changed", "Preview and confirm the current endpoint and model before sending.");
                string key;
                try { key = protection.Unprotect(company, row.ProtectedKey); }
                catch (CryptographicException) { throw new ApiContractException("model_key_unavailable", 503, "Model key unavailable", "The company manager must replace the stored key or restore its protection."); }
                await audit.Record("ModelCredentialIssued", "Organization", company, "Company model connection",
                    $"project={project}; repository={repository}; request={request.RequestId}; recipientRevision={row.RecipientRevision}; credentialRevision={row.CredentialRevision}", ct);
                return new WorkModelCredential { OrganizationId = company, ProjectId = project, RepositoryId = repository, Endpoint = row.Endpoint,
                    Model = row.Model, RecipientRevision = row.RecipientRevision, CredentialRevision = row.CredentialRevision, ApiKey = key,
                    DispatchBefore = clock.GetUtcNow().AddSeconds(30) };
            }, ct);
        }
        catch (Exception error) when (error is ApiContractException or AccessDeniedException or ResourceNotFoundException)
        {
            await audit.Record("ModelCredentialDenied", "Organization", company, "Company model connection", $"project={project}; repository={repository}; request={request.RequestId}", ct);
            await db.CommitAsync(ct);
            throw;
        }
    }

    private static ApiContractException Invalid(string code) => new("model_connection_" + code, 400, "Invalid model connection", "Check the model connection settings.");
    internal static string Endpoint(string? input)
    {
        var value = input?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 2048 || value.Any(char.IsWhiteSpace) || value.Any(char.IsControl) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host.Length == 0 ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || !uri.IsWellFormedOriginalString())
            throw Invalid("endpoint_invalid");
        return uri.AbsoluteUri;
    }
}
