using System.Data.Common;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;
using Xunit.Abstractions;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class LibraryPerformanceTests(PostgreSqlFixture fixture, ITestOutputHelper output)
{
    [Fact]
    public async Task Measure_profile_reads()
    {
        if (Environment.GetEnvironmentVariable("SENSEI_MEASURE_PROFILE") != "1") return;
        using var factory = fixture.CreateFactory();
        var probe = new ReadProbe();
        using var measured = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<SenseiDbContext>(options => options.AddInterceptors(probe))));
        using var client = measured.CreateClient();
        await using var scope = measured.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var now = DateTimeOffset.UtcNow;
        var user = UserAccount.Create($"measure-{Guid.NewGuid():N}@test.local", "Reader", "en", "en", "UTC", now);
        db.Add(user);
        var concepts = Enumerable.Range(0, 500).Select(i => Concept.Create($"measure-{Guid.NewGuid():N}",
            $"Topic {i}", "Profile measurement", "en", ConceptDifficulty.Beginner, now)).ToArray();
        db.AddRange(concepts);
        for (var i = 0; i < 2000; i++)
        {
            var run = new PracticeRun { OwnerId = user.Id, CreatedAt = now.AddSeconds(-i), DefinitionJson = """{"title":"Example"}""" };
            db.Add(run);
            db.Add(new PracticeEvidence { OwnerId = user.Id, ConceptId = concepts[i % 100].Id, RunId = run.Id,
                Family = $"family-{i / 100 % 10}", Score = i % 2, Weight = 1, ReceivedAt = run.CreatedAt });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        client.DefaultRequestHeaders.Add("X-Owner-Id", user.Id.ToString());
        foreach (var suffix in new[] { "", "?view=dashboard", "?view=header" })
        {
            for (var i = 0; i < 6; i++)
            {
                probe.Reset();
                var start = GC.GetTotalAllocatedBytes();
                var watch = Stopwatch.StartNew();
                var bytes = await client.GetByteArrayAsync("/api/v1/profile" + suffix);
                watch.Stop();
                output.WriteLine($"PROFILE {suffix} run={i} ms={watch.Elapsed.TotalMilliseconds:F1} bytes={bytes.Length} allocated={GC.GetTotalAllocatedBytes() - start} queries={probe.Queries} json={probe.LargeJsonColumns}");
            }
        }
    }

    [Fact]
    public async Task Measure_published_catalogue_reads()
    {
        if (Environment.GetEnvironmentVariable("SENSEI_MEASURE_LIBRARY") != "1") return;
        using var factory = fixture.CreateFactory();
        var probe = new ReadProbe();
        using var measured = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<SenseiDbContext>(options => options.AddInterceptors(probe))));
        using var client = measured.CreateClient();
        client.DefaultRequestHeaders.Add("X-Owner-Id", Guid.NewGuid().ToString());
        var runs = new List<object>();
        for (var run = 0; run < 3; run++)
        {
            probe.Reset();
            var watch = Stopwatch.StartNew();
            string? cursor = null; var count = 0; var pages = 0;
            do
            {
                var url = "/api/v1/learning/topics?limit=100" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
                using var response = await client.GetAsync(url); response.EnsureSuccessStatusCode();
                var page = await response.Content.ReadFromJsonAsync<JsonElement>();
                count += page.GetProperty("items").GetArrayLength(); pages++;
                cursor = page.GetProperty("nextCursor").GetString();
            } while (cursor is not null);
            var topicMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            using var cards = await client.GetAsync("/api/v1/learning/reading-materials/"); cards.EnsureSuccessStatusCode();
            var bytes = await cards.Content.ReadAsByteArrayAsync();
            runs.Add(new { run, topics = count, pages, topicMs, cardsMs = watch.Elapsed.TotalMilliseconds, cardBytes = bytes.Length,
                queries = probe.Queries, largeJsonResultColumns = probe.LargeJsonColumns });
        }
        output.WriteLine("LIBRARY_MEASUREMENTS=" + JsonSerializer.Serialize(runs));
    }

    internal sealed class ReadProbe : DbCommandInterceptor
    {
        public int Queries { get; private set; }
        public int LargeJsonColumns { get; private set; }
        public void Reset() { Queries = 0; LargeJsonColumns = 0; }
        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            Queries++;
            LargeJsonColumns += Enumerable.Range(0, result.FieldCount).Count(i => result.GetName(i) is "blocks_json" or "definition_json" or "prompt_json");
            return ValueTask.FromResult(result);
        }
    }
}
