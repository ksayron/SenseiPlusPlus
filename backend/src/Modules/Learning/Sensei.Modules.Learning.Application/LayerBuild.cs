namespace Sensei.Modules.Learning.Application;

public static class LayerBuild
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("docker-layers", 2, "docker-layers-1", "docker-build-layers",
            L("Куда исчез кеш сборки?", "Where did the build cache go?"), L("Собери образ, не скачивая зависимости после правки одной строки кода.", "Ship a small image without restoring packages on every code edit."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Слой COPY изменился. Можно ли переиспользовать следующий зависимый RUN без проверки его нового входа?", "A COPY layer changed. May its dependent RUN be reused without considering the new input?"), [new("o0", L("Всегда", "Always")), new("o1", L("Нет", "No")), new("o2", L("Только ночью", "At night"))], "o1",
                L("Что входит в ключ каждого слоя?", "What inputs determine each layer?"), L("Нет", "No")),
             new("docker-layers-v1", "docker-layers-policy", "transfer", L("Куда исчез кеш сборки?", "Where did the build cache go?"),
                L("Проект состоит из App.csproj, packages.lock.json, src/ и docs/. Восстановление зависимостей учитывает проект и lock-файл. Сборка без restore обязана включать свежий src/. После изменения только кода не повторяй restore, после правки документации не пересобирай ничего. В финальном образе нужны только runtime и публикация, ≤ 120 МБ.", "Inputs: App.csproj, packages.lock.json, src/ and docs/. Restore needs project and lock. Publish --no-restore must include current source. Source-only edits must reuse restore; docs-only edits must reuse both build layers. Ship runtime and published output only, ≤ 120 MB."), [], "docker-layers-v1", L("Что входит в ключ каждого слоя?", "What inputs determine each layer?"), L("До restore скопируй только манифесты с lock-файлом. После него добавь src/. В runtime копируй только результат publish.", "Copy the manifests including the lock before restore, then add src/. Copy only publish output into runtime."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("all" or "project" or "pair" or "split") ||
            p[1] is not ("all" or "src" or "skip") ||
            p[2] is not ("sdk" or "runtime" or "files"))
            throw new ArgumentException("invalid_plan");
        Trial Build(string change)
        {
            bool src = change.Contains("src"), manifest = change.Contains("lock") || change.Contains("csproj");
            bool restore = p[0] == "all" || manifest;
            bool publish = restore || p[1] == "all" || src && p[1] == "src";
            bool locked = p[0] != "project";
            bool source = p[0] == "all" || p[1] != "skip";
            int size = p[2] switch { "sdk"=>740, "files"=>182, _=>104 };
            string Layer(bool miss) => miss ? "RUN" : "CACHE";
            var log = new List<string>();
            if (!locked) log.Add("restore: missing packages.lock.json");
            else if (!source) log.Add("publish: missing src/");
            else
            {
                log.Add($"restore {Layer(restore)} / {Layer(manifest)}");
                log.Add($"publish {Layer(publish)} / {Layer(src||manifest)}");
                log.Add($"{size} MB / ≤120 MB");
            }
            return new(change, log.ToArray(), locked && source && restore == manifest && publish == (src || manifest) && size <= 120);
        }
        Trial[] sample = [Build("src/"), Build("docs/"), Build("packages.lock.json")];
        return assess ? [..sample, Build("App.csproj"), Build("docs/ + src/"), Build("src/ + packages.lock.json")] : sample;
    }
}
