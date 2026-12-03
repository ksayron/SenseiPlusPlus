using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public static class ReadingMaterialIdentity
{
    // The authored reading catalogue declares one article per concept and language.
    // Only its registered translations are grouped. Other articles retain their IDs.
    private static readonly Lazy<Dictionary<string, string>> Translations = new(() => ReadingLibrary.Load().Packs
        .GroupBy(pack => pack.ConceptKey)
        .SelectMany(group => group.Select(pack => new { pack.Key, Identity = "reading:" + group.Key }))
        .ToDictionary(pack => pack.Key, pack => pack.Identity, StringComparer.Ordinal));

    public static string KeyForPack(string key) => Translations.Value.GetValueOrDefault(key, "pack:" + key);

    public static string For(MaterialLocalization material, LearningPackVersion? pack)
    {
        if (material.MaterialId != Guid.Empty) return "material:" + material.MaterialId;
        if (pack is not null && material.PackVersionId == pack.Id &&
            material.Id == LearningPackDefinition.Identity($"{pack.Key}:{pack.Revision}:lesson") &&
            Translations.Value.TryGetValue(pack.Key, out var identity)) return identity;
        return "material:" + material.Id;
    }
}
