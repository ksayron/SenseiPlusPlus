using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Api;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Host.Administration;
using Sensei.Host.Integrations;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

public sealed partial class AdministrationIntegrationTests
{
    [Fact]
    public async Task Editor_procedure_publishes_to_practice_and_preserves_in_flight_revision()
    {
        using var f = new SenseiWebApplicationFactory(fixture.ConnectionString, false);
        var (editor, _) = await Account(f, StaffRole.Editor);
        var (learner, _) = await Account(f, StaffRole.Learner);
        var target = new ChapterTarget("messaging", "messaging-mechanisms", "messaging-mechanisms-acknowledgements");
        await using var scope = f.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        foreach (var k in new[]{target.CourseKey, target.ChapterKey, target.ConceptKey})
            if (!await db.Set<Concept>().AnyAsync(x => x.Key == k)) db.Add(Concept.Create(k,k,k,"en",ConceptDifficulty.Beginner,DateTimeOffset.UtcNow));
        await db.CommitAsync(default);
        const string api = "/api/v1/admin/practice";
        Assert.Equal(HttpStatusCode.Forbidden, (await learner.GetAsync(api)).StatusCode);
        var data = new ProcedureInput(target, new("Доставка","Delivery"), new("Сбой воркера","Worker crash"),
            new("Исправьте порядок","Reorder operations"),
            [new(new("Подтвердить","Ack"),1,new("Потеря сообщения","Lost delivery")),
             new(new("Записать","Store"),2,new("Нет данных","No data")),
             new(new("Прочитать","Read"),null,new("",""))],
            new("Подтвердите после записи","Ack after write"));
        var cyclic = data with { Actions = [data.Actions[0], data.Actions[1], data.Actions[2] with { Requires = 0, Consequence = data.Title }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await editor.PostAsJsonAsync(api, cyclic)).StatusCode);
        var draft = await Good(await editor.PostAsJsonAsync(api, data));
        var id = draft.GetProperty("id").GetGuid();
        var url = $"{api}/{id}";
        var key = $"procedure-{id:N}";
        const string catalogue = "/api/v1/practice/scenarios?locale=en";
        Assert.DoesNotContain(key, await learner.GetStringAsync(catalogue));
        var published = await Good(await Send(editor, HttpMethod.Post, url+"/publish", null, draft));
        Assert.Contains(key, await learner.GetStringAsync(catalogue));
        var entries = await learner.GetFromJsonAsync<JsonElement[]>(catalogue);
        var card = Assert.Single(entries!, c => c.GetProperty("key").GetString() == key);
        Assert.Equal(target.CourseKey, card.GetProperty("courseKey").GetString());
        Assert.Equal(target.ChapterKey, card.GetProperty("chapterKey").GetString());
        Assert.Equal("procedure", card.GetProperty("format").GetString());
        Assert.False((await Send(editor, HttpMethod.Post, url+"/publish", null, draft)).IsSuccessStatusCode);
        async Task<PracticeRunView> Start() => (await Good(await learner.PostAsJsonAsync("/api/v1/practice/runs",
            new PracticeRuntime.PracticeStart(Guid.NewGuid(), key, "en")))).Deserialize<PracticeRunView>(PracticePolicy.Json)!;
        var original = await Start();
        Assert.DoesNotContain("Lost delivery", JsonSerializer.Serialize(original));
        Assert.Equal("Worker crash", original.Current.Title);
        using var reveal = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/practice/runs/{original.Id}/commands")
            { Content = JsonContent.Create(new PracticeCommand(Guid.NewGuid(), "reference")) };
        reveal.Headers.TryAddWithoutValidation("If-Match", $"\"{HttpContract.VersionToken(original.Version)}\"");
        Assert.Equal(HttpStatusCode.BadRequest, (await learner.SendAsync(reveal)).StatusCode);
        var edited = await Good(await Send(editor, HttpMethod.Put, url, data with { Title = new("Изменено","Edited") }, published));
        Assert.Equal("Delivery", edited.GetProperty("published").GetProperty("title").GetProperty("en").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await editor.PostAsJsonAsync(api, data with { Title = new("Копия"," delivery ") })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await editor.PostAsJsonAsync(api, data with { Title = new("Изменено","Copy") })).StatusCode);
        Assert.Equal("Delivery", (await Start()).Title);
        await Good(await Send(editor, HttpMethod.Post, url+"/publish", null, edited));
        var newer = await Start();
        Assert.Equal("Edited", newer.Title);
        async Task<PracticeRunView> Command(PracticeRunView run, string action, string? order = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/practice/runs/{run.Id}/commands")
                { Content = JsonContent.Create(new PracticeCommand(Guid.NewGuid(), action, order == null ? null : new PracticeAnswer(Source:order))) };
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{HttpContract.VersionToken(run.Version)}\"");
            return (await Good(await learner.SendAsync(request))).Deserialize<PracticeRunView>(PracticePolicy.Json)!;
        }
        original = await Command(await Command(original, "save","a2,a1,a0"), "submit");
        Assert.True(original.Current.State.Correct);
        Assert.Equal("Delivery", original.Title);
        Assert.True((await Command(original, "next")).Completed);
        newer = await Command(await Command(newer, "save","a2,a0,a1"), "submit");
        Assert.False(newer.Current.State.Correct);
        Assert.Contains("Lost delivery", newer.Current.State.Feedback);
    }
}
