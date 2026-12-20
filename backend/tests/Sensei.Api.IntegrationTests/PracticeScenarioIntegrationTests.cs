using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.AccountLinks;
using Sensei.Host.Integrations;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

[Collection(PostgreSqlCollection.Name)]
public sealed class PracticeScenarioIntegrationTests(PostgreSqlFixture fixture)
{
    [Fact]
    public void Built_in_chapter_practice_is_distinct_assessed_and_localized()
    {
        var english = PracticeCatalogue.All("en");
        var russian = PracticeCatalogue.All("ru").ToDictionary(s => s.Key);
        Assert.Equal(53, english.Length);
        Assert.Equal(53, english.Select(s => s.Key).Distinct().Count());
        Assert.Equal(53, english.Select(s => s.ConceptKey).Distinct().Count());
        Assert.Equal(53, russian.Count);
        foreach (var task in english)
        {
            var translated = russian[task.Key];
            Assert.Equal(task.ConceptKey, translated.ConceptKey);
            Assert.Equal(task.Revision, translated.Revision);
            Assert.All(new[] {task, translated}, scenario =>
            {
                Assert.False(string.IsNullOrWhiteSpace(scenario.Title));
                Assert.Contains(scenario.Steps, step => step.Phase == "transfer");
            });
        }
    }

    [Fact]
    public async Task Catalogue_identifies_programs_and_draft_deletion_checks_the_version()
    {
        var owner = await Owner();
        using var factory = fixture.CreateFactory();
        using var client = Client(factory, owner);
        var cards = await client.GetFromJsonAsync<System.Text.Json.JsonElement[]>("/api/v1/practice/scenarios?locale=en");
        foreach (var program in ChapterPrograms.All)
        {
            var card = Assert.Single(cards!, c => c.GetProperty("key").GetString() == program.Key);
            Assert.True(card.GetProperty("requiresCompiler").GetBoolean());
            Assert.Equal("code", card.GetProperty("format").GetString());
            Assert.Equal("csharp", card.GetProperty("courseKey").GetString());
        }
        var run = await Read(await client.PostAsJsonAsync("/api/v1/practice/runs",
            new PracticeRuntime.PracticeStart(Guid.NewGuid(), "cs-greeting", "en")));
        var path = "/api/v1/practice/runs/" + run.Id;
        var restored = await Read(await client.GetAsync(path));
        Assert.Equal(run.Current.Options, restored.Current.Options);
        async Task<HttpStatusCode> Delete(int version)
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, path);
            request.Headers.TryAddWithoutValidation("If-Match", "\"" + HttpContract.VersionToken(version) + "\"");
            return (await client.SendAsync(request)).StatusCode;
        }
        Assert.Equal(HttpStatusCode.PreconditionFailed, await Delete(run.Version+1));
        Assert.Equal(HttpStatusCode.NoContent, await Delete(run.Version));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }

    public static IEnumerable<object[]> ChapterKeys => ChapterPrograms.All.Select(c => new object[]{ c.Key });
    [Theory]
    [MemberData(nameof(ChapterKeys))]
    public async Task Chapter_preview_then_grade_in_docker(string key)
    {
        if (Environment.GetEnvironmentVariable("SENSEI_TEST_CHAPTER_IMAGE")!="1") return;
        var program=ChapterPrograms.All.Single(c=>c.Key==key);
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),key,"en")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal(program.Starter,run.Current.State.Answer.Source);
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        async Task Check(string path,bool pass)
        {
            using var req=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/practice/runs/{run.Id}/{path}");
            req.Headers.TryAddWithoutValidation("If-Match",$"\"{HttpContract.VersionToken(run.Version)}\"");
            var response=await c.SendAsync(req);
            var body=await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode,body);
            var jobId=System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
            for(int i=0;i<120;i++)
            {
                var job=await db.Set<PracticeCodeJob>().AsNoTracking().SingleAsync(x=>x.Id==jobId);
                if(job.State is "Completed" or "Failed"){Assert.True(job.Passed==pass,job.Output);return;}
                await Task.Delay(500);
            }
            Assert.Fail("Worker timeout");
        }
        await Check("code-preview",false);
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Source:program.Reference))));
        await Check("code-tests",true);
        for(int i=0;i<40 && !run.Current.State.Submitted;i++)
        {
            await Task.Delay(250);
            run=await Read(await c.GetAsync($"/api/v1/practice/runs/{run.Id}"));
        }
        Assert.True(run.Current.State.Correct);
        var result=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(1,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Fact]
    public async Task Slot_preview_then_grade_in_docker()
    {
        if (Environment.GetEnvironmentVariable("SENSEI_TEST_CANCEL_IMAGE")!="1") return;
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"dotnet-cancellation","en")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"zero"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal(SlotCancellation.Starter,run.Current.State.Answer.Source);
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        async Task Check(string path,bool pass)
        {
            using var req=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/practice/runs/{run.Id}/{path}");
            req.Headers.TryAddWithoutValidation("If-Match",$"\"{HttpContract.VersionToken(run.Version)}\"");
            var response=await c.SendAsync(req);
            var body=await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode,body);
            var jobId=System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
            for(int i=0;i<120;i++)
            {
                var job=await db.Set<PracticeCodeJob>().AsNoTracking().SingleAsync(x=>x.Id==jobId);
                if(job.State is "Completed" or "Failed"){Assert.True(job.Passed==pass,job.Output);return;}
                await Task.Delay(500);
            }
            Assert.Fail("Worker timeout");
        }
        await Check("code-preview",false);
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Source:SlotCancellation.Reference))));
        await Check("code-tests",true);
        for(int i=0;i<40 && !run.Current.State.Submitted;i++)
        {
            await Task.Delay(250);
            run=await Read(await c.GetAsync($"/api/v1/practice/runs/{run.Id}"));
        }
        Assert.True(run.Current.State.Correct);
        var result=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(1,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Fact]
    public async Task Orders_preview_then_grade_in_docker()
    {
        if (Environment.GetEnvironmentVariable("SENSEI_TEST_EF_IMAGE")!="1") return;
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"ef-orders","ru")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"nine"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal(EfOrders.Starter,run.Current.State.Answer.Source);
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        async Task Check(string path,bool pass)
        {
            using var req=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/practice/runs/{run.Id}/{path}");
            req.Headers.TryAddWithoutValidation("If-Match",$"\"{HttpContract.VersionToken(run.Version)}\"");
            var response=await c.SendAsync(req);
            var body=await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode,body);
            var jobId=System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
            for(int i=0;i<120;i++)
            {
                var job=await db.Set<PracticeCodeJob>().AsNoTracking().SingleAsync(x=>x.Id==jobId);
                if(job.State is "Completed" or "Failed"){Assert.True(job.Passed==pass,job.Output);return;}
                await Task.Delay(500);
            }
            Assert.Fail("Worker timeout");
        }
        await Check("code-preview",false);
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Source:EfOrders.Reference))));
        await Check("code-tests",true);
        for(int i=0;i<40 && !run.Current.State.Submitted;i++)
        {
            await Task.Delay(250);
            run=await Read(await c.GetAsync($"/api/v1/practice/runs/{run.Id}"));
        }
        Assert.True(run.Current.State.Correct);
        var result=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(1,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    private async Task<Guid> Owner()
    {
        using var factory=fixture.CreateFactory();await using var scope=factory.Services.CreateAsyncScope();var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var owner=UserAccount.Create($"practice-{Guid.NewGuid():N}@test.local","Practice","en","en","UTC",DateTimeOffset.UtcNow);db.Add(owner);
        foreach(var def in PracticeCatalogue.All("en"))
            if(!await db.Set<Concept>().AnyAsync(x=>x.Key==def.ConceptKey))db.Add(Concept.Create(def.ConceptKey,def.Title,def.Description,"en",ConceptDifficulty.Beginner,DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();return owner.Id;
    }
    private static HttpClient Client(SenseiWebApplicationFactory factory,Guid owner) {var c=factory.CreateClient();c.DefaultRequestHeaders.Add("X-Owner-Id",owner.ToString());return c;}
    private static async Task<PracticeRunView> Read(HttpResponseMessage response) { var body=await response.Content.ReadAsStringAsync();Assert.True(response.IsSuccessStatusCode,body);return System.Text.Json.JsonSerializer.Deserialize<PracticeRunView>(body,PracticePolicy.Json)!; }
    private static Task<HttpResponseMessage> Send(HttpClient c,PracticeRunView run,PracticeCommand command,int? version=null)
    {var request=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/practice/runs/{run.Id}/commands"){Content=JsonContent.Create(command)};request.Headers.TryAddWithoutValidation("If-Match",$"\"{HttpContract.VersionToken(version??run.Version)}\"");return c.SendAsync(request);}
    [Theory]
    [InlineData("ru","absolute|20|chain",true)]
    [InlineData("en","relative|20|chain",true)]
    [InlineData("ru","freeze|20|chain",false)]
    public async Task Deadline_counts_queue_and_return(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"network-deadline",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"work"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("deadline-policy",run.Current.Kind);
        Assert.False(DeadlineChain.Run("reset|20|chain",false)[1].Passed);
        Assert.False(DeadlineChain.Run("relative|40|chain",false)[0].Passed);
        Assert.False(DeadlineChain.Run("absolute|0|chain",false)[1].Passed);
        Assert.False(DeadlineChain.Run("absolute|20|local",true)[3].Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/deadline-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","404|change|204|204",true)]
    [InlineData("en","404|unique|204|204",true)]
    [InlineData("ru","404|always|204|204",false)]
    public async Task BookEndpoint_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"book-endpoint",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("book-endpoint-policy",run.Current.Kind);
        Assert.Contains(BookEndpoint.Run("200|always|200|404",true), t=>!t.Passed);
        Assert.Contains(BookEndpoint.Run("404|always|204|204",true), t=>!t.Passed);
        Assert.Contains(BookEndpoint.Run("404|skip|204|204",true), t=>!t.Passed);
        Assert.Contains(BookEndpoint.Run("404|change|204|404",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/book-endpoint-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","12|archive|15|exclude",true)]
    [InlineData("en","10|both|14|include",true)]
    [InlineData("ru","12|local|14|include",false)]
    public async Task RestoreLedger_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"restore-orders",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("restore-orders-policy",run.Current.Kind);
        Assert.Contains(RestoreLedger.Run("16|local|15|include",true), t=>!t.Passed);
        Assert.Contains(RestoreLedger.Run("12|local|14|include",true), t=>!t.Passed);
        Assert.Contains(RestoreLedger.Run("10|archive|14|exclude",true), t=>!t.Passed);
        Assert.Contains(RestoreLedger.Run("12|archive|15|include",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/restore-orders-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","reset|patch|add|keep",true)]
    [InlineData("en","keep|split|add|unstage",true)]
    [InlineData("ru","reset|all|add|keep",false)]
    public async Task ReleaseIndex_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"git-index",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("git-index-policy",run.Current.Kind);
        Assert.Contains(ReleaseIndex.Run("keep|all|add|keep",true), t=>!t.Passed);
        Assert.Contains(ReleaseIndex.Run("reset|all|add|keep",true), t=>!t.Passed);
        Assert.Contains(ReleaseIndex.Run("keep|patch|add|unstage",true), t=>!t.Passed);
        Assert.Contains(ReleaseIndex.Run("reset|discard|add|keep",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/git-index-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","pair|src|runtime",true)]
    [InlineData("en","split|src|runtime",true)]
    [InlineData("ru","all|src|runtime",false)]
    public async Task LayerBuild_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"docker-layers",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("docker-layers-policy",run.Current.Kind);
        Assert.Contains(LayerBuild.Run("all|all|sdk",true), t=>!t.Passed);
        Assert.Contains(LayerBuild.Run("all|src|runtime",true), t=>!t.Passed);
        Assert.Contains(LayerBuild.Run("pair|all|runtime",true), t=>!t.Passed);
        Assert.Contains(LayerBuild.Run("project|src|runtime",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/docker-layers-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","keep|loop|error",true)]
    [InlineData("en","byte|loop|error",true)]
    [InlineData("ru","keep|once|error",false)]
    public async Task StreamDecoder_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"stream-frames",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("stream-frames-policy",run.Current.Kind);
        Assert.Contains(StreamDecoder.Run("drop|once|ignore",true), t=>!t.Passed);
        Assert.Contains(StreamDecoder.Run("keep|once|error",true), t=>!t.Passed);
        Assert.Contains(StreamDecoder.Run("drop|loop|error",true), t=>!t.Passed);
        Assert.Contains(StreamDecoder.Run("keep|loop|ignore",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/stream-frames-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","49:7|50:3|99:3|100:0",true)]
    [InlineData("en","100:0|99:3|50:3|49:7",true)]
    [InlineData("ru","49:7|50:3|99:3|100:3",false)]
    public async Task BoundarySuite_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"fee-tests",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("fee-tests-policy",run.Current.Kind);
        Assert.Contains(BoundarySuite.Run("0:7|25:7|75:3|150:0",true), t=>!t.Passed);
        Assert.Contains(BoundarySuite.Run("49:7|50:3|99:3|100:3",true), t=>!t.Passed);
        Assert.Contains(BoundarySuite.Run("49:7|50:3|98:3|100:0",true), t=>!t.Passed);
        Assert.Contains(BoundarySuite.Run("49:7|51:3|99:3|100:0",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/fee-tests-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","0,2:AB|4,2:E|5,2:-|ids",true)]
    [InlineData("en","6,1:-|3,3:DE|0,3:ABC|ids",true)]
    [InlineData("ru","0,2:AB|4,2:E|5,2:-|snapshot",false)]
    public async Task ApiContract_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"paging-contract",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("paging-contract-policy",run.Current.Kind);
        Assert.Contains(ApiContract.Run("0,2:AB|1,2:BC|2,2:CD|snapshot",true), t=>!t.Passed);
        Assert.Contains(ApiContract.Run("0,2:AB|4,2:E|5,2:-|snapshot",true), t=>!t.Passed);
        Assert.Contains(ApiContract.Run("0,2:AB|4,1:E|5,2:-|ids",true), t=>!t.Passed);
        Assert.Contains(ApiContract.Run("0,2:AB|4,2:E|3,3:DE|ids",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/paging-contract-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","3|3|wait",true)]
    [InlineData("en","3|6|wait",true)]
    [InlineData("ru","4|6|wait",false)]
    public async Task WorkerQuota_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"bulkhead-pool",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("bulkhead-pool-policy",run.Current.Kind);
        Assert.Contains(WorkerQuota.Run("6|6|wait",true), t=>!t.Passed);
        Assert.Contains(WorkerQuota.Run("4|6|wait",true), t=>!t.Passed);
        Assert.Contains(WorkerQuota.Run("2|6|wait",true), t=>!t.Passed);
        Assert.Contains(WorkerQuota.Run("3|3|drop",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/bulkhead-pool-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","active|same|or|today",true)]
    [InlineData("en","active|same|fallback|today",true)]
    [InlineData("ru","known|same|or|today",false)]
    public async Task RosterAccess_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"roster-access",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("roster-access-policy",run.Current.Kind);
        Assert.Contains(RosterAccess.Run("active|same|role|any",true), t=>!t.Passed);
        Assert.Contains(RosterAccess.Run("known|same|or|today",true), t=>!t.Passed);
        Assert.Contains(RosterAccess.Run("active|known|or|today",true), t=>!t.Passed);
        Assert.Contains(RosterAccess.Run("active|same|or|any",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/roster-access-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","new|paid|cancel|refund",true)]
    [InlineData("en","new|paid|auto|auto",true)]
    [InlineData("ru","any|paid|cancel|refund",false)]
    public async Task OrderMachine_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"order-transitions",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("order-transitions-policy",run.Current.Kind);
        Assert.Contains(OrderMachine.Run("any|paid|cancel|cancel",true), t=>!t.Passed);
        Assert.Contains(OrderMachine.Run("any|paid|cancel|refund",true), t=>!t.Passed);
        Assert.Contains(OrderMachine.Run("new|open|cancel|refund",true), t=>!t.Passed);
        Assert.Contains(OrderMachine.Run("new|paid|refund|refund",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/order-transitions-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","request|summary|summary",true)]
    [InlineData("en","series|summary|summary",true)]
    [InlineData("ru","person|summary|summary",false)]
    public async Task LogProjection_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"safe-log",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("safe-log-policy",run.Current.Kind);
        Assert.Contains(LogProjection.Run("person|summary|detail",true), t=>!t.Passed);
        Assert.Contains(LogProjection.Run("person|summary|summary",true), t=>!t.Passed);
        Assert.Contains(LogProjection.Run("request|summary|detail",true), t=>!t.Passed);
        Assert.Contains(LogProjection.Run("event|summary|summary",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/safe-log-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","app=shop|role=api|lane=stable",true)]
    [InlineData("en","service=shop-api|lane=stable|-",true)]
    [InlineData("ru","app=shop|role=api|-",false)]
    public async Task ServiceMatch_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"service-match",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("service-match-policy",run.Current.Kind);
        Assert.Contains(ServiceMatch.Run("app=shop|version=v1|-",true), t=>!t.Passed);
        Assert.Contains(ServiceMatch.Run("app=shop|role=api|-",true), t=>!t.Passed);
        Assert.Contains(ServiceMatch.Run("service=shop-api|lane=stable|version=v1",true), t=>!t.Passed);
        Assert.Contains(ServiceMatch.Run("role=api|lane=stable|-",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/service-match-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","eu.order.#|*.order.paid",true)]
    [InlineData("en","eu.order.*.#|*.order.paid",true)]
    [InlineData("ru","eu.order.*|*.order.paid",false)]
    public async Task TopicBinding_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"topic-routing",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("topic-routing-policy",run.Current.Kind);
        Assert.Contains(TopicBinding.Run("eu.order.*|eu.order.paid",true), t=>!t.Passed);
        Assert.Contains(TopicBinding.Run("eu.order.*|*.order.paid",true), t=>!t.Passed);
        Assert.Contains(TopicBinding.Run("eu.order.#|#.order.paid",true), t=>!t.Passed);
        Assert.Contains(TopicBinding.Run("eu.#|*.order.paid",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/topic-routing-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","42|93|7|upsert",true)]
    [InlineData("en","42|93|7|unique",true)]
    [InlineData("ru","45|93|7|unique",false)]
    public async Task OffsetCursor_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"offset-cursor",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("offset-cursor-policy",run.Current.Kind);
        Assert.Contains(OffsetCursor.Run("45|92|10|append",true), t=>!t.Passed);
        Assert.Contains(OffsetCursor.Run("45|93|7|unique",true), t=>!t.Passed);
        Assert.Contains(OffsetCursor.Run("42|92|7|upsert",true), t=>!t.Passed);
        Assert.Contains(OffsetCursor.Run("42|93|7|append",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/offset-cursor-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","key|service|remove",true)]
    [InlineData("en","key|waiters|remove",true)]
    [InlineData("ru","global|service|remove",false)]
    public async Task MissCoordination_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"stampede",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("stampede-policy",run.Current.Kind);
        Assert.Contains(MissCoordination.Run("none|caller|keep",true), t=>!t.Passed);
        Assert.Contains(MissCoordination.Run("global|service|remove",true), t=>!t.Passed);
        Assert.Contains(MissCoordination.Run("key|caller|remove",true), t=>!t.Passed);
        Assert.Contains(MissCoordination.Run("key|service|keep",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/stampede-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","tuple|last|strict",true)]
    [InlineData("en","expanded|last|strict",true)]
    [InlineData("ru","time|last|strict",false)]
    public async Task PageCursor_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"cursor-feed",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("cursor-feed-policy",run.Current.Kind);
        Assert.Contains(PageCursor.Run("offset|last|strict",true), t=>!t.Passed);
        Assert.Contains(PageCursor.Run("time|last|strict",true), t=>!t.Passed);
        Assert.Contains(PageCursor.Run("tuple|first|strict",true), t=>!t.Passed);
        Assert.Contains(PageCursor.Run("tuple|last|inclusive",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/cursor-feed-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","p95|200|1|and",true)]
    [InlineData("en","ratio|200|1|and",true)]
    [InlineData("ru","mean|200|1|and",false)]
    public async Task TailBudget_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"tail-budget",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("tail-budget-policy",run.Current.Kind);
        Assert.Contains(TailBudget.Run("mean|200|1|or",true), t=>!t.Passed);
        Assert.Contains(TailBudget.Run("mean|200|1|and",true), t=>!t.Passed);
        Assert.Contains(TailBudget.Run("p95|200|1|or",true), t=>!t.Passed);
        Assert.Contains(TailBudget.Run("p95|200|0|and",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/tail-budget-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","group|group|left|all",true)]
    [InlineData("en","scalar|scalar|left|all",true)]
    [InlineData("ru","raw|raw|left|all",false)]
    public async Task InvoiceRows_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"invoice-totals",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("invoice-totals-policy",run.Current.Kind);
        Assert.Contains(InvoiceRows.Run("raw|raw|inner|all",true), t=>!t.Passed);
        Assert.Contains(InvoiceRows.Run("raw|raw|left|all",true), t=>!t.Passed);
        Assert.Contains(InvoiceRows.Run("group|group|inner|all",true), t=>!t.Passed);
        Assert.Contains(InvoiceRows.Run("raw|raw|left|distinct",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/invoice-totals-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","full|none|required",true)]
    [InlineData("en","id|full|required",true)]
    [InlineData("ru","id|none|required",false)]
    public async Task OrderKeys_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"order-keys",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("order-keys-policy",run.Current.Kind);
        Assert.Contains(OrderKeys.Run("id|sku|nullable",true), t=>!t.Passed);
        Assert.Contains(OrderKeys.Run("id|none|required",true), t=>!t.Passed);
        Assert.Contains(OrderKeys.Run("id|short|required",true), t=>!t.Passed);
        Assert.Contains(OrderKeys.Run("id|full|nullable",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/order-keys-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","null|positive|required",true)]
    [InlineData("en","null|positive|fallback",true)]
    [InlineData("ru","null|any|required",false)]
    public async Task AmountConstraint_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"amount-rule",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("amount-rule-policy",run.Current.Kind);
        Assert.Contains(AmountConstraint.Run("null|positive|positive",true), t=>!t.Passed);
        Assert.Contains(AmountConstraint.Run("null|any|required",true), t=>!t.Passed);
        Assert.Contains(AmountConstraint.Run("required|positive|required",true), t=>!t.Passed);
        Assert.Contains(AmountConstraint.Run("null|nonnegative|fallback",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/amount-rule-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","opened|conflict|output",true)]
    [InlineData("en","opened|conflict|locked",true)]
    [InlineData("ru","fresh|conflict|output",false)]
    public async Task RowRevision_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"row-revision",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("row-revision-policy",run.Current.Kind);
        Assert.Contains(RowRevision.Run("fresh|retry|plus",true), t=>!t.Passed);
        Assert.Contains(RowRevision.Run("fresh|conflict|output",true), t=>!t.Passed);
        Assert.Contains(RowRevision.Run("opened|retry|output",true), t=>!t.Passed);
        Assert.Contains(RowRevision.Run("opened|conflict|plus",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/row-revision-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","open|before|rollback",true)]
    [InlineData("en","lease|before|rollback",true)]
    [InlineData("ru","first|before|rollback",false)]
    public async Task ForeignSwitch_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"sqlite-links",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("sqlite-links-policy",run.Current.Kind);
        Assert.Contains(ForeignSwitch.Run("first|inside|ignore",true), t=>!t.Passed);
        Assert.Contains(ForeignSwitch.Run("first|before|rollback",true), t=>!t.Passed);
        Assert.Contains(ForeignSwitch.Run("lease|inside|rollback",true), t=>!t.Passed);
        Assert.Contains(ForeignSwitch.Run("open|before|ignore",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/sqlite-links-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","pre|line|product|store",true)]
    [InlineData("en","post|line|product|store",true)]
    [InlineData("ru","pre|doc|product|store",false)]
    public async Task RevenuePipe_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"revenue-pipe",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("revenue-pipe-policy",run.Current.Kind);
        Assert.Contains(RevenuePipe.Run("pre|doc|price|store",true), t=>!t.Passed);
        Assert.Contains(RevenuePipe.Run("pre|doc|product|store",true), t=>!t.Passed);
        Assert.Contains(RevenuePipe.Run("pre|line|price|store",true), t=>!t.Passed);
        Assert.Contains(RevenuePipe.Run("off|line|product|store",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/revenue-pipe-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","tx|tx|last|rollback",true)]
    [InlineData("en","tx|tx|last|dispose",true)]
    [InlineData("ru","auto|tx|last|rollback",false)]
    public async Task LocalTransaction_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"ado-transfer",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("ado-transfer-policy",run.Current.Kind);
        Assert.Contains(LocalTransaction.Run("tx|auto|first|open",true), t=>!t.Passed);
        Assert.Contains(LocalTransaction.Run("auto|tx|last|rollback",true), t=>!t.Passed);
        Assert.Contains(LocalTransaction.Run("tx|auto|last|dispose",true), t=>!t.Passed);
        Assert.Contains(LocalTransaction.Run("tx|tx|first|rollback",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/ado-transfer-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","factory|valid|using",true)]
    [InlineData("en","scope|valid|using",true)]
    [InlineData("ru","shared|valid|using",false)]
    public async Task ScopedImport_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"ef-import",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("ef-import-policy",run.Current.Kind);
        Assert.Contains(ScopedImport.Run("shared|row|success",true), t=>!t.Passed);
        Assert.Contains(ScopedImport.Run("shared|valid|using",true), t=>!t.Passed);
        Assert.Contains(ScopedImport.Run("factory|row|using",true), t=>!t.Passed);
        Assert.Contains(ScopedImport.Run("scope|valid|success",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/ef-import-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","dto|enabled|save",true)]
    [InlineData("en","detached|enabled|save",true)]
    [InlineData("ru","tracked|enabled|save",false)]
    public async Task TrackedPreview_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"ef-preview",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("ef-preview-policy",run.Current.Kind);
        Assert.Contains(TrackedPreview.Run("tracked|disabled|save",true), t=>!t.Passed);
        Assert.Contains(TrackedPreview.Run("tracked|enabled|save",true), t=>!t.Passed);
        Assert.Contains(TrackedPreview.Run("dto|disabled|save",true), t=>!t.Passed);
        Assert.Contains(TrackedPreview.Run("detached|enabled|skip",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/ef-preview-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","decimal|total|away|fixed",true)]
    [InlineData("en","mills|total|away|fixed",true)]
    [InlineData("ru","decimal|each|away|fixed",false)]
    public async Task InvoiceRounding_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"money-round",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("money-round-policy",run.Current.Kind);
        Assert.Contains(InvoiceRounding.Run("double|each|even|local",true), t=>!t.Passed);
        Assert.Contains(InvoiceRounding.Run("decimal|each|away|fixed",true), t=>!t.Passed);
        Assert.Contains(InvoiceRounding.Run("decimal|total|even|fixed",true), t=>!t.Passed);
        Assert.Contains(InvoiceRounding.Run("decimal|total|away|local",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/money-round-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","2|Wait|retry|drain",true)]
    [InlineData("en","3|Wait|retry|drain",true)]
    [InlineData("ru","3|Wait|skip|drain",false)]
    public async Task DrainChannel_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"drain-channel",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("drain-channel-policy",run.Current.Kind);
        Assert.Contains(DrainChannel.Run("3|DropOldest|skip|stop",true), t=>!t.Passed);
        Assert.Contains(DrainChannel.Run("3|Wait|skip|drain",true), t=>!t.Passed);
        Assert.Contains(DrainChannel.Run("3|DropWrite|retry|drain",true), t=>!t.Passed);
        Assert.Contains(DrainChannel.Run("2|Wait|retry|stop",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/drain-channel-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","log|catch|route|id|execute",true)]
    [InlineData("en","id|log|catch|route|execute",true)]
    [InlineData("ru","catch|log|route|id|execute",false)]
    public async Task PipelineOrder_evaluates_behavior(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"asp-pipeline",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"o1"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("asp-policy",run.Current.Kind);
        Assert.Contains(PipelineOrder.Run("route|catch|log|execute|id",true), t=>!t.Passed);
        Assert.Contains(PipelineOrder.Run("catch|log|route|id|execute",true), t=>!t.Passed);
        Assert.Contains(PipelineOrder.Run("log|catch|execute|route|id",true), t=>!t.Passed);
        Assert.Contains(PipelineOrder.Run("log|route|catch|id|execute",true), t=>!t.Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/asp-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","ready|1|0",true)]
    [InlineData("en","ready|0|1",true)]
    [InlineData("ru","delay|1|0",false)]
    public async Task Rollout_checks_endpoints_capacity_and_deadline(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"k8s-rollout",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"ready"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("rollout-policy",run.Current.Kind);
        Assert.True(RollingUpdate.Run("live|1|0",false)[0].Passed);
        Assert.Contains("503:1",RollingUpdate.Run("live|1|0",false)[1].Trace[1]);
        Assert.Contains("OK:1",RollingUpdate.Run("ready|0|2",false)[1].Trace.First());
        Assert.False(RollingUpdate.Run("ready|2|0",false)[1].Passed);
        Assert.False(RollingUpdate.Run("ready|0|0",true)[0].Passed);
        Assert.StartsWith("15s",RollingUpdate.Run("ready|0|1",false)[1].Trace.Last());
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/rollout-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","named|data|env",true)]
    [InlineData("en","host|data|env",true)]
    [InlineData("ru","named|app|env",false)]
    public async Task Replacement_retains_orders_not_scratch_or_stale_config(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"docker-recreate",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"replace"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("volume-policy",run.Current.Kind);
        Assert.Contains("orders 0/3",RecreateVolume.Run("layer|data|env",false)[0].Trace.Last());
        Assert.False(RecreateVolume.Run("new|data|env",false)[0].Passed);
        Assert.Contains("tmp 1",RecreateVolume.Run("named|app|env",false)[0].Trace.Last());
        Assert.Contains("config 1/2",RecreateVolume.Run("named|data|file",false)[2].Trace.Last());
        Assert.False(RecreateVolume.Run("host|tmp|env",true)[3].Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/volume-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","run|green|newer|owner",true)]
    [InlineData("en","digest|green|newer|owner",true)]
    [InlineData("ru","digest|green|newer|always",false)]
    public async Task Release_checks_immutable_bytes_order_and_rollback(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"release-race",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"b"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("release-policy",run.Current.Kind);
        Assert.False(ReleaseRace.Run("latest|green|newer|owner",false)[0].Passed);
        Assert.False(ReleaseRace.Run("run|finished|newer|owner",true)[4].Passed);
        Assert.False(ReleaseRace.Run("digest|green|any|owner",false)[1].Passed);
        Assert.False(ReleaseRace.Run("run|green|newer|always",false)[2].Passed);
        Assert.False(ReleaseRace.Run("run|green|newer|none",false)[3].Passed);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/release-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","price|8|2|90",true)]
    [InlineData("en","price|16|1|90",true)]
    [InlineData("ru","price|16|2|50",false)]
    public async Task Checkout_requires_complete_results_and_bounded_concurrency(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"trace-checkout",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"both"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("trace-policy",run.Current.Kind);
        Assert.Equal(524,CheckoutTrace.Run("stock|1|1|200",false)[0].Total);
        Assert.Equal(0,CheckoutTrace.Run("cart|1|1|90",false)[0].Returned);
        Assert.True(CheckoutTrace.Run("price|8|4|90",false)[1].Peak>2);
        Assert.True(CheckoutTrace.Run("price|4|2|90",true)[1].Total>180);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/trace-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","5|delete|fence",true)]
    [InlineData("en","5|refresh|current",true)]
    [InlineData("ru","5|delete|current",false)]
    public async Task Cached_price_enforces_freshness_and_budget(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"redis-price",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"old"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("price-policy",run.Current.Kind);
        Assert.True(PriceCache.Run("1|refresh|fence",false)[0].Reads>2);
        Assert.True(PriceCache.Run("5|delete|blind",false)[1].Stale>0);
        Assert.True(PriceCache.Run("60|refresh|fence",false)[2].Stale>0);
        Assert.True(PriceCache.Run("5|refresh|blind",true)[3].Stale>0);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/price-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData("ru","read|guard|tx|lookup",true)]
    [InlineData("en","lock|snapshot|tx|lookup",true)]
    [InlineData("en","read|snapshot|tx|lookup",false)]
    public async Task Ticket_sale_checks_actual_effects(string locale,string plan,bool pass)
    {
        var owner=await Owner();
        using var factory=fixture.CreateFactory();
        using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"sql-last-ticket",locale)));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"two"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal("ticket-policy",run.Current.Kind);
        Assert.Equal(-1,TicketRace.Run("read|blind|tx|lookup",false)[0].Left);
        Assert.Empty(TicketRace.Run("read|guard|split|lookup",false)[1].Sales);
        Assert.Equal(2,TicketRace.Run("read|guard|tx|repeat",false)[2].Sales.Length);
        var answer=new PracticeAnswer(Source:plan);
        (await c.PostAsJsonAsync("/api/v1/practice/ticket-policy/try",answer)).EnsureSuccessStatusCode();
        await using var scope=factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",answer)));
        var submit=new PracticeCommand(Guid.NewGuid(),"submit");
        var graded=await Read(await Send(c,run,submit));
        Assert.Equal(pass,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result=await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(pass?1:0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refund_lab_grades_the_saved_plan_once(bool fix)
    {
        var owner = await Owner();
        using var factory = fixture.CreateFactory();
        using var c = Client(factory, owner);
        var run = await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",
            new PracticeRuntime.PracticeStart(Guid.NewGuid(), "message-ack", "en")));
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var record = await db.Set<PracticeRun>().SingleAsync(x => x.Id == run.Id);
        record.Step = 3;
        await db.SaveChangesAsync();
        run = await Read(await c.GetAsync($"/api/v1/practice/runs/{run.Id}"));
        Assert.Equal("refund-v1",run.Current.Id);
        var m = Sensei.PracticeLab.Catalogue.Default;
        var rules = m.Rules.ToArray();
        if (fix) rules[0] = rules[0] with { Action = "atomic" };
        var solution = new { edges = m.Ports.Select(p => new { from=p.From,port=p.PortId,to=p.To }), rules, passed=!fix };
        var preview = await c.PostAsJsonAsync("/api/v1/practice/lab/simulate",new {missionId="refund",revision=1,solution,seed=3,grade=true});
        preview.EnsureSuccessStatusCode();
        Assert.False(await db.Set<PracticeEvidence>().AnyAsync(x => x.RunId == run.Id));
        run = await Read(await Send(c,run,new(Guid.NewGuid(),"save",new PracticeAnswer(Source:System.Text.Json.JsonSerializer.Serialize(solution,PracticePolicy.Json)))));
        var submit = new PracticeCommand(Guid.NewGuid(),"submit");
        var graded = await Read(await Send(c,run,submit));
        Assert.Equal(fix,graded.Current.State.Correct);
        Assert.Equal(graded.Version,(await Read(await Send(c,run,submit))).Version);
        var result = await Read(await Send(c,graded,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(fix ? 1 : 0,1),result.Summary);
        Assert.Equal(1,await db.Set<PracticeEvidence>().CountAsync(x=>x.RunId==run.Id));
    }
    [Fact]
    public async Task Superseded_incident_cannot_resume_or_add_evidence()
    {
        var owner = await Owner();
        using var factory = fixture.CreateFactory();
        using var c = Client(factory, owner);
        var run = await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",
            new PracticeRuntime.PracticeStart(Guid.NewGuid(), "message-ack", "en")));
        // Pin the test run directly at its transfer step; the connected E2E covers the preceding graph editor.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
            var record = await db.Set<PracticeRun>().SingleAsync(x => x.Id == run.Id);
            var old = PracticeCatalogue.Get("message-ack", "en") with { Revision = "ack-3" };
            old.Steps[^1] = new("incident", "graph", "transfer", "Incident", "Repair", [new("early","Early"),new("duplicate","Duplicate")],"duplicate","Hint","Feedback");
            record.DefinitionJson = System.Text.Json.JsonSerializer.Serialize(old, PracticePolicy.Json);
            record.DefinitionHash = old.Hash;
            record.Step = run.StepCount - 1;
            await db.SaveChangesAsync();
        }
        var response = await c.GetStringAsync($"/api/v1/practice/runs/{run.Id}");
        Assert.Contains("\"superseded\":true",response);
        Assert.DoesNotContain(run.Id.ToString(),await c.GetStringAsync("/api/v1/practice/runs"));
        Assert.False((await Send(c,run,new(Guid.NewGuid(),"submit"))).IsSuccessStatusCode);
        await using var check = factory.Services.CreateAsyncScope();
        var context = check.ServiceProvider.GetRequiredService<SenseiDbContext>();
        Assert.False(await context.Set<PracticeEvidence>().AnyAsync(e=>e.RunId==run.Id));
    }

    [Fact]
    public async Task Unfinished_run_survives_twenty_newer_completions()
    {
        var owner = await Owner();
        using var factory = fixture.CreateFactory();
        using var client = Client(factory, owner);
        var draft = await Read(await client.PostAsJsonAsync("/api/v1/practice/runs",
            new PracticeRuntime.PracticeStart(Guid.NewGuid(), "http-retry", "en")));
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        for (var i = 1; i <= 20; i++)
        {
            db.Add(new PracticeRun
            {
                OwnerId = owner, ScenarioKey = "http-retry", DefinitionHash = draft.DefinitionHash,
                CreatedAt = draft.CreatedAt.AddMinutes(i), CompletedAt = draft.CreatedAt.AddMinutes(i + 1)
            });
        }
        await db.SaveChangesAsync();
        var history = await client.GetFromJsonAsync<System.Text.Json.JsonElement[]>("/api/v1/practice/runs");
        Assert.NotNull(history);
        Assert.Equal(21, history.Length);
        Assert.Equal(20, history.Count(x => x.GetProperty("completedAt").ValueKind != System.Text.Json.JsonValueKind.Null));
        Assert.Equal(draft.Id, history[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Transfer_is_the_only_practice_evidence_help_is_weighted_and_experience_is_unchanged()
    {
        var owner=await Owner();using var factory=fixture.CreateFactory();using var c=Client(factory,owner);
        var start=new PracticeRuntime.PracticeStart(Guid.NewGuid(),"http-retry","ru");
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",start));
        var replay=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",start));Assert.Equal(run.Id,replay.Id);Assert.Equal(run.DefinitionHash,replay.DefinitionHash);
        Assert.DoesNotContain("expected",System.Text.Json.JsonSerializer.Serialize(run,PracticePolicy.Json));
        var correct=new[]{"retry","status","unknown"};
        foreach(var answer in correct)
        {
            run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:answer))));
            run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));
            run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        }
        await using(var scope=factory.Services.CreateAsyncScope())
        {var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();Assert.Empty(await db.Set<PracticeEvidence>().Where(x=>x.OwnerId==owner).ToArrayAsync());}
        Assert.Equal("http-policy",run.Current.Kind);
        foreach (var policy in new[]{"same|get|get|return|same","get|get|get|return|new"})
            Assert.All(ReservationPolicy.Run(policy,true),trial=>Assert.True(trial.Passed));
        foreach (var policy in new[]{"same|same|get|return|new","new|get|get|return|new","get|get|new|return|new","get|get|get|return|stop"})
            Assert.Contains(ReservationPolicy.Run(policy,true),trial=>!trial.Passed);
        var preview = await c.PostAsJsonAsync("/api/v1/practice/http-policy/try",new PracticeAnswer(Source:"new|get|get|return|same"));
        preview.EnsureSuccessStatusCode();
        await using(var check=factory.Services.CreateAsyncScope())
            Assert.False(await check.ServiceProvider.GetRequiredService<SenseiDbContext>().Set<PracticeEvidence>().AnyAsync(x=>x.RunId==run.Id));
        var helpOperation=new PracticeCommand(Guid.NewGuid(),"hint");var baseVersion=run.Version;
        run=await Read(await Send(c,run,helpOperation));var duplicate=await Read(await Send(c,run,helpOperation,baseVersion));Assert.Equal(run.Version,duplicate.Version);
        Assert.Equal(HttpStatusCode.PreconditionFailed,(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"retry")),baseVersion)).StatusCode);
        int variant;Guid concept;
        await using(var scope=factory.Services.CreateAsyncScope())
        {var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();variant=(await db.Set<PracticeRun>().SingleAsync(x=>x.Id==run.Id)).Variant;concept=(await db.Set<Concept>().SingleAsync(x=>x.Key=="http-semantics-idempotency")).Id;db.Add(new RetainedWorkKnowledge{PersonalId=owner,ConceptId=concept,Value=.37,Version=4});await db.SaveChangesAsync();}
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Source:variant==0?"same|get|get|return|new":"get|get|get|return|same"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));Assert.True(run.Current.State.Correct);
        Assert.Equal(HttpStatusCode.Conflict,(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"unknown")))).StatusCode);
        await using(var scope=factory.Services.CreateAsyncScope())
        {var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();var e=await db.Set<PracticeEvidence>().SingleAsync(x=>x.RunId==run.Id);Assert.Equal(.5,e.Weight);Assert.Equal(1,e.Score);Assert.Equal(.37,(await db.Set<RetainedWorkKnowledge>().SingleAsync(x=>x.PersonalId==owner&&x.ConceptId==concept)).Value);}
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        Assert.Equal(new PracticeSummary(1,1),run.Summary);
        Assert.Equal(new PracticeBreakdown(null,1,0,1,false),run.Breakdown);
        Assert.Equal(concept,run.ConceptId);
        Assert.Equal(run.Summary,(await Read(await c.GetAsync($"/api/v1/practice/runs/{run.Id}"))).Summary);
        var profile=await c.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/profile");var topic=profile.GetProperty("topics").EnumerateArray().Single(x=>x.GetProperty("id").GetGuid()==concept);
        Assert.Equal(1,topic.GetProperty("practiceEstimate").GetDouble());Assert.Equal(.37,topic.GetProperty("experienceEstimate").GetDouble());
        var other=await Owner();using var stranger=Client(factory,other);Assert.Equal(HttpStatusCode.NotFound,(await stranger.GetAsync($"/api/v1/practice/runs/{run.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone,(await c.PostAsJsonAsync("/api/v1/sync/push",new{})).StatusCode);
    }
    [Fact]
    public async Task Code_job_results_are_bound_to_source_and_cannot_grade_an_edited_draft()
    {
        var owner=await Owner();using var factory=fixture.CreateFactory();using var c=Client(factory,owner);
        var run=await Read(await c.PostAsJsonAsync("/api/v1/practice/runs",new PracticeRuntime.PracticeStart(Guid.NewGuid(),"di-scope","en")));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"capture"))));run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));run=await Read(await Send(c,run,new(Guid.NewGuid(),"next")));
        var job=new PracticeCodeJob{OwnerId=owner,RunId=run.Id,Step=run.Step,Source="old source",SourceHash=PracticePolicy.Hash("old source"),State="Completed",Passed=true,CreatedAt=DateTimeOffset.UtcNow};
        await using(var scope=factory.Services.CreateAsyncScope()){var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();db.Add(job);await db.SaveChangesAsync();}
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Source:"changed source",JobId:job.Id))));
        Assert.Equal(HttpStatusCode.Conflict,(await Send(c,run,new(Guid.NewGuid(),"submit"))).StatusCode);
    }
}
