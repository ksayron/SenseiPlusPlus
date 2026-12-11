using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Sensei.Client.Contracts;
using Sensei.LocalAgent.Cli;
using Sensei.LocalAgent.Sync;
using Sensei.LocalAgent.Tests;

var project = Path.GetFullPath(args[0]);
using var fixture = new AgentFixture();
var concept = Guid.NewGuid(); var owner = Guid.NewGuid();
var sync = new SyncStore(fixture.Store, fixture.StateRoot);
sync.Connection(new("https://sensei.invalid/", owner, "Connected fixture", "fixture-access", "fixture-refresh", DateTimeOffset.UtcNow.AddHours(1), false));
var transport = new FixtureTransport(concept);
var submissions = new SubmissionService(sync, transport);
var model = new FixtureModel(concept);
var quizzes = new CodeQuizService(fixture.Store, submissions, model);
quizzes.Configure("fixture/model:free", "fixture-model-secret");
const string reviewedSource = "// local-preview-only-marker\npublic int Double(int value) => checked(value * 2);\n";
fixture.Write("src/Batch.cs", reviewedSource);
fixture.Run("add", "src/Batch.cs");
var assets = Path.Combine(project, "agent-client", "dist");
await Browser("draft");
var original = quizzes.Sessions(fixture.RepositoryRoot).Single().SourcePreview!.SourceText;
fixture.Write("src/Batch.cs", "public int Changed(int value) => value + 17;\n"); fixture.Run("add", "src/Batch.cs");
await Browser("resume");
if (transport.Imports != 0 || quizzes.Sessions(fixture.RepositoryRoot).Single().Receipt is not null)
    throw new InvalidOperationException("A changed stage must not deliver a report.");
fixture.Write("src/Batch.cs", reviewedSource); fixture.Run("add", "src/Batch.cs");
await Browser("report");
var completed = quizzes.Sessions(fixture.RepositoryRoot).Single();
if (completed.Receipt is null || completed.SourcePreview!.SourceText != original || transport.Imports != 1 || model.Calls != 4)
    throw new InvalidOperationException("Connected UI did not preserve the snapshot or complete the controlled-provider flow.");
Console.WriteLine("PASS: real HTTP host + browser; DPAPI draft/restart, changed Git index, generation/grading, explicit sync. Provider and Sensei transport are controlled fixtures.");

async Task Browser(string phase)
{
    await using var host = await LocalAgentWebHost.Start(fixture.Store, submissions, fixture.RepositoryRoot, assets, quizService: quizzes);
    var start = new ProcessStartInfo("node") { WorkingDirectory = Path.Combine(project, "agent-client"), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    start.ArgumentList.Add(Path.Combine(project, "agent-client", "e2e", "connected.mjs"));
    start.Environment["SENSEI_UI_SMOKE_URL"] = host.LaunchUrl;
    start.Environment["SENSEI_UI_SMOKE_PHASE"] = phase;
    using var process = Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
    try { await process.WaitForExitAsync(deadline.Token); }
    catch { process.Kill(true); throw; }
    if (process.ExitCode != 0) throw new InvalidOperationException("Connected browser phase failed: " + phase + "\n" + await stderr + await stdout);
}

sealed class FixtureTransport(Guid concept) : IAgentTransport
{
    public int Imports;
    public Task<Connection> Login(string s, bool b, CancellationToken ct) => throw new NotSupportedException();
    public Task<Connection> Refresh(Connection c, CancellationToken ct) => Task.FromResult(c);
    public Task Logout(Connection c, CancellationToken ct) => Task.CompletedTask;
    public Task<AgentConcept[]> Concepts(Connection c, CancellationToken ct) => Task.FromResult(new[] { new AgentConcept(concept, "Checked arithmetic") });
    public Task<ExperienceBaseline> ExperienceBaseline(Connection c, CancellationToken ct) => Task.FromResult(new ExperienceBaseline(Guid.Parse("9de15bb3-7ff4-4bec-b201-b8c07d6f9ca3"), [new(concept, .2, 3)]));
    public Task<CodeQuizReceipt> ImportCodeQuiz(Connection c, CodeQuizImport p, CancellationToken ct)
    {
        if (JsonSerializer.Serialize(p).Contains("local-preview-only-marker", StringComparison.Ordinal)) throw new InvalidOperationException("Full source snapshot leaked into import.");
        Imports++; return Task.FromResult(new CodeQuizReceipt(p.Id, CodeQuizContract.Digest(p), "/learn/code-checks/" + p.Id));
    }
}
sealed class FixtureModel(Guid concept) : HttpMessageHandler
{
    public int Calls;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls++;
        using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
        var messages = doc.RootElement.GetProperty("messages");
        var instruction = messages[0].GetProperty("content").GetString()!;
        using var data = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
        object result;
        if (instruction.StartsWith("Prepare two short reports", StringComparison.Ordinal))
            result = new { work = new { title = "Checked arithmetic", summary = "Made overflow behavior explicit." }, personal = new { title = "Arithmetic checks", summary = "Reasoned about overflow behavior and boundary cases." } };
        else if (instruction.StartsWith("Update work-experience", StringComparison.Ordinal))
            result = new { updates = new[] { new WorkConceptUpdate(concept, 3, .2, .43, "Changed", "The answer explains overflow behavior.", "None", false) } };
        else if (instruction.StartsWith("Assess", StringComparison.Ordinal))
            result = new { results = Enumerable.Range(1, 4).Select(i => new { id = i.ToString(), score = .75, feedback = "The answer identifies checked arithmetic and the overflow case." }) };
        else
        {
            var line = data.RootElement.GetProperty("stagedLines").EnumerateArray().First(l => l.GetProperty("text").GetString()!.StartsWith("+public", StringComparison.Ordinal)).GetProperty("id").GetInt32();
            result = new { title = "Checked arithmetic", questions = Enumerable.Range(1, 4).Select(i => new { id = i.ToString(), conceptId = concept, prompt = "Explain the overflow behavior, case " + i, codeLine = line, rubric = "checked throws rather than wrapping on overflow." }) };
        }
        return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { model = "fixture/model:free", choices = new[] { new { message = new { content = JsonSerializer.Serialize(result) } } } }), Encoding.UTF8, "application/json") };
    }
}
