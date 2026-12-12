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
        Assert.Equal(20, history.Length);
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
        var helpOperation=new PracticeCommand(Guid.NewGuid(),"hint");var baseVersion=run.Version;
        run=await Read(await Send(c,run,helpOperation));var duplicate=await Read(await Send(c,run,helpOperation,baseVersion));Assert.Equal(run.Version,duplicate.Version);
        Assert.Equal(HttpStatusCode.PreconditionFailed,(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"retry")),baseVersion)).StatusCode);
        int variant;Guid concept;
        await using(var scope=factory.Services.CreateAsyncScope())
        {var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();variant=(await db.Set<PracticeRun>().SingleAsync(x=>x.Id==run.Id)).Variant;concept=(await db.Set<Concept>().SingleAsync(x=>x.Key=="http-semantics-idempotency")).Id;db.Add(new RetainedWorkKnowledge{PersonalId=owner,ConceptId=concept,Value=.37,Version=4});await db.SaveChangesAsync();}
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:variant==0?"retry":"status"))));
        run=await Read(await Send(c,run,new(Guid.NewGuid(),"submit")));Assert.True(run.Current.State.Correct);
        Assert.Equal(HttpStatusCode.Conflict,(await Send(c,run,new(Guid.NewGuid(),"save",new(Choice:"unknown")))).StatusCode);
        await using(var scope=factory.Services.CreateAsyncScope())
        {var db=scope.ServiceProvider.GetRequiredService<SenseiDbContext>();var e=await db.Set<PracticeEvidence>().SingleAsync(x=>x.RunId==run.Id);Assert.Equal(.5,e.Weight);Assert.Equal(1,e.Score);Assert.Equal(.37,(await db.Set<RetainedWorkKnowledge>().SingleAsync(x=>x.PersonalId==owner&&x.ConceptId==concept)).Value);}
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
