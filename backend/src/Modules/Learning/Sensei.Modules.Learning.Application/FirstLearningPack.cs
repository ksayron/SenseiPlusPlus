using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public static class FirstLearningPack
{
    public static LearningPackDefinition Load()
    {
        using var stream = typeof(FirstLearningPack).Assembly.GetManifestResourceStream(
            "Sensei.Modules.Learning.Application.Content.dotnet-background-scopes.v1.json")
            ?? throw new InvalidOperationException("The bundled learning pack is missing.");
        using var reader = new StreamReader(stream);
        return ContentJson.Read<LearningPackDefinition>(reader.ReadToEnd());
    }
}
