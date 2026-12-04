using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sensei.Backup;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Authentication;
using Sensei.Host.Persistence;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Backup.Tests;

[Collection("backup-postgres")]
public sealed class BackupIntegrationTests(BackupFixture fixture)
{
    private const string Password = "Correct-Horse-Backup-Password1!";
    private static HttpClient Client(BackupFactory factory, bool cookies = true) => factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = cookies });
    private static async Task Csrf(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Remove("X-CSRF-Token"); client.DefaultRequestHeaders.Add("X-CSRF-Token", token.GetProperty("token").GetString());
    }
    private static async Task<(Guid Id, string Email, string Cookie)> Register(HttpClient client)
    {
        await Csrf(client); var email = $"backup-{Guid.NewGuid():N}@example.test";
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password, displayName = "Backup test learner" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var cookie = response.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("sensei.session=", StringComparison.Ordinal)).Split(';')[0];
        await Csrf(client);
        return (body.GetProperty("id").GetGuid(), email, cookie);
    }
    private static async Task<JsonElement> Authorize(HttpClient browser, HttpClient cli, bool mobile = false)
    {
        var clientId = mobile ? MobileAuthentication.ClientId : AgentOAuth.ClientId;
        var redirectUri = mobile ? MobileAuthentication.Callback : "http://localhost:51111/";
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var uri = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = clientId, ["redirect_uri"] = redirectUri, ["response_type"] = "code",
            ["scope"] = string.Join(' ', mobile ? MobileAuthentication.AllowedScopes : AgentOAuth.AllowedScopes), ["code_challenge_method"] = "S256",
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["state"] = "backup-test"
        });
        var start = await browser.GetAsync(uri); Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var ticket = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["request"].ToString();
        var consent = await browser.PostAsJsonAsync("/api/v1/auth/cli-consent/" + ticket, new { approve = true });
        Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        var grant = await browser.GetAsync((await consent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirect").GetString());
        Assert.Equal(HttpStatusCode.Redirect, grant.StatusCode);
        var code = QueryHelpers.ParseQuery(grant.Headers.Location!.Query)["code"].ToString();
        var result = await cli.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["client_id"] = clientId, ["redirect_uri"] = redirectUri,
            ["code"] = code, ["code_verifier"] = verifier
        }));
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        return await result.Content.ReadFromJsonAsync<JsonElement>();
    }

    [BackupIntegrationFact]
    public async Task Recovery_revokes_both_client_types_with_unchanged_host_keys_and_allows_fresh_sign_in()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var ct = timeout.Token;
        var database = "sensei_restore_" + Guid.NewGuid().ToString("N");
        await fixture.Engine.Database.CreateDatabase(database, ct);
        try
        {
            var connection = fixture.Engine.Database.ForDatabase(database);
            await using (var db = BackupRecovery.Context(connection)) await db.Database.MigrateAsync(ct);
            using var factory = new BackupFactory(connection);
            using var browser = Client(factory);
            using var cli = Client(factory, false);
            using var mobile = Client(factory, false);
            var owner = await Register(browser);
            var cliTokens = await Authorize(browser, cli);
            var mobileTokens = await Authorize(browser, mobile, mobile: true);
            cli.DefaultRequestHeaders.Authorization = new("Bearer", cliTokens.GetProperty("access_token").GetString());
            mobile.DefaultRequestHeaders.Authorization = new("Bearer", mobileTokens.GetProperty("access_token").GetString());
            Assert.Equal(HttpStatusCode.OK, (await cli.GetAsync("/api/v1/agent/profile", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await mobile.GetAsync("/api/v1/auth/me", ct)).StatusCode);

            var preparation = JsonSerializer.SerializeToElement(await BackupRecovery.FinalizeAsync(connection, database, ct));
            Assert.Equal(1, preparation.GetProperty("revokedGrants").GetInt32());
            Assert.Equal(1, preparation.GetProperty("revokedMobileGrants").GetInt32());

            await using (var db = BackupRecovery.Context(connection))
            {
                Assert.True((await db.Set<CliGrant>().SingleAsync(ct)).Revoked);
                Assert.True((await db.Set<MobileGrant>().SingleAsync(ct)).Revoked);
            }
            // Keep the same host/keys: rejection must come from recovery, not an ephemeral key change.
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/auth/connections", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await cli.GetAsync("/api/v1/agent/profile", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await mobile.GetAsync("/api/v1/auth/me", ct)).StatusCode);
            foreach (var (client, id, tokens) in new[] { (cli, AgentOAuth.ClientId, cliTokens), (mobile, MobileAuthentication.ClientId, mobileTokens) })
            {
                var response = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
                    { ["grant_type"] = "refresh_token", ["client_id"] = id, ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()! }), ct);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Equal("invalid_grant", (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("error").GetString());
            }

            using var fresh = Client(factory);
            await Csrf(fresh);
            Assert.Equal(HttpStatusCode.OK, (await fresh.PostAsJsonAsync("/api/v1/auth/login", new { email = owner.Email, password = Password }, ct)).StatusCode);
            await Csrf(fresh);
            var connections = await fresh.GetFromJsonAsync<JsonElement[]>("/api/v1/auth/connections", ct);
            Assert.Equal(2, connections!.Length);
            Assert.All(connections, x => Assert.True(x.GetProperty("revoked").GetBoolean()));
            var newTokens = await Authorize(fresh, mobile, mobile: true);
            mobile.DefaultRequestHeaders.Authorization = new("Bearer", newTokens.GetProperty("access_token").GetString());
            Assert.Equal(HttpStatusCode.OK, (await mobile.GetAsync("/api/v1/auth/me", ct)).StatusCode);
        }
        finally { await fixture.Engine.Database.DropDatabase(database, CancellationToken.None); }
    }

    [BackupIntegrationFact]
    public async Task Full_encrypted_round_trip_preserves_history_and_isolation_and_revokes_old_access()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5)); var ct = timeout.Token;
        using var factory = new BackupFactory(fixture.Container.GetConnectionString());
        using var a = Client(factory); using var b = Client(factory); using var cli = Client(factory, false); using var mobile = Client(factory, false);
        var owner = await Register(a); var other = await Register(b);
        var tokens = await Authorize(a, cli);
        var mobileTokens = await Authorize(a, mobile, mobile: true);
        cli.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
        mobile.DefaultRequestHeaders.Authorization = new("Bearer", mobileTokens.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.OK, (await cli.GetAsync("/api/v1/agent/profile", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mobile.GetAsync("/api/v1/auth/me", ct)).StatusCode);
        Guid goalId, attemptId, jobId, publishedId, draftId;
        string originalStamp;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            await scope.ServiceProvider.GetRequiredService<LearningFixtures>().Seed(ct);
            var publication = scope.ServiceProvider.GetRequiredService<LearningPublication>();
            var key = "backup-pack-" + Guid.NewGuid().ToString("N");
            var definition = FirstLearningPack.Load() with { Key = key, ConceptKey = key };
            var pack = await publication.Install(definition, ct); publishedId = pack.Id;
            await publication.Review(pack.Id, pack.ContentDigest, "Synthetic backup test", "Disposable fixture-only review; no approval of the bundled educational content.", ct);
            await publication.Publish(pack.Id, pack.ContentDigest, ct);
            var draft = await publication.Install(definition with { Revision = 2 }, ct); draftId = draft.Id;
            var concept = await db.Set<Concept>().SingleAsync(x => x.Key == "value-reference-fixture", ct);
            var runtime = scope.ServiceProvider.GetRequiredService<LearningRuntime>();
            var started = await runtime.Start(owner.Id, Guid.NewGuid(), new SessionSetup(3, concept.Id, Types: [ExerciseType.MultipleChoice]), ct);
            var item = await db.Set<SessionItem>().Where(x => x.SessionId == started.SessionId).OrderBy(x => x.Position).FirstAsync(ct);
            var submitted = await runtime.ItemAction(owner.Id, started.SessionId, item.Id, started.ReceiptVersion, "attempts",
                new ItemCommand(Guid.NewGuid(), new Answer(["a"]), "Private saved reasoning"), ct);
            attemptId = submitted.OutcomeId;
            var attempt = await db.Set<LearningAttempt>().SingleAsync(x => x.Id == attemptId, ct);
            var job = new AssessmentJob { OwnerId = owner.Id, AttemptId = attempt.Id, ExerciseVersionId = item.ExerciseVersionId,
                OperationId = Guid.NewGuid(), State = AssessmentState.Running, LeaseUntil = DateTimeOffset.UtcNow.AddMinutes(5),
                CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow, NotBefore = DateTimeOffset.UtcNow };
            jobId = job.Id; db.Add(job);
            var goal = new LearningGoal { OwnerId = owner.Id, Intention = "Private restore goal" };
            db.Add(goal); goalId = goal.Id;
            originalStamp = (await db.Set<LoginAccount>().SingleAsync(x => x.Id == owner.Id, ct)).SecurityStamp!;
            await db.SaveChangesAsync(ct);
        }
        using var gate = fixture.Engine.Lock();
        var receipt = (await fixture.Engine.Create(false, ct))!;
        Assert.All(Directory.GetFiles(Path.Combine(fixture.Engine.Settings.Directory, receipt.Id)), f => Assert.Contains(Path.GetFileName(f), new[] { "receipt.json", "database.dump.age", "manifest.json.age" }));
        var plainReceipt = await File.ReadAllTextAsync(Path.Combine(fixture.Engine.Settings.Directory, receipt.Id, "receipt.json"), ct);
        Assert.DoesNotContain(owner.Email, plainReceipt); Assert.DoesNotContain(Password, plainReceipt); Assert.DoesNotContain("Private", plainReceipt);
        var verified = await fixture.Engine.Recover(receipt.Id, fixture.Identity, true, ct);
        await fixture.Engine.Record(new(true, "verified", Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, 0, receipt.Id));
        var recovered = await fixture.Engine.Recover(receipt.Id, fixture.Identity, false, ct);
        Assert.Equal("sensei_restore_" + receipt.Id, recovered.Database);
        try
        {
            await using (var target = BackupRecovery.Context(fixture.Engine.Database.ForDatabase(recovered.Database)))
            {
                Assert.NotEqual(originalStamp, (await target.Set<LoginAccount>().SingleAsync(x => x.Id == owner.Id, ct)).SecurityStamp);
                var goal = await target.Set<LearningGoal>().SingleAsync(x => x.Id == goalId, ct);
                Assert.Equal("Private restore goal", goal.Intention);
                Assert.Equal("Private saved reasoning", (await target.Set<LearningAttempt>().SingleAsync(x => x.Id == attemptId, ct)).Note);
                Assert.Equal(PublicationState.Published, (await target.Set<LearningPackVersion>().SingleAsync(x => x.Id == publishedId, ct)).State);
                Assert.Equal(PublicationState.Draft, (await target.Set<LearningPackVersion>().SingleAsync(x => x.Id == draftId, ct)).State);
                var job = await target.Set<AssessmentJob>().SingleAsync(x => x.Id == jobId, ct);
                Assert.Equal(AssessmentState.Cancelled, job.State); Assert.Null(job.LeaseUntil);
                Assert.Equal("RestoredBackupRequiresResubmission", job.FailureCode);
                Assert.All(await target.Set<CliGrant>().ToArrayAsync(ct), x => Assert.True(x.Revoked));
                Assert.True((await target.Set<MobileGrant>().SingleAsync(x => x.OwnerId == owner.Id, ct)).Revoked);
            }
            using var restored = new BackupFactory(fixture.Engine.Database.ForDatabase(recovered.Database));
            using var old = Client(restored, false); old.DefaultRequestHeaders.Add("Cookie", owner.Cookie);
            Assert.Equal(HttpStatusCode.Unauthorized, (await old.GetAsync("/api/v1/learning/goals", ct)).StatusCode);
            using var newA = Client(restored); using var newB = Client(restored);
            async Task Login(HttpClient client, string email)
            {
                await Csrf(client);
                Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password }, ct)).StatusCode);
            }
            await Login(newA, owner.Email); await Login(newB, other.Email);
            var ownGoals = await newA.GetFromJsonAsync<JsonElement>("/api/v1/learning/goals", ct);
            var otherGoals = await newB.GetFromJsonAsync<JsonElement>("/api/v1/learning/goals", ct);
            Assert.Contains(ownGoals.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == goalId);
            Assert.DoesNotContain(otherGoals.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == goalId);
            Assert.Equal(HttpStatusCode.OK, (await newA.GetAsync($"/api/v1/learning/attempts/{attemptId}", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await newB.GetAsync($"/api/v1/learning/attempts/{attemptId}", ct)).StatusCode);
            using var staleCli = Client(restored, false); staleCli.DefaultRequestHeaders.Authorization = new("Bearer", tokens.GetProperty("access_token").GetString());
            Assert.Equal(HttpStatusCode.Unauthorized, (await staleCli.GetAsync("/api/v1/agent/profile", ct)).StatusCode);
            var refresh = await staleCli.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
                { ["grant_type"] = "refresh_token", ["client_id"] = AgentOAuth.ClientId, ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()! }), ct);
            Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
            Assert.Equal("target_exists", (await Assert.ThrowsAsync<BackupException>(() => fixture.Engine.Recover(receipt.Id, fixture.Identity, false, ct))).Code);
            Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("/api/v1/learning/goals", ct)).StatusCode); // Source authentication was untouched.
            Assert.Equal(HttpStatusCode.OK, (await mobile.GetAsync("/api/v1/auth/me", ct)).StatusCode);
            if (Environment.GetEnvironmentVariable("SENSEI_BACKUP_TEST_REPORT") is { } reportPath)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
                await BackupJson.Write(reportPath, new { ok = true, receipt.Id, verified = true, restored = true,
                    accounts = 2, historyPreserved = true, contentPublicationPreserved = true, ownerIsolation = true,
                    oldSessionsRevoked = true, oldTokensRevoked = true, pendingJobsCancelled = true, sourceUnchanged = true }, ct);
            }
        }
        finally { await fixture.Engine.Database.DropDatabase(recovered.Database, CancellationToken.None); }
    }

    [BackupIntegrationFact]
    public async Task Encryption_integrity_schema_rotation_and_lock_failures_are_safe()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5)); var ct = timeout.Token;
        using var gate = fixture.Engine.Lock();
        Assert.Equal("backup_busy", Assert.Throws<BackupException>(() => fixture.Engine.Lock()).Code);
        var receipt = (await fixture.Engine.Create(false, ct))!;
        var wrongEngine = new BackupEngine(fixture.Engine.Settings with { RecipientFile = Path.Combine(fixture.Root, "wrong-recipient.txt") });
        var wrongIdentity = Path.Combine(fixture.Root, "keys", "wrong.agekey"); await wrongEngine.InitKey(wrongIdentity, ct);
        Assert.Equal("decryption_failed", (await Assert.ThrowsAsync<BackupException>(() => fixture.Engine.Recover(receipt.Id, wrongIdentity, true, ct))).Code);
        Assert.Equal("key_exists", (await Assert.ThrowsAsync<BackupException>(() => fixture.Engine.InitKey(fixture.Identity, ct))).Code);
        var directory = Path.Combine(fixture.Engine.Settings.Directory, receipt.Id);
        var manifestPath = Path.Combine(directory, "manifest.json.age");
        var encryptedManifest = await File.ReadAllBytesAsync(manifestPath, ct);
        await File.WriteAllBytesAsync(manifestPath, encryptedManifest[..^10], ct);
        Assert.Equal("backup_integrity_failed", (await Assert.ThrowsAsync<BackupException>(() => fixture.Engine.Recover(receipt.Id, fixture.Identity, true, ct))).Code);
        await File.WriteAllBytesAsync(manifestPath, encryptedManifest, ct);
        var dumpPath = Path.Combine(directory, "database.dump.age"); var originalDump = await File.ReadAllBytesAsync(dumpPath, ct);
        await File.WriteAllBytesAsync(dumpPath, originalDump[..^10], ct);
        // Even if the public checksum is rewritten, authenticated decryption rejects a truncated dump and removes its target DB.
        var changed = receipt with { Files = [new("database.dump.age", originalDump.Length - 10, Convert.ToHexString(SHA256.HashData(originalDump[..^10]))), receipt.Files[1]] };
        await BackupJson.Write(Path.Combine(directory, "receipt.json"), changed, ct);
        Assert.Equal("decryption_failed", (await Assert.ThrowsAsync<BackupException>(() => fixture.Engine.Recover(receipt.Id, fixture.Identity, true, ct))).Code);
        await File.WriteAllBytesAsync(dumpPath, originalDump, ct); await BackupJson.Write(Path.Combine(directory, "receipt.json"), receipt, ct);
        // Alter a decrypted manifest and re-encrypt it with a valid public key to exercise compatibility checks independently of ciphertext checksums.
        var decrypted = await Processes.Run(new(fixture.Engine.Settings.AgePath, ["-d", "-i", fixture.Identity, manifestPath], "decryption_failed"), null, ct);
        var manifest = JsonSerializer.Deserialize<BackupManifest>(decrypted, BackupJson.Options)!;
        var publicKey = (await File.ReadAllTextAsync(fixture.Engine.Settings.RecipientFile, ct)).Trim();
        var incompatible = await Processes.Run(new(fixture.Engine.Settings.AgePath, ["-r", publicKey], "encryption_failed"),
            JsonSerializer.SerializeToUtf8Bytes(manifest with { Migrations = ["future_migration"] }, BackupJson.Options), ct);
        await File.WriteAllBytesAsync(manifestPath, incompatible, ct);
        await BackupJson.Write(Path.Combine(directory, "receipt.json"), receipt with { Files = [receipt.Files[0], new("manifest.json.age", incompatible.Length, Convert.ToHexString(SHA256.HashData(incompatible)))] }, ct);
        Assert.Equal("schema_incompatible", (await Assert.ThrowsAsync<BackupException>(() => fixture.Engine.Recover(receipt.Id, fixture.Identity, false, ct))).Code);
        var mismatched = await Processes.Run(new(fixture.Engine.Settings.AgePath, ["-r", publicKey], "encryption_failed"),
            JsonSerializer.SerializeToUtf8Bytes(manifest with { Tables = manifest.Tables.Select((t, i) => i == 0 ? t with { Sha256 = new string('0', 64) } : t).ToArray() }, BackupJson.Options), ct);
        await File.WriteAllBytesAsync(manifestPath, mismatched, ct);
        await BackupJson.Write(Path.Combine(directory, "receipt.json"), receipt with { Files = [receipt.Files[0], new("manifest.json.age", mismatched.Length, Convert.ToHexString(SHA256.HashData(mismatched)))] }, ct);
        Assert.Equal("restored_data_mismatch", (await Assert.ThrowsAsync<BackupException>(() => fixture.Engine.Recover(receipt.Id, fixture.Identity, true, ct))).Code);
        await File.WriteAllBytesAsync(manifestPath, encryptedManifest, ct); await BackupJson.Write(Path.Combine(directory, "receipt.json"), receipt, ct);
        var foreign = Path.Combine(fixture.Engine.Settings.Directory, "foreign"); Directory.CreateDirectory(foreign); await File.WriteAllTextAsync(Path.Combine(foreign, "keep.txt"), "Do not delete", ct);
        await fixture.Engine.Create(false, ct); await fixture.Engine.Create(false, ct);
        Assert.False(Directory.Exists(directory)); Assert.True(File.Exists(Path.Combine(foreign, "keep.txt")));
        Assert.Null(await fixture.Engine.Create(true, ct));
        await using var admin = await fixture.Engine.Database.Open("postgres", ct);
        Assert.Equal(0L, (long)(await new NpgsqlCommand("SELECT count(*) FROM pg_database WHERE datname LIKE 'sensei_verify_%'", admin).ExecuteScalarAsync(ct))!);
        var unavailable = new BackupEngine(fixture.Engine.Settings with { Container = "sensei-container-does-not-exist" });
        await Assert.ThrowsAsync<BackupException>(() => unavailable.Create(false, ct));
    }

    [BackupIntegrationFact]
    public async Task Concurrent_writes_share_the_dump_snapshot_and_interrupted_writes_leave_no_successful_copy()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var ct = timeout.Token;
        using var gate = fixture.Engine.Lock();
        await using (var source = await fixture.Engine.Database.Open(null, ct))
            await new NpgsqlCommand("CREATE TABLE IF NOT EXISTS public.backup_concurrency_probe (id integer PRIMARY KEY, value integer NOT NULL); INSERT INTO public.backup_concurrency_probe VALUES (1,0) ON CONFLICT DO NOTHING", source).ExecuteNonQueryAsync(ct);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var writer = Task.Run(async () =>
        {
            await using var connection = await fixture.Engine.Database.Open(null, stop.Token);
            try
            {
                while (!stop.IsCancellationRequested)
                { await new NpgsqlCommand("UPDATE public.backup_concurrency_probe SET value=value+1 WHERE id=1", connection).ExecuteNonQueryAsync(stop.Token); await Task.Delay(5, stop.Token); }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }, CancellationToken.None);
        BackupReceipt receipt;
        try { receipt = (await fixture.Engine.Create(false, ct))!; }
        finally { stop.Cancel(); await writer; }
        await fixture.Engine.Recover(receipt.Id, fixture.Identity, true, ct);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Engine.Create(false, cancelled.Token));
        var brokenRecipient = new BackupEngine(fixture.Engine.Settings with { RecipientFile = Path.Combine(fixture.Root, "invalid-recipient.txt") });
        await File.WriteAllTextAsync(brokenRecipient.Settings.RecipientFile, "not an age key", ct);
        Assert.Equal("recipient_invalid", (await Assert.ThrowsAsync<BackupException>(() => brokenRecipient.Create(false, ct))).Code);
    }

    [BackupIntegrationFact]
    public async Task Interrupted_snapshot_is_marked_incomplete_and_does_not_rotate_completed_copies()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var ct = timeout.Token;
        using var gate = fixture.Engine.Lock();
        var prior = (await fixture.Engine.Create(false, ct))!;
        var before = Directory.GetDirectories(fixture.Engine.Settings.Directory, ".partial-*").ToHashSet();
        // A conflicting table lock keeps the fingerprint read open until cancellation.
        await using var blocker = await fixture.Engine.Database.Open(null, ct);
        await using var tx = await blocker.BeginTransactionAsync(ct);
        await new NpgsqlCommand("LOCK TABLE public.\"__EFMigrationsHistory\" IN ACCESS EXCLUSIVE MODE", blocker, tx).ExecuteNonQueryAsync(ct);
        using var interrupted = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var copy = fixture.Engine.Create(false, interrupted.Token);
        string? pending = null;
        while (pending is null && !copy.IsCompleted)
        {
            pending = Directory.GetDirectories(fixture.Engine.Settings.Directory, ".partial-*").FirstOrDefault(p => !before.Contains(p));
            await Task.Delay(10, ct);
        }
        Assert.NotNull(pending);
        interrupted.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => copy);
        Assert.True(File.Exists(Path.Combine(pending!, "failure.json")));
        Assert.False(File.Exists(Path.Combine(pending!, "receipt.json")));
        Assert.True(Directory.Exists(Path.Combine(fixture.Engine.Settings.Directory, prior.Id)));
        await tx.RollbackAsync(ct);
    }

    [BackupIntegrationFact]
    public async Task Another_branch_can_be_backed_up_and_verified_but_cannot_be_prepared_by_the_wrong_build()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var ct = timeout.Token;
        using var gate = fixture.Engine.Lock();
        const string migration = "20990101000000_OtherBranchFixture";
        await using var source = await fixture.Engine.Database.Open(null, ct);
        await using (var insert = new NpgsqlCommand("INSERT INTO public.\"__EFMigrationsHistory\" (\"MigrationId\",\"ProductVersion\") VALUES (@id,'10.0.12')", source))
        { insert.Parameters.AddWithValue("id", migration); await insert.ExecuteNonQueryAsync(ct); }
        try
        {
            var copy = (await fixture.Engine.Create(false, ct))!;
            await fixture.Engine.Recover(copy.Id, fixture.Identity, true, ct);
            Assert.Equal("schema_incompatible", (await Assert.ThrowsAsync<BackupException>(() => fixture.Engine.Recover(copy.Id, fixture.Identity, false, ct))).Code);
        }
        finally
        {
            await using var delete = new NpgsqlCommand("DELETE FROM public.\"__EFMigrationsHistory\" WHERE \"MigrationId\"=@id", source);
            delete.Parameters.AddWithValue("id", migration); await delete.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
