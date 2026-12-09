using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed class WorkReportOutboxTests
{
    private sealed class Transport : IAgentTransport
    {
        public Task<Connection> Login(string s, bool b, CancellationToken ct) => throw new NotSupportedException();
        public Task<Connection> Refresh(Connection c, CancellationToken ct) => Task.FromResult(c);
        public Task Logout(Connection c, CancellationToken ct) => Task.CompletedTask;
        public Task<AgentConcept[]> Concepts(Connection c, CancellationToken ct) => throw new NotSupportedException();
        public Task<CodeQuizReceipt> ImportCodeQuiz(Connection c, CodeQuizImport p, CancellationToken ct) => throw new NotSupportedException();
    }
    private sealed class Network : HttpMessageHandler
    {
        public string? Denial = "account_restricted";
        public HttpStatusCode DenialStatus = HttpStatusCode.Forbidden;
        public bool LoseReceipt;
        public int Calls;
        public readonly Dictionary<Guid, WorkReportReceipt> Accepted = [];
        public DateTimeOffset? Confirmation;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++; Confirmation = request.Headers.TryGetValues("X-Sensei-Sending-Confirmed-At", out var dates) ? DateTimeOffset.Parse(dates.Single()) : null;
            if (Denial is not null) return new(DenialStatus) { Content = JsonContent.Create(new { code = Denial }) };
            var report = (await request.Content!.ReadFromJsonAsync<WorkReportSubmission>(ct))!;
            if (!Accepted.TryGetValue(report.Id, out var receipt))
                Accepted.Add(report.Id, receipt = new(report.Id, ReportCardContract.Digest(report), $"/work?project={report.ProjectId}&report={report.Id}", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMonths(1)));
            if (LoseReceipt) { LoseReceipt = false; throw new HttpRequestException("Response lost after acceptance"); }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(receipt) };
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Protected_queue_recovers_after_restart_without_rerouting_or_duplicate_reports(bool hotfix)
    {
        using var f = new AgentFixture(); f.Clock.Now = DateTimeOffset.UtcNow;
        var sync = new SyncStore(f.Store, f.StateRoot, work: true);
        var profile = new Connection("https://fixture.test/", Guid.NewGuid(), "Work", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false, true, Guid.NewGuid());
        sync.Connection(profile); var submissions = new SubmissionService(sync, new Transport()); using var network = new Network();
        var id = Guid.NewGuid(); var payload = new WorkReportSubmission(id, hotfix ? 2 : 1, profile.OrganizationId!.Value, Guid.NewGuid(), Guid.NewGuid(),
            id, 1, new string('a', 64), new("Queue example", "Delayed final report."), hotfix ? "" : "Fixture model", false, false,
            hotfix ? default : f.Clock.Now.AddMinutes(-1), hotfix ? [] : [new("q", [Guid.NewGuid()], "Which boundary?", "The caller owns the boundary.", 1, "Correct reasoning.", "Identify the owner.")], hotfix ? "HOTFIX" : null);
        var outbox = new WorkReportOutbox(f.Store, submissions, network, f.Clock); var queued = outbox.Enqueue(f.RepositoryRoot, payload);
        Assert.Equal("Waiting", (await outbox.Dispatch(id, default)).State);
        Assert.Equal(queued.ConfirmedAt, network.Confirmation); Assert.Null(outbox.Get(id)!.Receipt);
        var encrypted = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(f.StateRoot, "work-report-deliveries.protected")));
        Assert.DoesNotContain("Delayed final report", encrypted); Assert.DoesNotContain("caller owns", encrypted);
        sync.Connection(profile with { OwnerId = Guid.NewGuid() });
        Assert.Empty(outbox.List(f.RepositoryRoot)); Assert.Null(outbox.Get(id)); await outbox.RetryPending(f.RepositoryRoot, default); Assert.Equal(1, network.Calls);
        sync.Connection(profile); network.Denial = null; network.LoseReceipt = true; f.Clock.Now = f.Clock.Now.AddMinutes(6);
        var restarted = new WorkReportOutbox(f.Store, submissions, network, f.Clock); await restarted.RetryPending(f.RepositoryRoot, default);
        Assert.Single(network.Accepted); Assert.Equal("Waiting", restarted.Get(id)!.State);
        f.Clock.Now = f.Clock.Now.AddMinutes(6); await restarted.RetryPending(f.RepositoryRoot, default);
        var sent = restarted.Get(id)!; Assert.Equal("Sent", sent.State); Assert.Single(network.Accepted);
        Assert.Equal(queued.ConfirmedAt, sent.ConfirmedAt); Assert.Equal(ReportCardContract.Digest(payload), sent.Digest);
        Assert.Equal(hotfix ? default : payload.CompletedAt, sent.Payload.CompletedAt);
        await restarted.RetryPending(f.RepositoryRoot, default); Assert.Equal(3, network.Calls);
    }
    [Fact]
    public async Task Legacy_attempt_keeps_unknown_confirmation_time_after_restart_and_delivery()
    {
        using var f = new AgentFixture();
        var sync = new SyncStore(f.Store, f.StateRoot, true); var company = Guid.NewGuid();
        sync.Connection(new("https://fixture.test/", Guid.NewGuid(), "Work", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false, true, company));
        using var network = new Network { Denial = null };
        var submissions = new SubmissionService(sync, new Transport());
        var outbox = new WorkReportOutbox(f.Store, submissions, network);
        var id = Guid.NewGuid(); var payload = new WorkReportSubmission(id, 2, company, Guid.NewGuid(), Guid.NewGuid(), id, 1,
            new string('a', 64), new("Legacy report", "Previously confirmed delivery."), "", false, false, default, [], "HOTFIX");
        Assert.Null(outbox.Enqueue(f.RepositoryRoot, payload, legacyAttempt: true).ConfirmedAt);
        var restarted = new WorkReportOutbox(f.Store, submissions, network);
        Assert.Null(restarted.Enqueue(f.RepositoryRoot, payload).ConfirmedAt);
        Assert.Equal("Sent", (await restarted.Dispatch(id, default)).State);
        Assert.Null(network.Confirmation); Assert.Null(restarted.Get(id)!.ConfirmedAt);
    }
    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "work_account_offboarded")]
    [InlineData(HttpStatusCode.Conflict, "work_report_conflict")]
    public async Task Only_authoritative_permanent_denial_stops_automatic_attempts(HttpStatusCode status, string code)
    {
        using var f = new AgentFixture(); f.Clock.Now = DateTimeOffset.UtcNow;
        var sync = new SyncStore(f.Store, f.StateRoot, true); var company = Guid.NewGuid();
        sync.Connection(new("https://fixture.test/", Guid.NewGuid(), "Work", "access", "refresh", DateTimeOffset.UtcNow.AddHours(1), false, true, company));
        using var network = new Network(); var outbox = new WorkReportOutbox(f.Store, new(sync, new Transport()), network, f.Clock);
        var id = Guid.NewGuid(); outbox.Enqueue(f.RepositoryRoot, new(id, 2, company, Guid.NewGuid(), Guid.NewGuid(), id, 1, new string('a', 64), new("Urgent change", "Unchecked delivery."), "", false, false, default, [], "HOTFIX"));
        Assert.Equal("Waiting", (await outbox.Dispatch(id, default)).State);
        network.DenialStatus = status; network.Denial = code; var blocked = await outbox.Dispatch(id, default);
        Assert.Equal("Blocked", blocked.State); Assert.Equal(code, blocked.Error);
        f.Clock.Now = f.Clock.Now.AddDays(1); await outbox.RetryPending(f.RepositoryRoot, default);
        Assert.Equal(2, network.Calls); Assert.NotNull(outbox.Get(id));
    }
}
