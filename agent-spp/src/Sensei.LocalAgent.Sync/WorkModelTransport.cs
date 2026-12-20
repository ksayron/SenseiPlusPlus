using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;

namespace Sensei.LocalAgent.Sync;

public sealed class WorkModelException(string code, bool unknown = false, int? retryAfterSeconds = null) : Exception(code)
{
    public string Code { get; } = code;
    public bool Unknown { get; } = unknown;
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}

public sealed class WorkModelTransport(HttpMessageHandler? handler = null)
{
    internal static readonly JsonSerializerOptions ContextJson = new(CodeQuizContract.Json) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private HttpClient Client() => handler is null ? new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) : new(handler, disposeHandler: false);
    private static string Path(Connection c, Guid project, Guid repository) => $"api/v1/agent/work/organizations/{c.OrganizationId}/projects/{project}/repositories/{repository}";
    private async Task<T> Backend<T>(Connection c, string path, object? body, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct); deadline.CancelAfter(TimeSpan.FromSeconds(30)); ct = deadline.Token;
        using var client = Client(); client.BaseAddress = AgentConnection.Server(c.Issuer, c.AllowInsecureLoopback); client.Timeout = TimeSpan.FromSeconds(30);
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", c.AccessToken);
        if (body is not null) request.Content = JsonContent.Create(body, options: CodeQuizContract.Json);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new WorkModelException("work_model_access_rate_limited", retryAfterSeconds: 60);
            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.ServiceUnavailable)
            {
                var bytes = await Bounded(response, ct);
                try
                {
                    using var error = JsonDocument.Parse(bytes);
                    if (error.RootElement.ValueKind == JsonValueKind.Object && error.RootElement.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
                    {
                        if (code.GetString() is { } contextCode && contextCode.StartsWith("external_context_", StringComparison.Ordinal) && contextCode.Length < 100) throw new AgentException(contextCode);
                        if (response.StatusCode == HttpStatusCode.Conflict && code.GetString() == "model_recipient_changed") throw new WorkModelException("work_model_recipient_changed");
                        if (response.StatusCode == HttpStatusCode.Conflict && code.GetString() is "model_connection_unavailable" or "model_connection_disabled"
                            || response.StatusCode == HttpStatusCode.ServiceUnavailable && code.GetString() == "model_key_unavailable")
                            throw new WorkModelException("work_model_connection_disabled_or_key_unavailable");
                    }
                }
                catch (JsonException) { /* Unrecognized error bodies use the safe status fallback below. */ }
            }
            throw new WorkModelException(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound ? "work_access_denied_sign_in_or_check_assignments" : "work_model_access_unavailable");
        }
        return JsonSerializer.Deserialize<T>(await Bounded(response, ct, path.Contains("/context/", StringComparison.Ordinal) ? 4 * 1024 * 1024 : 256 * 1024), CodeQuizContract.Json) ?? throw new WorkModelException("work_model_invalid_access_response");
    }
    public Task<WorkModelMetadata> Metadata(Connection c, Guid project, Guid repository, CancellationToken ct) => Backend<WorkModelMetadata>(c, Path(c, project, repository) + "/model-connection", null, ct);
    public Task<WorkRepositoryChoice[]> Repositories(Connection c, CancellationToken ct) => Backend<WorkRepositoryChoice[]>(c, "api/v1/agent/work/repositories", null, ct);
    public Task<WorkQuizContext> QuizContext(Connection c, Guid project, Guid repository, CancellationToken ct) => Backend<WorkQuizContext>(c, Path(c, project, repository) + "/quiz-context", null, ct);
    public Task<WorkModelCredential> Issue(Connection c, Guid project, Guid repository, WorkModelRequest request, CancellationToken ct) => Backend<WorkModelCredential>(c, Path(c, project, repository) + "/model-credential", request, ct);

    public Task<WorkCliGrant> GrantCli(Connection c, Guid project, Guid repository, WorkModelRequest request, CancellationToken ct) =>
        Backend<WorkCliGrant>(c, Path(c, project, repository) + "/codex-cli-grant", request, ct);

    public Task<GitLabIssueChoice[]> IssueChoices(Connection c, Guid project, Guid repository, bool mine, int page, CancellationToken ct) => Backend<GitLabIssueChoice[]>(c, Path(c, project, repository) + $"/context/issues?mine={(mine ? "true" : "false")}&page={page}", null, ct);
    public Task<ExternalContextProvider[]> ContextProviders(Connection c, Guid project, Guid repository, CancellationToken ct) => Backend<ExternalContextProvider[]>(c, Path(c, project, repository) + "/context/providers", null, ct);
    public Task<ExternalContextSource[]> ResolveContext(Connection c, Guid project, Guid repository, string provider, ExternalContextResolve input, CancellationToken ct) => Backend<ExternalContextSource[]>(c, Path(c, project, repository) + "/context/resolve/" + Uri.EscapeDataString(provider), input, ct);
    public Task<ExternalContextSnapshot> CaptureContext(Connection c, Guid project, Guid repository, ExternalContextCapture input, CancellationToken ct) => Backend<ExternalContextSnapshot>(c, Path(c, project, repository) + "/context/capture", input, ct);
    public Task<ExternalContextFreshness> CheckContext(Connection c, ExternalContextSnapshot input, CancellationToken ct) => Backend<ExternalContextFreshness>(c, Path(c, input.ProjectId, input.RepositoryId) + "/context/check", input, ct);

    public async Task<string> Complete(WorkModelCredential credential, string instruction, string text, CancellationToken ct, int maxTokens = 256, bool externalContext = false)
    {
        var callerToken = ct; using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct); deadline.CancelAfter(TimeSpan.FromSeconds(120)); ct = deadline.Token;
        if (!Uri.TryCreate(credential.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new WorkModelException("work_model_invalid_destination");
        if (credential.DispatchBefore <= DateTimeOffset.UtcNow || string.IsNullOrEmpty(credential.ApiKey)) throw new WorkModelException("work_model_credential_expired_reauthorize");
        if (maxTokens is < 1 or > 7000) throw new WorkModelException("work_model_request_too_large");
        var body = JsonSerializer.SerializeToUtf8Bytes(new { model = credential.Model, messages = new[] { new { role = "system", content = instruction }, new { role = "user", content = text } }, stream = false, max_tokens = maxTokens }, externalContext ? ContextJson : null);
        if (body.Length > (externalContext ? 1024 * 1024 : 256 * 1024)) throw new WorkModelException("work_model_request_too_large");
        using var client = Client(); client.Timeout = TimeSpan.FromSeconds(120);
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential.ApiKey);
        request.Content = new ByteArrayContent(body); request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                var seconds = response.Headers.RetryAfter?.Delta?.TotalSeconds ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow)?.TotalSeconds ?? 60;
                throw new WorkModelException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "work_model_key_rejected_contact_manager",
                    HttpStatusCode.PaymentRequired => "work_model_quota_unavailable_contact_manager",
                    HttpStatusCode.TooManyRequests => "work_model_rate_limited",
                    _ => "work_model_unavailable"
                }, retryAfterSeconds: response.StatusCode == HttpStatusCode.TooManyRequests ? (int)Math.Clamp(seconds, 1, 3600) : null);
            }
            var bytes = await Bounded(response, ct);
            if (System.Text.Encoding.UTF8.GetString(bytes).Contains(credential.ApiKey, StringComparison.Ordinal)) throw new WorkModelException("work_model_credential_echo_rejected");
            using var document = JsonDocument.Parse(bytes);
            var choice = document.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finish) && finish.GetString() is not (null or "stop")) throw new WorkModelException("work_model_output_incomplete");
            var output = choice.GetProperty("message").GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(output)) throw new WorkModelException("work_model_empty_output");
            if (output.Contains(credential.ApiKey, StringComparison.Ordinal)) throw new WorkModelException("work_model_credential_echo_rejected");
            return output;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        { throw new WorkModelException("work_model_invalid_output"); }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        { throw new WorkModelException("work_model_response_timeout", unknown: true); }
        catch (HttpRequestException ex) when (ex.GetBaseException() is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.ConnectionRefused })
        { throw new WorkModelException("work_model_connection_refused"); }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        { throw new WorkModelException("work_model_outcome_unknown_explicit_retry_required", unknown: true); }
    }
    private static async Task<byte[]> Bounded(HttpResponseMessage response, CancellationToken ct, int maximum = 256 * 1024)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct); using var buffer = new MemoryStream();
        var bytes = new byte[8192]; int count;
        while ((count = await stream.ReadAsync(bytes, ct)) != 0)
        { if (buffer.Length + count > maximum) throw new WorkModelException("work_model_response_too_large"); buffer.Write(bytes, 0, count); }
        return buffer.ToArray();
    }
}
