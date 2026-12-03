using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Sensei.Mobile.Core.Contracts;

namespace Sensei.Mobile.Core;

public sealed class ApiException(HttpStatusCode status, string code, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
    public string Code { get; } = code;
    public bool IsConflict => Status is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict;
}
public sealed class Page<T>
{
    public T[] Items { get; set; } = [];
    public string? NextCursor { get; set; }
}

public sealed class LearningApi(HttpClient http, SessionManager session)
{
    public Guid Owner => session.Current?.OwnerId ?? throw new SignInRequiredException();
    public async Task<T> Send<T>(Guid owner, string path, HttpMethod? method = null, string? json = null, string? version = null, CancellationToken ct = default)
    {
        var token = await session.AccessToken(owner, ct);
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, "api/v1/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-Expected-Owner", owner.ToString());
        if (version is not null) request.Headers.IfMatch.Add(new EntityTagHeaderValue('"' + version + '"'));
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) { session.Expired(); throw new SignInRequiredException(); }
        if (!response.IsSuccessStatusCode)
        {
            var code = "request_failed"; var title = $"Request failed ({(int)response.StatusCode}). Retry when connected.";
            try
            {
                var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                if (problem.TryGetProperty("code", out var c)) code = c.GetString() ?? code;
                if (problem.TryGetProperty("title", out var t)) title = t.GetString() ?? title;
            }
            catch (JsonException) { }
            throw new ApiException(response.StatusCode, code, title);
        }
        return await response.Content.ReadFromJsonAsync<T>(MobileJson.Options, ct) ?? throw new InvalidDataException("The server returned an empty response.");
    }

    public Task<T> Get<T>(string path, CancellationToken ct = default) => Send<T>(Owner, path, ct: ct);
    public Task<T> Post<T>(string path, object body, CancellationToken ct = default) => Send<T>(Owner, path, HttpMethod.Post, JsonSerializer.Serialize(body, MobileJson.Options), ct: ct);
    public async Task<T[]> List<T>(string path, CancellationToken ct = default)
    {
        var owner = Owner;
        var items = new List<T>();
        string? cursor = null;
        do
        {
            var page = await Send<Page<T>>(owner, path + (path.Contains('?') ? "&" : "?") + "limit=100" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)), ct: ct);
            items.AddRange(page.Items); cursor = page.NextCursor;
        } while (cursor is not null);
        return items.ToArray();
    }
}
