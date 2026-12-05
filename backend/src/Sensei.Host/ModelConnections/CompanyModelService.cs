using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Application;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Modules.Organizations.Application;
using Sensei.Modules.Organizations.Domain;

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
    ModelCredentialProtection protection, IStaffAudit audit)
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
