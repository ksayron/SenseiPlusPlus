using Sensei.Modules.Learning.Application;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Persistence;

internal static class LearningContentCommand
{
    public static async Task Run(WebApplication app)
    {
        var config = app.Configuration;
        if (config["reading-library"] is { } readingAction)
        {
            var bundle = ReadingLibrary.Load();
            bundle.Validate(DateOnly.FromDateTime(DateTime.UtcNow));
            Console.WriteLine($"Reading library: {bundle.Nodes.Count(x => x.Kind == "concept")} concepts; {bundle.Nodes.Count(x => x.Kind == "section")} navigation sections; {bundle.Packs.Length} RU/EN materials; zero exercises.");
            if (readingAction == "validate") return;
            await using var readingScope = app.Services.CreateAsyncScope();
            var installer = readingScope.ServiceProvider.GetRequiredService<ReadingLibraryInstaller>();
            if (readingAction is not ("install" or "publish")) throw new ArgumentException("Use --reading-library=validate, install or publish.");
            await installer.Install(bundle);
            if (readingAction == "publish")
            {
                var reviewer = config["reviewer"] ?? throw new ArgumentException("Identify the actual reviewer with --reviewer.");
                var notes = config["notes"] ?? throw new ArgumentException("Supply the completed review evidence with --notes.");
                var publisher = readingScope.ServiceProvider.GetRequiredService<LearningPublication>();
                foreach (var readingDefinition in bundle.Packs)
                {
                    var readingPack = await publisher.Inspect(readingDefinition.VersionId("pack"));
                    if (readingPack.ContentDigest != readingDefinition.Digest) throw new InvalidOperationException("Installed reading digest differs from the reviewed definition.");
                    if (readingPack.State == PublicationState.Draft) readingPack = await publisher.Review(readingPack.Id, readingDefinition.Digest, reviewer, notes);
                    if (readingPack.State == PublicationState.Reviewed) readingPack = await publisher.Publish(readingPack.Id, readingDefinition.Digest, updateConceptMetadata: false);
                    Console.WriteLine($"{readingPack.Key}\t{readingPack.State}\t{readingPack.ContentDigest}");
                }
            }
            return;
        }
        if (config["learning-curriculum"] is not null)
            throw new InvalidOperationException("The exercise curriculum is retired. Use --reading-library=validate, install or publish. Historical definitions are regression fixtures.");
        var definition = config["definition"] is { } path
            ? ContentJson.Read<LearningPackDefinition>(await File.ReadAllTextAsync(Path.GetFullPath(path)))
            : throw new ArgumentException("Supply --definition=PATH for a standalone pack, or use --reading-library. The previous default pack is retired.");
        if (config["learning-content"] == "validate")
        {
            definition.Validate(DateOnly.FromDateTime(DateTime.UtcNow));
            Console.WriteLine($"Pack: {definition.VersionId("pack")}\nDigest: {definition.Digest}\nScenarios: {definition.Scenarios.Length}\nFamilies: {definition.Scenarios.Select(x => x.Family).Distinct().Count()}\nValid draft; no review or publication has been recorded.");
            return;
        }
        await using var scope = app.Services.CreateAsyncScope();
        var publication = scope.ServiceProvider.GetRequiredService<LearningPublication>();
        var id = config["pack"] is { } value ? Guid.Parse(value) : definition.VersionId("pack");
        string Required(string key) => config[key] is { Length: > 0 } text ? text : throw new ArgumentException($"--{key}=VALUE is required.");
        var pack = config["learning-content"] switch
        {
            "install" => await publication.Install(definition),
            "inspect" => await publication.Inspect(id),
            "review" => await publication.Review(id, Required("digest"), Required("reviewer"), Required("notes")),
            "publish" => await publication.Publish(id, Required("digest")),
            _ => throw new ArgumentException("Use --learning-content=validate, install, inspect, review or publish.")
        };
        Console.WriteLine($"Pack: {pack.Id}\nState: {pack.State}\nRevision: {pack.Revision}\nDigest: {pack.ContentDigest}");
        if (config["learning-content"] == "inspect")
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(ContentJson.Read<LearningPackDefinition>(pack.DefinitionJson),
                new System.Text.Json.JsonSerializerOptions(ContentJson.Options) { WriteIndented = true }));
    }
}
