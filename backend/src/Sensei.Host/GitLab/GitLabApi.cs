using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace Sensei.Host.GitLab;

public sealed record GitLabTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);
public sealed record GitLabIdentity(long Id, string Username, bool Active, string[] ConfirmedEmails);
public sealed record GitLabCapability(long ProjectId, bool Member, bool DownloadCode, bool Active, long UserId);
public sealed class GitLabRemoteException(string code, bool credentialsInvalid = false) : Exception(code)
{
    public string Code { get; } = code;
    public bool CredentialsInvalid { get; } = credentialsInvalid;
}

// All credential-bearing requests have a fixed trusted origin. No remote URL is fetched.
public sealed partial class GitLabApi(HttpClient http, TimeProvider clock)
{
    public const string Origin = "https://gitlab.com";
    public string Instance { get; set; } = Origin;
    public string Authorize(string clientId, string callback, string state, string challenge) => QueryHelpers.AddQueryString(Instance + "/oauth/authorize",
        new Dictionary<string, string?> { ["client_id"] = clientId, ["redirect_uri"] = callback, ["response_type"] = "code", ["scope"] = "read_api",
            ["state"] = state, ["code_challenge"] = challenge, ["code_challenge_method"] = "S256" });

    public async Task<GitLabTokens> Token(string clientId, string secret, Dictionary<string, string> fields, CancellationToken ct)
    {
        fields["client_id"] = clientId; fields["client_secret"] = secret;
        using var request = new HttpRequestMessage(HttpMethod.Post, Instance + "/oauth/token") { Content = new FormUrlEncodedContent(fields) };
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            throw new GitLabRemoteException("reconnect_required", true);
        if (!response.IsSuccessStatusCode) throw new GitLabRemoteException("provider_unavailable");
        using var document = await Json(response, ct); var root = document.RootElement;
        var access = root.GetProperty("access_token").GetString(); var refresh = root.GetProperty("refresh_token").GetString();
        var scopes = root.GetProperty("scope").GetString()?.Split(' ');
        if (string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(refresh) || scopes?.Contains("read_api") != true ||
            !string.Equals(root.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new GitLabRemoteException("scope_missing", true);
        var lifetime = root.GetProperty("expires_in").GetInt32();
        if (lifetime <= 0 || lifetime > 86400) throw new GitLabRemoteException("provider_response_invalid");
        return new(access, refresh, clock.GetUtcNow().AddSeconds(lifetime));
    }
    public async Task<JsonDocument> Get(string path, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Instance + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new GitLabRemoteException("reconnect_required", true);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) throw new GitLabRemoteException("permission_denied");
        if (!response.IsSuccessStatusCode) throw new GitLabRemoteException("provider_unavailable");
        return await Json(response, ct);
    }
    private static async Task<JsonDocument> Json(HttpResponseMessage response, CancellationToken ct) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));

    public async Task<GitLabIdentity> Identity(string token, CancellationToken ct)
    {
        using var user = await Get("/api/v4/user", token, ct); var root = user.RootElement;
        var id = root.GetProperty("id").GetInt64();
        if (id <= 0) throw new GitLabRemoteException("provider_response_invalid");
        var emails = new List<string>();
        // Bounded pagination: a missing match is pending review, never an inferred verified email.
        for (var page = 1; page <= 10; page++)
        {
            using var result = await Get($"/api/v4/user/emails?per_page=100&page={page}", token, ct);
            var items = result.RootElement.EnumerateArray().ToArray();
            foreach (var item in items)
                if (item.TryGetProperty("confirmed_at", out var confirmed) && confirmed.ValueKind == JsonValueKind.String &&
                    DateTimeOffset.TryParse(confirmed.GetString(), out _)) emails.Add(item.GetProperty("email").GetString()!);
            if (items.Length < 100) break;
        }
        return new(id, root.GetProperty("username").GetString() ?? "", root.GetProperty("state").GetString() == "active" &&
            (!root.TryGetProperty("locked", out var locked) || locked.ValueKind == JsonValueKind.False), emails.ToArray());
    }

    public async Task<GitLabCapability> Capability(string token, string path, long userId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Instance + "/api/graphql");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new { query = "query($path: ID!) { currentUser { id active } project(fullPath: $path) { id userPermissions { downloadCode } } }", variables = new { path } });
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new GitLabRemoteException("reconnect_required", true);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound) throw new GitLabRemoteException("permission_denied");
        if (!response.IsSuccessStatusCode) throw new GitLabRemoteException("provider_unavailable");
        using var document = await Json(response, ct); var root = document.RootElement;
        if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            throw new GitLabRemoteException("provider_response_invalid");
        var data = root.GetProperty("data"); var user = data.GetProperty("currentUser"); var project = data.GetProperty("project");
        if (user.ValueKind == JsonValueKind.Null) throw new GitLabRemoteException("reconnect_required", true);
        var currentId = Gid(user.GetProperty("id").GetString(), "User");
        if (currentId != userId || !user.GetProperty("active").GetBoolean()) throw new GitLabRemoteException("identity_inactive", true);
        if (project.ValueKind == JsonValueKind.Null) throw new GitLabRemoteException("permission_denied");
        var projectId = Gid(project.GetProperty("id").GetString(), "Project");
        var download = project.GetProperty("userPermissions").GetProperty("downloadCode").GetBoolean();
        if (!download) return new(projectId, false, false, true, currentId);
        using var member = await Get($"/api/v4/projects/{projectId}/members/all/{userId}", token, ct);
        var membership = member.RootElement;
        var expires = membership.TryGetProperty("expires_at", out var end) && end.ValueKind == JsonValueKind.String ? end.GetString() : null;
        var active = membership.GetProperty("id").GetInt64() == userId && membership.GetProperty("state").GetString() == "active" &&
            (expires is null || DateOnly.Parse(expires) >= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        return new(projectId, active, download, true, currentId);
    }
    private static long Gid(string? value, string type) => value?.StartsWith($"gid://gitlab/{type}/", StringComparison.Ordinal) == true &&
        long.TryParse(value.Split('/')[^1], out var id) && id > 0 ? id : throw new GitLabRemoteException("provider_response_invalid");

    public async Task<bool> Revoke(string clientId, string secret, string token, CancellationToken ct)
    {
        using var response = await http.PostAsync(Instance + "/oauth/revoke", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["client_id"] = clientId, ["client_secret"] = secret, ["token"] = token }), ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> RemoteMatches(long project, string remote, string token, CancellationToken ct)
    {
        using var metadata = await Get($"/api/v4/projects/{project}", token, ct);
        var expected = RemoteKey(remote);
        return expected is not null && new[] { "http_url_to_repo", "ssh_url_to_repo" }.Any(field =>
            metadata.RootElement.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String && RemoteKey(value.GetString() ?? "") == expected);
    }
    private static string? RemoteKey(string value)
    {
        if (value.StartsWith("git@", StringComparison.Ordinal) && !value.Contains("://", StringComparison.Ordinal))
        {
            var separator = value.IndexOf(':');
            if (separator < 5) return null;
            value = "ssh://" + value[..separator] + "/" + value[(separator + 1)..];
        }
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Query.Length > 0 || uri.Fragment.Length > 0 ||
            uri.Scheme is not ("ssh" or "https") || uri.Scheme == "ssh" && uri.UserInfo != "git" || uri.Scheme == "https" && uri.UserInfo.Length > 0) return null;
        var path = uri.AbsolutePath.Trim('/');
        if (path.EndsWith(".git", StringComparison.Ordinal)) path = path[..^4];
        return $"{uri.Scheme}://{uri.Host.ToLowerInvariant()}:{(uri.Scheme == "ssh" && uri.Port < 0 ? 22 : uri.Port)}/{path}";
    }

    public static string NormalizeInstance(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || value.Length > 256 ||
            uri.AbsolutePath.Split('/').Any(x => x is "." or "..") || value.Contains('%') || value.Contains('\\'))
            throw new ArgumentException("invalid_gitlab_instance");
        return uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant() + uri.AbsolutePath.TrimEnd('/');
    }
    public static string? RepositoryPath(string remote, string instance = Origin)
    {
        var server = new Uri(instance); string path;
        var scp = "git@" + server.Host + ":";
        if (remote.StartsWith(scp, StringComparison.OrdinalIgnoreCase)) path = remote[scp.Length..];
        else if (Uri.TryCreate(remote, UriKind.Absolute, out var uri) && uri.Host.Equals(server.Host, StringComparison.OrdinalIgnoreCase) &&
            (uri.Scheme == "https" && uri.Port == server.Port && uri.UserInfo.Length == 0 || uri.Scheme == "ssh" && uri.UserInfo == "git") &&
            uri.Query.Length == 0 && uri.Fragment.Length == 0)
        {
            path = uri.AbsolutePath.TrimStart('/');
            var prefix = server.AbsolutePath.Trim('/');
            if (uri.Scheme == "https" && prefix.Length > 0)
            {
                if (!path.StartsWith(prefix + "/", StringComparison.Ordinal)) return null;
                path = path[(prefix.Length + 1)..];
            }
        }
        else return null;
        if (path.EndsWith(".git", StringComparison.Ordinal)) path = path[..^4];
        var parts = path.Split('/');
        return parts.Length >= 2 && parts.All(x => x is not ("" or "." or "..") && Regex.IsMatch(x, @"\A[A-Za-z0-9_.-]+\z")) ? path : null;
    }
}
