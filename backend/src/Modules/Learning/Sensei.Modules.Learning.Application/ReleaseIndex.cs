namespace Sensei.Modules.Learning.Application;

public static class ReleaseIndex
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("git-index", 2, "git-index-1", "git-workflow-staged",
            L("Чистый хотфикс", "A clean hotfix"), L("Собери коммит из частей файла, сохранив черновики на диске.", "Stage a surgical fix while keeping unfinished edits on disk."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Обычный git commit без путей и без -a записывает…", "A plain git commit without paths or -a records…"), [new("o0", L("Рабочее дерево", "The working tree")), new("o1", L("Индекс", "The index")), new("o2", L("Только новые файлы", "Only new files"))], "o1",
                L("Различай индекс и файлы на диске.", "Distinguish the index from files on disk."), L("Индекс", "The index")),
             new("git-index-v1", "git-index-policy", "transfer", L("Чистый хотфикс", "A clean hotfix"),
                L("В Checkout.cs две правки: A исправляет округление, B добавляет незаконченный баннер. В Tests.cs правка C проверяет округление. В Notes.md лежит личный черновик D. Разные коллеги уже что-то добавили в индекс. Подготовь один коммит только с A и C, сохранив все четыре изменения в рабочем дереве. Имитатор выполняет команды сверху вниз, настоящий Git не используется.", "Checkout.cs contains rounding fix A and unfinished banner B. Tests.cs adds rounding test C. Notes.md has draft D. Teammates have staged different hunks. Produce one commit with A and C only, preserving all four edits in the working tree. This simulation runs top to bottom without touching Git."), [], "git-index-v1", L("Различай индекс и файлы на диске.", "Distinguish the index from files on disk."), L("Очисти индекс без потери файлов или явно убери лишние изменения из индекса. Добавь только A через выбор фрагментов, затем тест C.", "Unstage everything while preserving files, or explicitly unstage unwanted edits. Stage only hunk A, then test C."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("keep" or "reset") ||
            p[1] is not ("all" or "patch" or "split" or "discard") ||
            p[2] is not ("add" or "keep") ||
            p[3] is not ("keep" or "unstage" or "add"))
            throw new ArgumentException("invalid_plan");
        Trial Commit(string initial)
        {
            var index = initial.ToHashSet();
            var files = "ABCD".ToHashSet();
            var trace = new List<string>();
            string Print(HashSet<char> set) => set.Count == 0 ? "∅" : string.Join("", set.Order());
            void Record(string step) => trace.Add($"{step} · index {Print(index)} · files {Print(files)}");
            if (p[0] == "reset") index.Clear();
            Record("start");
            if (p[1] == "all") index.Add('B');
            if (p[1] == "split") index.Remove('B');
            if (p[1] == "discard" && !index.Contains('B')) files.Remove('B');
            index.Add('A');
            Record("Checkout.cs");
            if (p[2] == "add") index.Add('C');
            Record("Tests.cs");
            if (p[3] == "add") index.Add('D');
            if (p[3] == "unstage") index.Remove('D');
            Record("Notes.md");
            trace.Add($"commit {Print(index)} / AC · files {Print(files)} / ABCD");
            return new("index: " + (initial.Length == 0 ? "∅" : initial), trace.ToArray(),
                index.SetEquals("AC") && files.SetEquals("ABCD"));
        }
        Trial[] sample = [Commit(""), Commit("BD"), Commit("CD")];
        return assess ? [..sample, Commit("ABCD"), Commit("B"), Commit("AD")] : sample;
    }
}
