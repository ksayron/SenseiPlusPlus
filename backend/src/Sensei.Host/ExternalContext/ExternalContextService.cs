using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Sensei.BuildingBlocks.Api;
using Sensei.Client.Contracts;
using Sensei.Host.Authentication;
using Sensei.Modules.Organizations.Application;

namespace Sensei.Host.ExternalContext;

public sealed class ExternalContextProviderException(string state) : Exception(state)
{
    public string State { get; } = state;
}

public interface IExternalContextProvider
{
    string Provider { get; }
    bool IsRepositoryLocator(string locator) => false;
    bool IsRepositoryResource(ExternalResourceRef reference) => false;
    Task<ExternalContextProvider[]> Instances(Guid owner, Guid company, CancellationToken ct);
    Task<ExternalContextSource[]> Resolve(Guid owner, Guid company, ExternalContextResolve input, CancellationToken ct);
    Task<ExternalContextSource> Read(Guid owner, Guid company, ExternalResourceRef reference, CancellationToken ct);
}

public sealed class ExternalContextService(IEnumerable<IExternalContextProvider> adapters, IOrganizationService organizations,
    IDataProtectionProvider protection, TimeProvider clock)
{
    private static readonly JsonSerializerOptions ReceiptJson = new(ReportCardContract.Json) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private IExternalContextProvider Adapter(string provider) => adapters.SingleOrDefault(x => x.Provider == provider) ?? throw new ArgumentException("external_provider_unsupported");
    private IDataProtector Protector(Guid company, Guid owner) => protection.CreateProtector("Sensei.ExternalContext.v1", company.ToString(), owner.ToString());
    private static ApiContractException Error(string code) => new(code, 409, "External context unavailable", code);
    private async Task RepositoryPolicy(Guid actor, Guid company, Guid project, bool requiresRepositoryContent, CancellationToken ct)
    {
        if (requiresRepositoryContent && !(await organizations.ReviewRules(actor, company, project, ct)).Rules.Settings.AllowRepositoryContext)
            throw new ApiContractException("external_context_repository_reading_denied", 403, "Repository context disabled", "The project policy does not allow additional repository context.");
    }
    public async Task<ExternalContextProvider[]> Providers(Guid actor, Guid company, Guid project, Guid repository, CancellationToken ct)
    {
        await organizations.Repository(actor, company, project, repository, ct);
        var result = new List<ExternalContextProvider>();
        foreach (var adapter in adapters) result.AddRange(await adapter.Instances(actor, company, ct));
        return result.ToArray();
    }
    public async Task<ExternalContextSource[]> Resolve(Guid actor, Guid company, Guid project, Guid repository, string provider, ExternalContextResolve input, CancellationToken ct)
    {
        await organizations.Repository(actor, company, project, repository, ct);
        await RepositoryPolicy(actor, company, project, Adapter(provider).IsRepositoryLocator(input.Locator), ct);
        try
        {
            var sources = await Adapter(provider).Resolve(actor, company, input, ct);
            await RepositoryPolicy(actor, company, project, sources.Any(x => x.RepositoryContent), ct);
            return sources;
        }
        catch (ExternalContextProviderException e) { throw Error("external_context_" + e.State.ToLowerInvariant()); }
    }
    public async Task<ExternalContextSnapshot> Capture(Guid actor, Guid company, Guid project, Guid repository, ExternalContextCapture input, CancellationToken ct)
    {
        await organizations.Repository(actor, company, project, repository, ct);
        if (input.Sources is not { Length: > 0 and <= ExternalContextContract.MaximumSources } || input.Sources.Any(x => x?.Reference is null) ||
            input.Sources.Select(x => x.Reference).Distinct().Count() != input.Sources.Length) throw new ArgumentException("invalid_external_context_selection");
        await RepositoryPolicy(actor, company, project, input.Sources.Any(x => Adapter(x.Reference.Provider).IsRepositoryResource(x.Reference)), ct);
        var sources = new List<ExternalContextSource>();
        foreach (var selection in input.Sources)
        {
            ExternalContextSource source;
            try { source = await Adapter(selection.Reference.Provider).Read(actor, company, selection.Reference, ct); }
            catch (ExternalContextProviderException e) { throw Error("external_context_" + e.State.ToLowerInvariant()); }
            if (source.Hash != selection.ExpectedHash) throw Error("external_context_changed_during_capture");
            var length = selection.Length ?? source.Text.Length - selection.Start;
            if (selection.Start < 0 || length < 1 || selection.Start > source.Text.Length - length) throw new ArgumentException("invalid_external_context_selection");
            var text = source.Text.Substring(selection.Start, length);
            sources.Add(source with { Text = text, Hash = ExternalContextContract.Hash(text),
                Limitations = [.. source.Limitations, $"selected_range:{selection.Start}:{length}"] });
        }
        await RepositoryPolicy(actor, company, project, sources.Any(x => x.RepositoryContent), ct);
        var snapshot = new ExternalContextSnapshot(Guid.NewGuid(), actor, company, project, repository, clock.GetUtcNow(), sources.ToArray());
        ExternalContextContract.Validate(snapshot);
        // The approval receipt binds exact provider-fetched content without a server-side draft cache.
        return snapshot with { Proof = Protector(company, actor).Protect(JsonSerializer.Serialize(snapshot, ReceiptJson)) };
    }
    public void Verify(ExternalContextSnapshot snapshot, Guid actor, Guid company, Guid project, Guid repository)
    {
        ExternalContextContract.Validate(snapshot);
        if (snapshot.OwnerId != actor || snapshot.OrganizationId != company || snapshot.ProjectId != project || snapshot.RepositoryId != repository ||
            string.IsNullOrWhiteSpace(snapshot.Proof)) throw Error("external_context_scope_mismatch");
        try
        {
            var original = JsonSerializer.Deserialize<ExternalContextSnapshot>(Protector(company, actor).Unprotect(snapshot.Proof), ReportCardContract.Json);
            if (ReportCardContract.Digest(original) != ReportCardContract.Digest(snapshot with { Proof = null })) throw Error("external_context_receipt_invalid");
        }
        catch (Exception e) when (e is CryptographicException or FormatException or JsonException) { throw Error("external_context_receipt_invalid"); }
    }
    public async Task<ExternalContextFreshness> Check(Guid actor, Guid company, ExternalContextSnapshot snapshot, CancellationToken ct)
    {
        var result = new List<ExternalContextStatus>();
        foreach (var source in snapshot.Sources)
        {
            var state = "Unavailable";
            try
            {
                var current = await Adapter(source.Reference.Provider).Read(actor, company, source.Reference, ct);
                var sameContent = source.ContentHash is not null && current.ContentHash is not null
                    ? source.ContentHash == current.ContentHash : current.Revision == source.Revision;
                state = sameContent ? "Current" : "Changed";
            }
            catch (ExternalContextProviderException e) { state = e.State; }
            catch (ArgumentException) { state = "Unavailable"; }
            catch (Exception e) when (e is HttpRequestException or JsonException or FormatException or CryptographicException || e is OperationCanceledException && !ct.IsCancellationRequested) { state = "Unavailable"; }
            result.Add(new(source.Reference, state));
        }
        return new(clock.GetUtcNow(), result.ToArray());
    }
    public async Task<ExternalContextFreshness> CheckOwn(Guid actor, Guid company, Guid project, Guid repository, ExternalContextSnapshot snapshot, CancellationToken ct)
    {
        await organizations.Repository(actor, company, project, repository, ct);
        Verify(snapshot, actor, company, project, repository);
        return await Check(actor, company, snapshot, ct);
    }
}

public static class ExternalContextEndpoints
{
    public static IServiceCollection AddExternalContext(this IServiceCollection services) => services.AddScoped<ExternalContextService>();
    public static void MapExternalContext(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/agent/work/organizations/{company:guid}/projects/{project:guid}/repositories/{repository:guid}/context")
            .RequireAuthorization(AgentOAuth.WorkModelPolicy).WithMetadata(new AgentBearerEndpoint(), new WorkAccountEndpoint()).WithTags("External context");
        g.MapGet("/issues", async (Guid company, Guid project, Guid repository, bool mine, int page, HttpContext c, IOrganizationService org, Sensei.Host.GitLab.GitLabService gitlab, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            var owner = c.OwnerId();
            var repo = await org.Repository(owner, company, project, repository, ct);
            var rows = await gitlab.IssueChoices(owner, company, repository, repo.Remote, mine, page, ct);
            await org.Repository(owner, company, project, repository, ct);
            return Results.Ok(rows);
        }).WithName("ListSelectedRepositoryIssues");
        g.MapGet("/providers", async (Guid company, Guid project, Guid repository, HttpContext c, ExternalContextService s, CancellationToken ct) =>
        { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(await s.Providers(c.OwnerId(), company, project, repository, ct)); }).WithName("ListExternalContextProviders");
        g.MapPost("/resolve/{provider}", async (Guid company, Guid project, Guid repository, string provider, ExternalContextResolve input, HttpContext c, ExternalContextService s, CancellationToken ct) =>
        {
            c.Response.Headers.CacheControl = "no-store";
            try { return Results.Ok(await s.Resolve(c.OwnerId(), company, project, repository, provider, input, ct)); }
            catch (ArgumentException e) when (e.Message is "invalid_external_context_url" or "unsupported_external_context_url" or "external_context_instance_mismatch" or "invalid_external_resource")
            { throw new ApiContractException("external_context_invalid_locator", 409, "Unsupported source URL", "Use a supported URL from the selected GitLab instance."); }
        }).WithName("ResolveExternalContext");
        g.MapPost("/capture", async (Guid company, Guid project, Guid repository, ExternalContextCapture input, HttpContext c, ExternalContextService s, CancellationToken ct) =>
        { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(await s.Capture(c.OwnerId(), company, project, repository, input, ct)); }).WithName("CaptureExternalContext");
        g.MapPost("/check", async (Guid company, Guid project, Guid repository, ExternalContextSnapshot input, HttpContext c, ExternalContextService s, CancellationToken ct) =>
        { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(await s.CheckOwn(c.OwnerId(), company, project, repository, input, ct)); }).WithName("CheckExternalContext");
    }
}
