using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Sensei.BuildingBlocks.Api;
using Sensei.Modules.Learning.Api;
using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Api.IntegrationTests;

internal static class ContentTestFixtures
{
    // Trusted fixture setup; ordinary signed-in learners no longer author shared catalogue content.
    public static async Task<JsonElement> Topic(WebApplicationFactory<Program> factory, object body)
    {
        var input = JsonSerializer.SerializeToElement(body, ContentJson.Options).Deserialize<CreateConceptRequest>(ContentJson.Options)!;
        await using var scope = factory.Services.CreateAsyncScope();
        var c = await scope.ServiceProvider.GetRequiredService<IConceptService>().CreateAsync(new(input.Key, input.Name, input.Description, input.Locale, input.Difficulty), default);
        return JsonSerializer.SerializeToElement(new ConceptResource(c.Id, c.Key, c.Name, c.Description, c.Locale, c.Difficulty, c.IsActive, c.CreatedAt, HttpContract.VersionToken(c.Version)), ContentJson.Options);
    }

    public static async Task<Guid> GoalConcept(WebApplicationFactory<Program> factory) =>
        (await Topic(factory, new { key = $"goal-{Guid.NewGuid():N}", name = "Goal fixture", description = "Owner data retention", locale = "en", difficulty = "Beginner" })).GetProperty("id").GetGuid();
}
