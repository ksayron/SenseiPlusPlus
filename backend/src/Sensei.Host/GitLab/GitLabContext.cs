using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Sensei.Client.Contracts;
using Sensei.Host.ExternalContext;

namespace Sensei.Host.GitLab;

public sealed partial class GitLabService
{
    public async Task<ExternalContextProvider[]> Instances(Guid owner, Guid company, CancellationToken ct, bool enabledOnly = false)
    {
        await Work(owner, company, ct);
        return (await db.Set<GitLabConfiguration>().AsNoTracking().Where(x => x.OrganizationId == company && (!enabledOnly || x.Enabled)).OrderBy(x => x.Instance).ToArrayAsync(ct))
            .Select(x => new ExternalContextProvider("gitlab", x.InstanceId, x.Instance, GitLabContextProvider.Kinds)).ToArray();
    }
    public async Task<GitLabIssueChoice[]> IssueChoices(Guid owner, Guid company, Guid repository, string remote, bool mine, int page, CancellationToken ct)
    {
        if (page is < 1 or > 1000) throw new ArgumentException("invalid_issue_page");
        var pins = await db.Set<GitLabRepositoryIdentity>().AsNoTracking().Where(p => p.OrganizationId == company && p.RepositoryId == repository).Take(2).ToArrayAsync(ct);
        if (pins.Length != 1) return [];
        var pin = pins[0];
        try
        {
            return await WithToken(owner, company, pin.InstanceId, async (client, token) =>
            {
                var path = GitLabApi.RepositoryPath(remote, client.Instance);
                if (path is null) return Array.Empty<GitLabIssueChoice>();
                var prefix = "/api/v4/projects/" + pin.ProviderProjectId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                using var project = await client.Get(prefix, token, ct);
                var metadata = project.RootElement;
                if (metadata.GetProperty("id").GetInt64() != pin.ProviderProjectId || !string.Equals(metadata.GetProperty("path_with_namespace").GetString(), path, StringComparison.Ordinal))
                    return Array.Empty<GitLabIssueChoice>();
                var scope = mine ? "assigned_to_me" : "all";
                using var issues = await client.Get($"{prefix}/issues?state=opened&scope={scope}&order_by=updated_at&sort=desc&per_page=25&page={page}", token, ct);
                return issues.RootElement.EnumerateArray().Take(25).Where(i => i.GetProperty("project_id").GetInt64() == pin.ProviderProjectId &&
                    i.GetProperty("iid").GetInt64() > 0 && i.GetProperty("state").GetString()=="opened").Select(i =>
                {
                    var iid = i.GetProperty("iid").GetInt64();
                    var title = i.GetProperty("title").GetString() ?? "";
                    return new GitLabIssueChoice(iid, title[..Math.Min(title.Length, 400)], client.Instance + "/" + path + "/-/issues/" + iid, pin.InstanceId);
                }).ToArray();
            }, ct);
        }
        catch (GitLabRemoteException e)
        {
            var code = e.Code == "permission_denied" ? "denied" : e.Code is "connection_required" or "reconnect_required" or "configuration_required" ? "connectionrequired" : "unavailable";
            throw new Sensei.BuildingBlocks.Api.ApiContractException("external_context_" + code, 409, "Issue list unavailable", code);
        }
    }
    internal async Task<T> WithToken<T>(Guid owner, Guid company, Guid instance, Func<GitLabApi, string, Task<T>> action, CancellationToken ct)
    {
        // Commit rotated tokens before a later resource denial or caller transaction can roll them back.
        var prepared = await Run(company, async () =>
        {
            await Work(owner, company, ct);
            var settings = await db.Set<GitLabConfiguration>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instance && x.Enabled, ct)
                ?? throw new GitLabRemoteException("configuration_required");
            var connection = await db.Set<GitLabConnection>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.InstanceId == instance && x.OwnerId == owner, ct);
            if (connection is null || connection.State != "Connected" || connection.Instance != settings.Instance || connection.ProviderUserId is null)
                throw new GitLabRemoteException("connection_required");
            api.Instance = settings.Instance;
            try
            {
                var tokens = Tokens(connection);
                if (tokens.ExpiresAt <= Now.AddSeconds(30))
                {
                    tokens = await api.Token(settings.ClientId, Protector(company, Guid.Empty, "client", instance).Unprotect(settings.ProtectedSecret),
                        new() { ["grant_type"] = "refresh_token", ["refresh_token"] = tokens.RefreshToken }, ct);
                    connection.ProtectedTokens = Protector(company, owner, "tokens", instance).Protect(JsonSerializer.Serialize(tokens));
                    connection.TokenExpiresAt = tokens.ExpiresAt;
                }
                return (AccessToken: (string?)tokens.AccessToken, connection.Version, ConfigurationVersion: settings.Version, Error: (string?)null);
            }
            catch (GitLabRemoteException e) when (e.CredentialsInvalid)
            {
                Disable(connection, e.Code);
                return (AccessToken: (string?)null, connection.Version, ConfigurationVersion: settings.Version, Error: (string?)e.Code);
            }
            catch (CryptographicException)
            {
                Disable(connection, "reconnect_required");
                return (AccessToken: (string?)null, connection.Version, ConfigurationVersion: settings.Version, Error: (string?)"reconnect_required");
            }
        }, ct);
        if (prepared.Error is not null) throw new GitLabRemoteException(prepared.Error, true);
        try
        {
            var result = await action(api, prepared.AccessToken!);
            await Run(company, async () =>
            {
                await Work(owner, company, ct);
                var active = await db.Set<GitLabConnection>().AsNoTracking().AnyAsync(x => x.OrganizationId == company && x.OwnerId == owner && x.InstanceId == instance && x.State == "Connected" && x.Version == prepared.Version, ct);
                var configured = await db.Set<GitLabConfiguration>().AsNoTracking().AnyAsync(x => x.OrganizationId == company && x.InstanceId == instance && x.Enabled && x.Version == prepared.ConfigurationVersion, ct);
                if (!active || !configured) throw new GitLabRemoteException("connection_required");
                return true;
            }, ct);
            return result;
        }
        catch (GitLabRemoteException e) when (e.CredentialsInvalid)
        {
            await Run(company, async () =>
            {
                var row = await db.Set<GitLabConnection>().SingleOrDefaultAsync(x => x.OrganizationId == company && x.OwnerId == owner && x.InstanceId == instance, ct);
                if (row is not null && row.Version == prepared.Version) Disable(row, e.Code);
                return true;
            }, ct);
            throw;
        }
    }

}

public sealed class GitLabContextProvider(IServiceScopeFactory scopes, TimeProvider clock) : IExternalContextProvider
{
    public static readonly string[] Kinds = ["issue", "merge_request", "discussion", "wiki", "document"];
    public string Provider => "gitlab";
    public bool IsRepositoryLocator(string locator) => Uri.TryCreate(locator, UriKind.Absolute, out var uri) && uri.AbsolutePath.Contains("/-/blob/", StringComparison.Ordinal);
    public bool IsRepositoryResource(ExternalResourceRef reference) => reference.Kind == "document";
    private async Task<T> WithToken<T>(Guid owner, Guid company, Guid instance, Func<GitLabApi, string, Task<T>> action, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        try { return await scope.ServiceProvider.GetRequiredService<GitLabService>().WithToken(owner, company, instance, action, ct); }
        catch (GitLabRemoteException e)
        {
            throw new ExternalContextProviderException(e.Code == "permission_denied" ? "Denied" :
                e.Code is "connection_required" or "reconnect_required" or "configuration_required" ? "ConnectionRequired" : "Unavailable");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or FormatException or CryptographicException or KeyNotFoundException or InvalidOperationException or DecoderFallbackException || e is OperationCanceledException && !ct.IsCancellationRequested)
        { throw new ExternalContextProviderException("Unavailable"); }
    }
    private static string Escape(string value) => Uri.EscapeDataString(value);
    private static string S(JsonElement element, string name) => element.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static string Author(JsonElement e) => e.TryGetProperty("author", out var a) ? S(a, "username") : "";
    private ExternalContextSource Source(ExternalResourceRef reference, string url, string title, string author, string revision, string text)
    {
        if (text.Length == 0) text = title;
        if (text.IndexOf('\0') >= 0) throw new GitLabRemoteException("unsupported_content");
        static int Length(string value, int maximum)
        {
            var count = Math.Min(value.Length, maximum);
            return count < value.Length && count > 0 && char.IsHighSurrogate(value[count - 1]) && char.IsLowSurrogate(value[count]) ? count - 1 : count;
        }
        var textLength = Length(text, ExternalContextContract.MaximumSourceLength);
        var hash = ExternalContextContract.Hash(text);
        var limitations = text.Length > ExternalContextContract.MaximumSourceLength ? new[] { "source_truncated" } : [];
        return new(reference, url, title[..Length(title, 1000)], author, revision + ":" + hash, clock.GetUtcNow(),
            text[..textLength],
            ExternalContextContract.Hash(text[..textLength]), limitations, hash);
    }
    public async Task<ExternalContextProvider[]> Instances(Guid owner, Guid company, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GitLabService>().Instances(owner, company, ct, enabledOnly: true);
    }
    public Task<ExternalContextSource[]> Resolve(Guid owner, Guid company, ExternalContextResolve input, CancellationToken ct) =>
        WithToken(owner, company, input.InstanceId, async (api, token) =>
        {
            if (input.Locator is null || input.Locator.Length > 2000 || !Uri.TryCreate(input.Locator, UriKind.Absolute, out var url))
                throw new ArgumentException("invalid_external_context_url");
            var server = new Uri(api.Instance + "/");
            if (url.Scheme != server.Scheme || url.Authority != server.Authority || url.UserInfo.Length != 0 || url.Query.Length != 0 && !Regex.IsMatch(url.Query, @"\A\?ref_type=(heads|tags)\z") ||
                !url.AbsolutePath.StartsWith(server.AbsolutePath, StringComparison.Ordinal)) throw new ArgumentException("external_context_instance_mismatch");
            var relative = url.AbsolutePath[server.AbsolutePath.Length..];
            var marker = relative.IndexOf("/-/", StringComparison.Ordinal);
            if (marker < 1) throw new ArgumentException("invalid_external_context_url");
            var project = Uri.UnescapeDataString(relative[..marker]);
            var tail = relative[(marker + 3)..]; var slash = tail.IndexOf('/');
            if (slash < 1) throw new ArgumentException("invalid_external_context_url");
            var kind = tail[..slash] switch { "issues" or "work_items" => "issue", "merge_requests" => "merge_request", "wikis" => "wiki", "blob" => "document", _ => throw new ArgumentException("unsupported_external_context_url") };
            var id = Uri.UnescapeDataString(tail[(slash + 1)..]);
            using var metadata = await api.Get("/api/v4/projects/" + Escape(project), token, ct);
            var container = metadata.RootElement.GetProperty("id").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
            var reference = new ExternalResourceRef(Provider, input.InstanceId, container, kind, id);
            ExternalContextSource? root = null;
            if (kind == "document")
            {
                // GitLab refs may contain slashes. Resolve the longest valid ref/file split,
                // then retain that split as an opaque resource identity for later permission checks.
                var segments = tail[(slash + 1)..].Split('/');
                for (var split = Math.Min(segments.Length - 1, 12); split >= 1; split--)
                {
                    var fileRef = Uri.UnescapeDataString(string.Join('/', segments[..split]));
                    var filePath = Uri.UnescapeDataString(string.Join('/', segments[split..]));
                    var candidate = reference with { ResourceId = fileRef + "\n" + filePath };
                    try { root = await Read(api, token, candidate, ct); break; }
                    catch (GitLabRemoteException e) when (e.Code == "permission_denied") { }
                }
                if (root is null) throw new GitLabRemoteException("permission_denied");
            }
            else root = await Read(api, token, reference, ct);
            var result = new List<ExternalContextSource> { root };
            if (kind is "issue" or "merge_request")
            {
                var collection = kind == "issue" ? "issues" : "merge_requests";
                // Bounded discovery. Every note retains its own author and independently checked reference.
                using var notes = await api.Get($"/api/v4/projects/{container}/{collection}/{Escape(id)}/discussions?per_page=20&page=1", token, ct);
                foreach (var thread in notes.RootElement.EnumerateArray())
                    foreach (var note in thread.GetProperty("notes").EnumerateArray())
                    {
                        if (note.TryGetProperty("system", out var system) && system.ValueKind == JsonValueKind.True) continue;
                        if (result.Count >= ExternalContextContract.MaximumSources) break;
                        var noteId = note.GetProperty("id").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var noteRef = reference with { Kind = "discussion", ResourceId = collection + "/" + id + "/" + noteId };
                        result.Add(Source(noteRef, root.Url + "#note_" + noteId, root.Title, Author(note), S(note, "updated_at"), S(note, "body")));
                    }
                // Discovery is intentionally bounded and never claims all discussion was included.
                result[0] = root with { Limitations = [.. root.Limitations, "discussion_selection_bounded"] };
            }
            return result.ToArray();
        }, ct);
    public Task<ExternalContextSource> Read(Guid owner, Guid company, ExternalResourceRef reference, CancellationToken ct) =>
        WithToken(owner, company, reference.InstanceId, (api, token) => Read(api, token, reference, ct), ct);
    private async Task<ExternalContextSource> Read(GitLabApi api, string token, ExternalResourceRef r, CancellationToken ct)
    {
        if (r.Provider != Provider || !Kinds.Contains(r.Kind) || !Regex.IsMatch(r.ContainerId, @"\A[1-9][0-9]{0,18}\z") ||
            string.IsNullOrWhiteSpace(r.ResourceId) || r.ResourceId.Length > 1000) throw new ArgumentException("invalid_external_resource");
        var prefix = "/api/v4/projects/" + r.ContainerId;
        using var project = await api.Get(prefix, token, ct);
        var projectUrl = S(project.RootElement, "web_url");
        // Use only provider metadata under the configured instance; never fetch returned URLs.
        if (!Uri.TryCreate(projectUrl, UriKind.Absolute, out var canonical) || !projectUrl.StartsWith(api.Instance + "/", StringComparison.Ordinal) || canonical.UserInfo.Length > 0)
            throw new GitLabRemoteException("provider_response_invalid");
        if (r.Kind is "issue" or "merge_request")
        {
            if (!Regex.IsMatch(r.ResourceId, @"\A[1-9][0-9]{0,18}\z")) throw new ArgumentException("invalid_external_resource");
            var collection = r.Kind == "issue" ? "issues" : "merge_requests";
            using var doc = await api.Get(prefix + "/" + collection + "/" + r.ResourceId, token, ct); var e = doc.RootElement;
            var source = Source(r, projectUrl + "/-/" + collection + "/" + r.ResourceId, S(e, "title"), Author(e), S(e, "updated_at"), S(e, "title") + "\n\n" + S(e, "description"));
            return source with { Limitations = [.. source.Limitations, "only_selected_supporting_sources"] };
        }
        if (r.Kind == "discussion")
        {
            var parts = r.ResourceId.Split('/');
            if (parts.Length != 3 || parts[0] is not ("issues" or "merge_requests") || parts.Skip(1).Any(p => !Regex.IsMatch(p, @"\A[1-9][0-9]{0,18}\z")))
                throw new ArgumentException("invalid_external_resource");
            // Read the parent as well: confidential task access cannot be inferred from repository access.
            using var parent = await api.Get(prefix + "/" + parts[0] + "/" + parts[1], token, ct);
            using var note = await api.Get(prefix + "/" + parts[0] + "/" + parts[1] + "/notes/" + parts[2], token, ct);
            return Source(r, projectUrl + "/-/" + parts[0] + "/" + parts[1] + "#note_" + parts[2], S(parent.RootElement, "title"), Author(note.RootElement), S(note.RootElement, "updated_at"), S(note.RootElement, "body"));
        }
        if (r.Kind == "wiki")
        {
            using var wiki = await api.Get(prefix + "/wikis/" + Escape(r.ResourceId), token, ct);
            return Source(r, projectUrl + "/-/wikis/" + string.Join('/', r.ResourceId.Split('/').Select(Escape)), S(wiki.RootElement, "title"), "", "content", S(wiki.RootElement, "content"));
        }
        var separator = r.ResourceId.IndexOf('\n');
        if (separator < 1 || r.ResourceId.LastIndexOf('\n') != separator) throw new ArgumentException("document_ref_and_path_required");
        var revision = r.ResourceId[..separator]; var path = r.ResourceId[(separator + 1)..];
        if (path.Split('/').Any(x => x is "" or "." or "..")) throw new ArgumentException("invalid_external_resource");
        using var file = await api.Get(prefix + "/repository/files/" + Escape(path) + "?ref=" + Escape(revision), token, ct);
        if (S(file.RootElement, "encoding") != "base64") throw new GitLabRemoteException("unsupported_content");
        var text = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(S(file.RootElement, "content")));
        return Source(r, projectUrl + "/-/blob/" + Escape(revision) + "/" + string.Join('/', path.Split('/').Select(Escape)), path, "", S(file.RootElement, "commit_id"), text) with { RepositoryContent = true };
    }
}
