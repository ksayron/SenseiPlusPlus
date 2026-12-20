using System.Text.Json;
using System.Net;
using System.Net.Http.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Sync;

namespace Sensei.LocalAgent.Tests;

public sealed class WorkKnowledgeTests
{
    private static WorkKnowledgeSnapshot Snapshot(double? value = .7) => new(Guid.NewGuid(), Guid.NewGuid(),
        [new(Guid.NewGuid(), value, value is null ? 0 : 3)], "Fixture model", DateTimeOffset.UtcNow.AddMinutes(10));
    private static WorkConceptEvidence[] Evidence(WorkKnowledgeSnapshot s, string result = "Partial") =>
        [new(s.Concepts[0].ConceptId, "Cancellation", "Propagate cancellation", result, "Earlier answer missed dependent calls.", "HintUsed", false, 1),
         new(s.Concepts[0].ConceptId, "Cancellation", "Propagate cancellation", "Correct", "Final answer reasons about a new cancellation case.", "None", false, 2, FreshCase: true)];

    [Fact]
    public async Task Same_review_agent_can_lower_private_value_without_changing_or_receiving_the_lead_report()
    {
        var snapshot = Snapshot(); using var lead = JsonDocument.Parse("""{"title":"Corporate source title","summary":"Final review succeeded","privateValue":null}""");
        var original = lead.RootElement.GetRawText(); object? received = null;
        Task<(JsonElement, string)> Complete(string instruction, object data, CancellationToken ct)
        {
            received = data; Assert.Contains("earlier Work attempts", instruction); Assert.Contains("limited coverage", instruction);
            var output = JsonSerializer.SerializeToElement(new { concepts = new[] { new { conceptId = snapshot.Concepts[0].ConceptId, newValue = .66, state = "Changed", feedback = "Propagation is understood after a hint; independent lifetime reasoning remains uncertain." } } });
            return Task.FromResult((output, "Fixture model"));
        }
        var outputs = await WorkKnowledgeAssessment.Finish(lead.RootElement, snapshot, Evidence(snapshot), Guid.NewGuid(), 1, null, Complete, default);
        Assert.Equal(original, outputs.LeadReport.GetRawText()); Assert.Equal(original, lead.RootElement.GetRawText());
        Assert.DoesNotContain("Corporate source title", JsonSerializer.Serialize(received));
        Assert.Equal(.66, outputs.PrivateReport.Concepts[0].NewValue); Assert.Equal(.7, outputs.PrivateReport.Concepts[0].PreviousValue);
        Assert.Equal("HintUsed", outputs.PrivateReport.Concepts[0].Assistance);
        Assert.DoesNotContain("Corporate source title", JsonSerializer.Serialize(outputs.PrivateReport, WorkKnowledgeContract.Json));
    }

    [Fact]
    public async Task Failed_private_assessment_cannot_mutate_the_finalized_lead_projection()
    {
        var snapshot = Snapshot(); using var lead = JsonDocument.Parse("""{"summary":"Final work result"}"""); var original = lead.RootElement.GetRawText();
        await Assert.ThrowsAsync<AgentException>(() => WorkKnowledgeAssessment.Finish(lead.RootElement, snapshot, Evidence(snapshot), Guid.NewGuid(), 1, null,
            (_, _, _) => throw new AgentException("model_unavailable"), default));
        Assert.Equal(original, lead.RootElement.GetRawText());
    }

    [Fact]
    public async Task Mere_exposure_cannot_change_an_unknown_concept_value()
    {
        var snapshot = Snapshot(null); using var lead = JsonDocument.Parse("{}");
        var observed = new[] { new WorkConceptEvidence(snapshot.Concepts[0].ConceptId, "Cancellation", "Observed in code", "Observed", "No answer assessed.", "Unspecified", false, 1) };
        var error = await Assert.ThrowsAsync<AgentException>(() => WorkKnowledgeAssessment.Finish(lead.RootElement, snapshot, observed, Guid.NewGuid(), 1, null,
            (_, _, _) => Task.FromResult((JsonSerializer.SerializeToElement(new { concepts = new[] { new { conceptId = snapshot.Concepts[0].ConceptId, newValue = .9, state = "Changed", feedback = "Concept observed." } } }), "Fixture")), default));
        Assert.Equal("unassessed_concept_value_changed", error.Code);
    }

    [Theory]
    [InlineData("https://internal.example/repo")]
    [InlineData("``` secret code ```")]
    [InlineData("Contact developer@company.test")]
    public void Portable_contract_rejects_raw_context_channels(string feedback)
    {
        var s = Snapshot(); var report = new WorkKnowledgeReport(Guid.NewGuid(), 1, s.ReviewId, s.Id, Guid.NewGuid(), 1, "Fixture", "v1", DateTimeOffset.UtcNow,
            [new(s.Concepts[0].ConceptId, 3, .7, .6, "Changed", feedback, "None", false)]);
        Assert.Throws<ArgumentException>(() => WorkKnowledgeContract.Validate(report));
    }

    [Fact]
    public void Portable_contract_rejects_extra_lead_or_source_fields_and_incomplete_concept_sets()
    {
        var s = Snapshot(); var report = new WorkKnowledgeReport(Guid.NewGuid(), 1, s.ReviewId, s.Id, Guid.NewGuid(), 1, "Fixture", "v1", DateTimeOffset.UtcNow,
            [new(s.Concepts[0].ConceptId, 3, .7, .6, "Changed", "Generic technical gap.", "None", false)]);
        var json = JsonSerializer.Serialize(report, WorkKnowledgeContract.Json).TrimEnd('}') + ",\"leadReport\":{}}";
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WorkKnowledgeReport>(json, WorkKnowledgeContract.Json));
        Assert.Throws<ArgumentException>(() => WorkKnowledgeContract.ValidateAgainst(report with { Concepts = [] }, s));
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request); }

    [Fact]
    public async Task Transport_submits_only_private_report_and_verifies_exact_receipt()
    {
        using var fixture = new AgentFixture(); var snapshot = Snapshot(); string? uploaded = null;
        var connectionId = Guid.NewGuid(); var token = new string('b', 64);
        using var handler = new Handler(async request =>
        {
            object result;
            if (request.RequestUri!.AbsolutePath.EndsWith("/request")) result = new WorkKnowledgeConnection(connectionId, new string('a', 64), $"/settings?knowledgeRequest={connectionId}", snapshot.ExpiresAt);
            else if (request.RequestUri.AbsolutePath.EndsWith("/poll")) result = new WorkKnowledgeAccess("Approved", token, snapshot.ExpiresAt);
            else if (request.RequestUri.AbsolutePath.EndsWith("/snapshot"))
            { Assert.Equal(token, request.Headers.Authorization?.Parameter); result = snapshot; }
            else
            {
                Assert.Null(uploaded);
                Assert.Equal(token, request.Headers.Authorization?.Parameter); uploaded = await request.Content!.ReadAsStringAsync();
                var report = JsonSerializer.Deserialize<WorkKnowledgeReport>(uploaded, WorkKnowledgeContract.Json)!;
                result = new WorkKnowledgeReceipt(report.Id, WorkKnowledgeContract.Digest(report), "Pending");
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result, options: WorkKnowledgeContract.Json) };
        });
        var service = new WorkKnowledgeConnectionService(fixture.Store, handler);
        await service.Begin("https://sensei.example/", false, new(snapshot.ReviewId, [snapshot.Concepts[0].ConceptId], "Fixture model"), default);
        var recipientError = await Assert.ThrowsAsync<AgentException>(() => service.Begin("https://sensei.example/", false,
            new(snapshot.ReviewId, [snapshot.Concepts[0].ConceptId], "Another recipient"), default));
        Assert.Equal("work_knowledge_request_scope_changed", recipientError.Code);
        var conceptError = await Assert.ThrowsAsync<AgentException>(() => service.Begin("https://sensei.example/", false,
            new(snapshot.ReviewId, [Guid.NewGuid()], "Fixture model"), default));
        Assert.Equal("work_knowledge_request_scope_changed", conceptError.Code);
        await service.Poll(snapshot.ReviewId, default);
        using var lead = JsonDocument.Parse("""{"summary":"Corporate lead-only summary","remarks":["private repo detail"]}""");
        var report = new WorkKnowledgeReport(Guid.NewGuid(), 1, snapshot.ReviewId, snapshot.Id, Guid.NewGuid(), 1, "Fixture", "v1", DateTimeOffset.UtcNow,
            [new(snapshot.Concepts[0].ConceptId, 3, .7, .6, "Changed", "Generic knowledge gap.", "None", false)]);
        service.SaveOutputs(snapshot.ReviewId, new(lead.RootElement.Clone(), report));
        var receipt = await service.Submit(snapshot.ReviewId, default);
        Assert.Equal(report.Id, receipt.Id); Assert.Equal("Pending", receipt.State);
        Assert.Equal(receipt, await new WorkKnowledgeConnectionService(fixture.Store, handler).Submit(snapshot.ReviewId, default));
        Assert.DoesNotContain("Corporate lead-only", uploaded); Assert.DoesNotContain("private repo", uploaded);
        Assert.True(JsonElement.DeepEquals(lead.RootElement, service.Get(snapshot.ReviewId).Outputs!.LeadReport));
    }
}
