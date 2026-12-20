using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Api;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;
using Testcontainers.PostgreSql;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed partial class AdministrationIntegrationTests(PostgreSqlFixture fixture) : IAsyncLifetime
{
    private const string Password = "Administrative-Fixture1!";
    private readonly List<Guid> accounts = [];
    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync()
    {
        if (accounts.Count == 0) return;
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, false);
        await using var scope = f.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<AccountAccess>().Where(x => accounts.Contains(x.OwnerId)).ExecuteDeleteAsync();
    }
    // Arrange pre-retirement history without reopening the retired HTTP write protocol.
    private static async Task<T> Historical<T>(SenseiWebApplicationFactory factory, Func<LearningRuntime, Task<T>> arrange)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await arrange(scope.ServiceProvider.GetRequiredService<LearningRuntime>());
    }

    private static async Task<JsonElement> FindResource(HttpClient client, string path, Guid id)
    {
        string? cursor = null;
        do
        {
            var page = await Good(await client.GetAsync(path + "?limit=100" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor))));
            foreach (var item in page.GetProperty("items").EnumerateArray())
                if (item.GetProperty("id").GetGuid() == id) return item;
            cursor = page.GetProperty("nextCursor").GetString();
        } while (cursor is not null);
        throw new InvalidOperationException("Fixture resource is missing from the complete catalogue.");
    }

    private static HttpClient Client(WebApplicationFactory<Program> f) => f.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    private static async Task Csrf(HttpClient c)
    {
        var value = await c.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        c.DefaultRequestHeaders.Remove("X-CSRF-Token"); c.DefaultRequestHeaders.Add("X-CSRF-Token", value.GetProperty("token").GetString());
    }
    private async Task<(HttpClient Client, JsonElement Account)> Account(WebApplicationFactory<Program> f, StaffRole role)
    {
        var c = Client(f); await Csrf(c);
        var account = await Good(await c.PostAsJsonAsync("/api/v1/auth/register", new { email = $"admin-fixture-{Guid.NewGuid():N}@example.test", password = Password, displayName = $"{role} {Guid.NewGuid():N}" }));
        var id = account.GetProperty("id").GetGuid(); accounts.Add(id);
        if (role != StaffRole.Learner)
        {
            await using var scope = f.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            db.Add(new AccountAccess { OwnerId = id, Role = role }); await db.CommitAsync(default);
        }
        await Csrf(c); return (c, account);
    }
    private static async Task<JsonElement> Good(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {text}");
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement.Clone();
    }
    private static async Task<HttpResponseMessage> Send(HttpClient c, HttpMethod method, string path, object? body, JsonElement resource)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{resource.GetProperty("versionToken").GetString()}\"");
        if (body is not null) request.Content = JsonContent.Create(body, options: ContentJson.Options);
        return await c.SendAsync(request);
    }
    private static async Task<JsonElement> Topic(HttpClient c) => await Good(await c.PostAsJsonAsync("/api/v1/admin/topics", new { key = $"topic-{Guid.NewGuid():N}", name = "Catalogue topic", description = "A topic maintained independently from materials.", locale = "en", difficulty = "Beginner" }));
    private static LearningPackDefinition Definition(JsonElement topic)
    {
        var choices = new[] { new Choice("a", "First"), new Choice("b", "Second") };
        var rubric = new RubricDefinition([new("reasoning", "Explain the authored invariant.", ["source"])], [], []);
        var scenarios = Enum.GetValues<ExerciseType>().Select(type => new ScenarioDefinition("exercise-" + type.ToString().ToLowerInvariant(), "family-" + type.ToString().ToLowerInvariant(), type + " fixture", type,
            [new("paragraph", "Choose or explain the authored answer.")], new(type == ExerciseType.Flashcard ? [] : choices, type == ExerciseType.Matching ? [new("x", "Left"), new("y", "Right")] : null, Multiple: type == ExerciseType.MultipleChoice),
            new(type == ExerciseType.Flashcard ? [] : [type == ExerciseType.Matching ? new([], new() { ["a"] = "x", ["b"] = "y" }) : new(type is ExerciseType.Ordering or ExerciseType.MultipleChoice ? ["a", "b"] : ["a"])], "Authored explanation.", "Authored reference answer."), ["An authored hint."], rubric)).ToArray();
        return new("material-" + Guid.NewGuid().ToString("N"), 1, "Synthetic authored unit", "en", topic.GetProperty("key").GetString()!, "A material must not rename its topic", "A learning unit description.",
            [new("heading", "Synthetic lesson"), new("paragraph", "A complete authored lesson.")], [new("source", "Synthetic reference", "https://example.test/reference", "Fixture section", "fixture-v1", new(2026, 1, 1), "Synthetic source summary.")], scenarios, ConceptDifficulty.Beginner);
    }
    private static async Task<(JsonElement Draft, Guid PackId, LearningPackDefinition Definition)> Publish(HttpClient editor)
    {
        var topic = await Topic(editor); var definition = Definition(topic);
        var draft = await Good(await editor.PostAsJsonAsync("/api/v1/admin/drafts", new DraftInput(definition), ContentJson.Options));
        var id = draft.GetProperty("id").GetGuid();
        var check = await Good(await editor.GetAsync($"/api/v1/admin/drafts/{id}/validation")); Assert.True(check.GetProperty("valid").GetBoolean());
        var published = await Good(await Send(editor, HttpMethod.Post, $"/api/v1/admin/drafts/{id}/publish", new PublishInput(check.GetProperty("digest").GetString()!, "Synthetic fixture review of lesson, all six formats, answers, and references."), draft));
        return (published, published.GetProperty("publishedPackId").GetGuid(), definition);
    }

    [Fact]
    public async Task Learners_and_spoofed_headers_cannot_manage_content_users_analytics_or_history()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, false); using var anonymous = Client(f);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/admin/session")).StatusCode);
        var (learner, _) = await Account(f, StaffRole.Learner); using var c = learner;
        c.DefaultRequestHeaders.Add("X-Test-Staff-Role", "Admin"); c.DefaultRequestHeaders.Add("X-Owner-Id", Guid.NewGuid().ToString());
        foreach (var route in new[] { "session", "topics", "drafts", "packs", "users", "analytics", "audit" }) Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/admin/" + route)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/v1/learning/concepts", new { key = "forbidden", name = "No", description = "No", locale = "en", difficulty = "Beginner" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/v1/learning/concept-relations", new RelationRequest(Guid.NewGuid(), Guid.NewGuid(), RelationKind.RelatedTo), ContentJson.Options)).StatusCode);
    }

    [Fact]
    public async Task Editor_authors_all_formats_with_concurrency_validation_and_immutable_publication()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, false);
        var (editor, identity) = await Account(f, StaffRole.Editor); using var c = editor;
        var topic = await Topic(c); var definition = Definition(topic);
        var incomplete = definition with { Lesson = [] }; // Reading-only packs may legitimately contain no exercises.
        var draft = await Good(await c.PostAsJsonAsync("/api/v1/admin/drafts", new DraftInput(incomplete), ContentJson.Options)); var id = draft.GetProperty("id").GetGuid();
        Assert.False((await Good(await c.GetAsync($"/api/v1/admin/drafts/{id}/validation"))).GetProperty("valid").GetBoolean());
        var saved = await Good(await Send(c, HttpMethod.Put, $"/api/v1/admin/drafts/{id}", new DraftInput(definition), draft));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(c, HttpMethod.Put, $"/api/v1/admin/drafts/{id}", new DraftInput(definition), draft)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await c.PostAsJsonAsync($"/api/v1/admin/drafts/{id}/publish", new PublishInput("wrong", "Notes"))).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(c, HttpMethod.Post, $"/api/v1/admin/drafts/{id}/publish", new PublishInput("wrong", "Notes"), saved)).StatusCode);
        var check = await Good(await c.GetAsync($"/api/v1/admin/drafts/{id}/validation")); Assert.True(check.GetProperty("valid").GetBoolean());
        var released = await Good(await Send(c, HttpMethod.Post, $"/api/v1/admin/drafts/{id}/publish", new PublishInput(check.GetProperty("digest").GetString()!, "Synthetic review confirmation."), saved));
        var packId = released.GetProperty("publishedPackId").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, HttpMethod.Delete, $"/api/v1/admin/drafts/{id}", null, released)).StatusCode);
        var revision = await Good(await c.PostAsync($"/api/v1/admin/packs/{packId}/revisions", null)); Assert.Equal(2, revision.GetProperty("definition").GetProperty("revision").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, (await Send(c, HttpMethod.Delete, $"/api/v1/admin/drafts/{revision.GetProperty("id").GetGuid()}", null, revision)).StatusCode);
        await using var scope = f.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.Equal(6, await db.Set<ExerciseVersion>().CountAsync(x => x.PackVersionId == packId));
        Assert.Equal(identity.GetProperty("id").GetString(), (await db.Set<LearningPackVersion>().SingleAsync(x => x.Id == packId)).Reviewer);
        Assert.Equal("Catalogue topic", (await db.Set<Concept>().SingleAsync(x => x.Id == topic.GetProperty("id").GetGuid())).Name);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/admin/analytics")).StatusCode);
    }

    [Fact]
    public async Task Withdrawal_and_topic_archive_preserve_existing_sessions_and_earlier_download_entitlements()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, false);
        var (editor, _) = await Account(f, StaffRole.Editor); using var staff = editor;
        var (_, packId, definition) = await Publish(staff);
        var (learner, identity) = await Account(f, StaffRole.Learner); using var c = learner; var owner = identity.GetProperty("id").GetGuid();
        var oldDownload = (await c.GetFromJsonAsync<OfflinePack>("/api/v1/learning/offline-packs/personal-library", ContentJson.Options))!;
        var content = ContentJson.Read<OfflinePackContent>(oldDownload.Content); var exercise = content.Exercises.First(x => x.PackVersionId == packId && x.Type == ExerciseType.Prediction);
        var started = await Historical(f, r => r.Start(owner, Guid.NewGuid(), new(3, exercise.PrimaryConceptId, Types: [ExerciseType.Prediction]), default));
        var session = await Historical(f, r => r.Session(owner, started.SessionId, default));
        var sid = started.SessionId; var item = session.Items[0].Id;
        var pack = await FindResource(staff, "/api/v1/admin/packs", packId);
        await Good(await Send(staff, HttpMethod.Post, $"/api/v1/admin/packs/{packId}/withdraw", null, pack));
        var freshDownload = (await c.GetFromJsonAsync<OfflinePack>("/api/v1/learning/offline-packs/personal-library", ContentJson.Options))!;
        Assert.DoesNotContain(ContentJson.Read<OfflinePackContent>(freshDownload.Content).Exercises, x => x.PackVersionId == packId);
        await Historical(f, r => r.ItemAction(owner, sid, item, session.Session.Version, "attempts", new ItemCommand(Guid.NewGuid(), ContentJson.Read<EvaluationDefinition>(exercise.EvaluationJson).Accepted[0]), default));
        var answered = await Good(await c.GetAsync($"/api/v1/learning/sessions/{sid}"));
        Assert.Equal("Completed", answered.GetProperty("state").GetString());
        var topic = await FindResource(staff, "/api/v1/admin/topics", exercise.PrimaryConceptId);
        var archived = await Good(await Send(staff, HttpMethod.Post, $"/api/v1/admin/topics/{exercise.PrimaryConceptId}/availability", new TopicAvailabilityInput(false), topic));
        Assert.True((await Good(await c.GetAsync($"/api/v1/learning/materials/{definition.VersionId("lesson")}"))).TryGetProperty("blocks", out _));
        var device = Guid.NewGuid(); await Good(await c.PostAsJsonAsync("/api/v1/sync/devices", new DeviceRequest(device)));
        var offlineId = Guid.NewGuid();
        var operation = new SyncOperationRequest(Guid.NewGuid(), 1, device, 1, new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero), "session.create", offlineId, null,
            JsonSerializer.SerializeToElement(new OfflineSessionInput(oldDownload.Manifest.Sha256, new(3, exercise.PrimaryConceptId), [new(Guid.NewGuid(), exercise.Id)]), ContentJson.Options), null);
        var receipt = await Historical(f, r => r.Push(owner, device, [new SyncCommand(operation.OperationId, operation.SchemaVersion, device, operation.ClientSequence, operation.RecordedAt, operation.Kind, offlineId, null, operation.Payload, null)], default)); Assert.Equal("accepted", Assert.Single(receipt).Status);
        var (stranger, _) = await Account(f, StaffRole.Learner); using var other = stranger;
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/learning/materials/{definition.VersionId("lesson")}")).StatusCode);
        var restored = await Good(await Send(staff, HttpMethod.Post, $"/api/v1/admin/topics/{exercise.PrimaryConceptId}/availability", new TopicAvailabilityInput(true), archived)); Assert.True(restored.GetProperty("isActive").GetBoolean());
        var afterRestore = (await c.GetFromJsonAsync<OfflinePack>("/api/v1/learning/offline-packs/personal-library", ContentJson.Options))!;
        Assert.DoesNotContain(ContentJson.Read<OfflinePackContent>(afterRestore.Content).Exercises, x => x.PackVersionId == packId);
    }

    [Fact]
    public async Task Timed_bans_revoke_sessions_block_login_and_expire_without_deleting_progress()
    {
        var clock = new MutableClock(); using var f = new ClockFactory(fixture.ConnectionString, clock);
        var (admin, _) = await Account(f, StaffRole.Admin); using var staff = admin;
        var (learner, identity) = await Account(f, StaffRole.Learner); using var c = learner; var id = identity.GetProperty("id").GetGuid();
        var listing = await Good(await staff.GetAsync("/api/v1/admin/users?limit=100")); var user = listing.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        var banned = await Good(await Send(staff, HttpMethod.Put, $"/api/v1/admin/users/{id}/access", new UserAccessRequest(StaffRole.Learner, false, true, clock.GetUtcNow().AddMinutes(1), "Synthetic timed ban"), user));
        Assert.Contains((await c.GetAsync("/api/v1/auth/me")).StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        await Csrf(c); Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/v1/auth/login", new { email = identity.GetProperty("email").GetString(), password = Password })).StatusCode);
        clock.Now = clock.Now.AddMinutes(2); await Csrf(c);
        await Good(await c.PostAsJsonAsync("/api/v1/auth/login", new { email = identity.GetProperty("email").GetString(), password = Password }));
        Assert.Equal(id, (await Good(await c.GetAsync("/api/v1/auth/me"))).GetProperty("id").GetGuid());
        var audit = await Good(await staff.GetAsync($"/api/v1/admin/audit?targetId={id}&limit=100")); Assert.Contains(audit.GetProperty("items").EnumerateArray(), x => x.GetProperty("action").GetString() == "AccountBanned");
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(staff, HttpMethod.Put, $"/api/v1/admin/users/{id}/access", new UserAccessRequest(StaffRole.Editor, false, false, null, "Stale change"), user)).StatusCode);
        await Good(await Send(staff, HttpMethod.Put, $"/api/v1/admin/users/{id}/access", new UserAccessRequest(StaffRole.Editor, false, false, null, "Promote editor"), banned));
        await Csrf(c); await Good(await c.PostAsJsonAsync("/api/v1/auth/login", new { email = identity.GetProperty("email").GetString(), password = Password }));
        Assert.Equal("Editor", (await Good(await c.GetAsync("/api/v1/admin/session"))).GetProperty("role").GetString());
        var editorAudit = await Good(await c.GetAsync("/api/v1/admin/audit?limit=100")); Assert.All(editorAudit.GetProperty("items").EnumerateArray(), row => Assert.Equal("Content", row.GetProperty("scope").GetString()));
    }

    [Fact]
    public async Task Last_active_administrator_cannot_be_demoted_suspended_or_banned()
    {
        // This is a whole-database invariant. Other company fixtures legitimately create
        // platform administrators, so the shared database cannot represent "last Admin".
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").WithDatabase("last_admin").WithUsername("sensei").WithPassword("last_admin_fixture").Build();
        await postgres.StartAsync();
        using var f = new SenseiWebApplicationFactory(postgres.GetConnectionString(), false);
        await using (var scope = f.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Database.MigrateAsync();
        var (admin, identity) = await Account(f, StaffRole.Admin); using var c = admin;
        var id = identity.GetProperty("id").GetGuid(); var self = await FindResource(c, "/api/v1/admin/users", id);
        foreach (var change in new[] { new UserAccessRequest(StaffRole.Learner, false, false, null, ""), new(StaffRole.Admin, true, false, null, ""), new(StaffRole.Admin, false, true, null, "") })
        { var response = await Send(c, HttpMethod.Put, $"/api/v1/admin/users/{id}/access", change, self); Assert.Equal(HttpStatusCode.Conflict, response.StatusCode); Assert.Equal("last_administrator", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()); }
        var (backup, _) = await Account(f, StaffRole.Admin); using var other = backup;
        await Good(await Send(c, HttpMethod.Put, $"/api/v1/admin/users/{id}/access", new UserAccessRequest(StaffRole.Learner, false, false, null, "Another Admin remains"), self));
    }

    [Fact]
    public async Task Aggregate_reports_use_real_activity_and_do_not_expose_individual_answers()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, false);
        var (admin, _) = await Account(f, StaffRole.Admin); using var staff = admin; var (_, packId, _) = await Publish(staff);
        var (learner, identity) = await Account(f, StaffRole.Learner); using var c = learner;
        Guid topic;
        await using (var scope = f.Services.CreateAsyncScope()) topic = (await scope.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<LearningPackVersion>().SingleAsync(x => x.Id == packId)).ConceptId;
        var owner = identity.GetProperty("id").GetGuid();
        var started = await Historical(f, r => r.Start(owner, Guid.NewGuid(), new(3, topic, Types: [ExerciseType.MultipleChoice]), default));
        var sid = started.SessionId;
        var session = await Historical(f, r => r.Session(owner, sid, default)); var item = session.Items[0].Id;
        var hinted = await Historical(f, r => r.ItemAction(owner, sid, item, session.Session.Version, "assistance", new ItemCommand(Guid.NewGuid(), Assistance: "Hint"), default));
        await Historical(f, r => r.ItemAction(owner, sid, item, hinted.ReceiptVersion, "attempts", new ItemCommand(Guid.NewGuid(), new(["a", "b"]), "Private learner explanation"), default));
        var date = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd"); var response = await staff.GetAsync($"/api/v1/admin/analytics?from={date}&to={date}&topic={topic}"); var report = await Good(response);
        Assert.Equal(1, report.GetProperty("learning").GetProperty("started").GetInt32()); Assert.Equal(1, report.GetProperty("learning").GetProperty("completed").GetInt32());
        Assert.Equal(1, report.GetProperty("learning").GetProperty("correctObjective").GetInt32()); Assert.Equal(1, report.GetProperty("learning").GetProperty("assistedAttempts").GetInt32()); Assert.Equal(0, report.GetProperty("learning").GetProperty("selfReviews").GetInt32());
        Assert.Equal("Platform", report.GetProperty("users").GetProperty("scope").GetString());
        var text = await response.Content.ReadAsStringAsync(); Assert.DoesNotContain("Private learner explanation", text); Assert.DoesNotContain(identity.GetProperty("email").GetString()!, text); Assert.DoesNotContain("answerJson", text);
    }
    private sealed class MutableClock : TimeProvider { public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class ClockFactory(string connection, TimeProvider clock) : SenseiWebApplicationFactory(connection, false)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) { base.ConfigureWebHost(builder); builder.ConfigureTestServices(services => { services.RemoveAll<TimeProvider>(); services.AddSingleton(clock); }); }
    }
}
