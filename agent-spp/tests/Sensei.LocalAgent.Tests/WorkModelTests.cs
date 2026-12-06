using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed class WorkModelTests
{
    private const string Key = "sensitive-company-fixture-key";
    private sealed class SpyProtector : IContentProtector
    {
        public readonly List<string> Writes = [];
        public byte[] Protect(byte[] plaintext) { Writes.Add(Encoding.UTF8.GetString(plaintext)); return plaintext.ToArray(); }
        public byte[] Unprotect(byte[] ciphertext) => ciphertext.ToArray();
    }
    private sealed class Auth : IAgentTransport
    {
        public Task<Connection> Login(string s, bool i, CancellationToken ct) => throw new NotSupportedException();
        public Task<Connection> Refresh(Connection c, CancellationToken ct) => Task.FromResult(c with { AccessExpiresAt = DateTimeOffset.UtcNow.AddHours(1) });
        public Task Logout(Connection c, CancellationToken ct) => Task.CompletedTask;
        public Task<AgentConcept[]> Concepts(Connection c, CancellationToken ct) => throw new NotSupportedException();
    }
    private sealed class Network(Connection c, Guid project, Guid repository) : HttpMessageHandler
    {
        public int Issues, Models, Revision = 1;
        public string CurrentKey = Key;
        public bool Denied, Unknown, Echo, Huge, Redirect, Incomplete, Expired, WrongBinding;
        public HttpStatusCode? ProviderFailure;
        public HttpStatusCode? BackendFailure;
        public string BackendCode = "";
        public TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Wait;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.Host == "sensei.test")
            {
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme); Assert.Equal(c.AccessToken, request.Headers.Authorization?.Parameter);
                if (BackendFailure is { } status) return new(status) { Content = JsonContent.Create(new { code = BackendCode, detail = CurrentKey }) };
                if (Denied) return new(HttpStatusCode.Forbidden);
                if (request.Method == HttpMethod.Get) return Json(new WorkModelMetadata(c.OrganizationId!.Value, project, repository, "https://model.test/chat", "fixture", Revision, true));
                Issues++;
                var body = await request.Content!.ReadFromJsonAsync<WorkModelRequest>(ct);
                if (body!.ExpectedRecipientRevision != Revision) return new(HttpStatusCode.Conflict) { Content = JsonContent.Create(new { code = "model_recipient_changed" }) };
                return Json(new WorkModelCredential { OrganizationId = c.OrganizationId!.Value, ProjectId = project, RepositoryId = WrongBinding ? Guid.NewGuid() : repository,
                    Endpoint = "https://model.test/chat", Model = "fixture", ApiKey = CurrentKey, RecipientRevision = Revision, CredentialRevision = Issues,
                    DispatchBefore = DateTimeOffset.UtcNow.AddSeconds(Expired ? -1 : 30) });
            }
            Assert.Equal("model.test", request.RequestUri.Host); Models++;
            Assert.Equal(CurrentKey, request.Headers.Authorization?.Parameter);
            var text = await request.Content!.ReadAsStringAsync(ct); Assert.DoesNotContain(CurrentKey, text); Assert.DoesNotContain(c.AccessToken, text);
            Assert.Contains("synthetic connectivity probe", text); Assert.Contains("SENSEI_WORK_MODEL_PROBE", text);
            Started.TrySetResult();
            if (Wait) await Task.Delay(Timeout.Infinite, ct);
            if (Unknown) throw new HttpRequestException("Private provider detail " + CurrentKey);
            if (ProviderFailure is { } failure) { var r = new HttpResponseMessage(failure); if (failure == HttpStatusCode.TooManyRequests) r.Headers.RetryAfter = new(TimeSpan.FromSeconds(20)); return r; }
            if (Redirect) return new(HttpStatusCode.TemporaryRedirect) { Headers = { Location = new("https://other.test/") } };
            if (Huge) return new(HttpStatusCode.OK) { Content = new StringContent(new string('x', 270_000)) };
            // Escaped secret must also be rejected after decoding, before persistence/output.
            if (Echo) return new(HttpStatusCode.OK) { Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"" + string.Concat(CurrentKey.Select(x => $"\\u{(int)x:x4}")) + "\"}}]}") };
            return Json(new { choices = new[] { new { message = new { content = "SENSEI_WORK_MODEL_OK" }, finish_reason = Incomplete ? "length" : "stop" } } });
        }
        private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }
    private sealed class Harness : IDisposable
    {
        public readonly AgentFixture Fixture = new();
        public readonly SpyProtector Spy = new();
        public readonly FileAgentStore Store;
        public readonly SyncStore Work, Personal;
        public readonly SubmissionService Session;
        public readonly Connection Connection = new("https://sensei.test/", Guid.NewGuid(), "Work user", "access-token-fixture", "refresh-token-fixture", DateTimeOffset.UtcNow.AddHours(1), false, true, Guid.NewGuid());
        public readonly Guid Project = Guid.NewGuid(), Repository = Guid.NewGuid();
        public readonly Network Network;
        public readonly WorkModelProbe Probe;
        public Harness()
        {
            Store = new(Fixture.StateRoot, Spy); Work = new(Store, Fixture.StateRoot, true); Personal = new(Store, Fixture.StateRoot);
            Work.Connection(Connection); Personal.Connection(Connection with { Work = false, OrganizationId = null, OwnerId = Guid.NewGuid() });
            Session = new(Work, new Auth()); Network = new(Connection, Project, Repository); Probe = Restart();
        }
        public WorkModelProbe Restart() => new(Store, Session, new WorkModelTransport(Network));
        public Task<WorkProbeState> Preview() => Probe.Preview(Project, Repository, null, default);
        public void Dispose() { Assert.All(Spy.Writes, x => Assert.DoesNotContain(Key, x)); Fixture.Dispose(); Network.Dispose(); }
    }

    [Fact]
    public async Task Work_and_personal_sessions_are_independent_and_each_pass_gets_a_fresh_key_without_persisting_it()
    {
        using var h = new Harness(); var personal = h.Personal.ReadConnection();
        var p = await h.Preview(); Assert.Equal(0, h.Network.Issues); Assert.Equal(0, h.Network.Models);
        Assert.Equal("Completed", (await h.Probe.Run(p.Id, 1, false, default)).State);
        await h.Restart().Run(p.Id, 1, false, default); Assert.Equal(1, h.Network.Models);
        h.Network.CurrentKey = "rotated-secret-fixture"; var second = await h.Preview(); await h.Probe.Run(second.Id, 1, false, default);
        Assert.Equal(2, h.Network.Issues); Assert.Equal(2, h.Network.Models);
        Assert.All(h.Spy.Writes, x => { Assert.DoesNotContain(h.Network.CurrentKey, x); Assert.DoesNotContain("SENSEI_WORK_MODEL_OK", x); });
        await h.Session.Logout(default); Assert.Null(h.Session.Profile()); Assert.Equal(personal, h.Personal.ReadConnection());
        await Assert.ThrowsAsync<AgentException>(() => h.Probe.Status(p.Id, default));
    }
    [Theory]
    [InlineData(409, "model_connection_unavailable", "work_model_connection_disabled_or_key_unavailable")]
    [InlineData(409, "model_connection_disabled", "work_model_connection_disabled_or_key_unavailable")]
    [InlineData(503, "model_key_unavailable", "work_model_connection_disabled_or_key_unavailable")]
    [InlineData(409, "model_recipient_changed", "work_model_recipient_changed")]
    [InlineData(409, "unrecognized_private_detail", "work_model_access_unavailable")]
    [InlineData(503, "unrecognized_private_detail", "work_model_access_unavailable")]
    public async Task Missing_company_configuration_has_actionable_safe_error_without_provider_dispatch(int status, string code, string expected)
    {
        using var h = new Harness(); h.Network.BackendFailure = (HttpStatusCode)status; h.Network.BackendCode = code;
        var error = await Assert.ThrowsAsync<WorkModelException>(() => h.Preview());
        Assert.Equal(expected, error.Code); Assert.DoesNotContain(Key, error.ToString()); Assert.Equal(0, h.Network.Models);
    }
    [Fact]
    public async Task Destination_changes_require_new_preview_and_confirmation_and_access_denial_never_dispatches()
    {
        using var h = new Harness(); var p = await h.Preview(); h.Network.Revision = 2;
        Assert.Equal("work_model_recipient_changed", (await Assert.ThrowsAsync<WorkModelException>(() => h.Probe.Run(p.Id, 1, false, default))).Code);
        Assert.Equal(0, h.Network.Models);
        var updated = await h.Probe.Preview(default, default, p.Id, default); Assert.Equal(2, updated.RecipientRevision);
        Assert.Equal("work_model_recipient_confirmation_required", (await Assert.ThrowsAsync<WorkModelException>(() => h.Probe.Run(p.Id, 1, false, default))).Code);
        h.Network.Denied = true; await Assert.ThrowsAsync<WorkModelException>(() => h.Probe.Run(p.Id, 2, false, default)); Assert.Equal(0, h.Network.Models);
        h.Network.Denied = false; await h.Probe.Run(p.Id, 2, false, default); Assert.Equal(1, h.Network.Models);
    }
    [Fact]
    public async Task Uncertain_outcome_survives_restart_and_preview_and_requires_explicit_retry()
    {
        using var h = new Harness(); var p = await h.Preview(); h.Network.Unknown = true;
        var error = await Assert.ThrowsAsync<WorkModelException>(() => h.Probe.Run(p.Id, 1, false, default)); Assert.True(error.Unknown); Assert.DoesNotContain(Key, error.ToString());
        var restarted = h.Restart(); var state = await restarted.Preview(default, default, p.Id, default); Assert.Equal("OutcomeUnknown", state.State);
        await Assert.ThrowsAsync<WorkModelException>(() => restarted.Run(p.Id, 1, false, default)); Assert.Equal(1, h.Network.Models);
        h.Network.Unknown = false; await restarted.Run(p.Id, 1, true, default); Assert.Equal(2, h.Network.Issues); Assert.Equal(2, h.Network.Models);
    }
    [Theory]
    [InlineData("echo", "work_model_credential_echo_rejected")]
    [InlineData("huge", "work_model_response_too_large")]
    [InlineData("redirect", "work_model_unavailable")]
    [InlineData("incomplete", "work_model_output_incomplete")]
    [InlineData("expired", "work_model_credential_expired_reauthorize")]
    [InlineData("binding", "work_model_binding_mismatch")]
    public async Task Invalid_or_unsafe_responses_are_not_saved(string mode, string code)
    {
        using var h = new Harness(); var p = await h.Preview();
        h.Network.Echo = mode == "echo"; h.Network.Huge = mode == "huge"; h.Network.Redirect = mode == "redirect";
        h.Network.Incomplete = mode == "incomplete"; h.Network.Expired = mode == "expired"; h.Network.WrongBinding = mode == "binding";
        Assert.Equal(code, (await Assert.ThrowsAsync<WorkModelException>(() => h.Probe.Run(p.Id, 1, false, default))).Code);
        Assert.Equal("Paused", h.Probe.Read(p.Id).State); Assert.All(h.Spy.Writes, x => Assert.DoesNotContain(Key, x));
        if (mode is "expired" or "binding") Assert.Equal(0, h.Network.Models);
    }
    [Theory]
    [InlineData(401, "work_model_key_rejected_contact_manager")]
    [InlineData(402, "work_model_quota_unavailable_contact_manager")]
    [InlineData(429, "work_model_rate_limited")]
    public async Task Provider_errors_have_safe_recovery_and_retry_after_cannot_be_bypassed_by_preview(int status, string code)
    {
        using var h = new Harness(); var p = await h.Preview(); h.Network.ProviderFailure = (HttpStatusCode)status;
        Assert.Equal(code, (await Assert.ThrowsAsync<WorkModelException>(() => h.Probe.Run(p.Id, 1, false, default))).Code);
        if (status == 429)
        {
            await h.Probe.Preview(default, default, p.Id, default);
            Assert.Equal("work_model_retry_after_not_reached", (await Assert.ThrowsAsync<WorkModelException>(() => h.Restart().Run(p.Id, 1, false, default))).Code); Assert.Equal(1, h.Network.Models);
        }
    }
    [Fact]
    public async Task Logout_cancels_inflight_request_and_preserves_an_uncertain_key_free_pass()
    {
        using var h = new Harness(); var p = await h.Preview(); h.Network.Wait = true;
        var running = h.Probe.Run(p.Id, 1, false, default); await h.Network.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        // Another process cannot issue a second request while a pass is running.
        Assert.Equal("work_model_already_running", (await Assert.ThrowsAsync<AgentException>(() => h.Restart().Run(p.Id, 1, false, default))).Code);
        await h.Session.Logout(default); var error = await Assert.ThrowsAsync<WorkModelException>(() => running.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(error.Unknown); Assert.Equal("OutcomeUnknown", h.Probe.Read(p.Id).State);
        h.Work.Connection(h.Connection with { OwnerId = Guid.NewGuid() });
        Assert.Equal("original_work_account_sign_in_required", (await Assert.ThrowsAsync<AgentException>(() => h.Restart().Run(p.Id, 1, true, default))).Code);
    }
}
