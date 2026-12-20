namespace Sensei.Modules.Learning.Application;

public static class TrackedPreview
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("ef-preview", 2, "ef-preview-1", "csharp-40-efcore-06-02-tracking",
            L("Черновик изменил каталог", "A preview edited the catalogue"), L("Раздели редактируемую запись и предпросмотр скидок в одном запросе.", "Keep a discount preview separate from a real edit."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Отслеживает ли контекст обычный результат AsNoTracking?", "Does a context track an AsNoTracking result by default?"), [new("o0", L("Да", "Yes")), new("o1", L("Нет", "No")), new("o2", L("Только при чтении", "Only on read"))], "o1",
                L("Какие объекты должны пережить SaveChanges?", "Which entities should participate in SaveChanges?"), L("Нет", "No")),
             new("ef-preview-v1", "ef-preview-policy", "transfer", L("Черновик изменил каталог", "A preview edited the catalogue"),
                L("В одном DbContext загружается каталог, а затем товар для обновления названия. Менеджер в памяти применяет ко всему предпросмотру скидку в 2 единицы и вызывает SaveChanges для названия. Скидка не должна попасть в БД. До загрузки товара трекер должен быть пуст, перед сохранением — ровно одна запись. Не меняй другие строки.", "One DbContext reads a catalogue, then fetches an item to rename. A simulated discount subtracts 2 from all preview prices before SaveChanges for the rename. Do not persist the discount. Tracker must be empty before the rename lookup and contain exactly one entry at save. Leave other rows untouched."), [], "ef-preview-v1", L("Какие объекты должны пережить SaveChanges?", "Which entities should participate in SaveChanges?"), L("Используй DTO без сущностей или AsNoTracking для предпросмотра, а редактируемый товар загрузи с отслеживанием.", "Use scalar DTOs or AsNoTracking for the preview. Fetch the edited item with tracking."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("tracked" or "detached" or "dto") ||
            p[1] is not ("enabled" or "disabled") ||
            p[2] is not ("save" or "skip"))
            throw new ArgumentException("invalid_plan");
        Trial Check(int count,int target)
        {
            var prices=Enumerable.Range(1,count).Select(x=>10*x).ToArray();
            var preview=prices.Select(x=>x-2).ToArray();
            int tracked=p[0]=="tracked"?count:0;
            int atSave=tracked>0?tracked:p[1]=="enabled"?1:0;
            bool rename=p[1]=="enabled"&&p[2]=="save";
            var persisted=tracked>0&&p[2]=="save"?preview:prices;
            return new($"#{target} / {count}",
                [$"tracker: {tracked} → {atSave} / 0 → 1",$"#{target} preview {preview[target-1]} · DB {persisted[target-1]}/{prices[target-1]}",$"name {(rename?"new":"old")}/new"],
                tracked==0 && atSave==1 && rename && persisted.SequenceEqual(prices));
        }
        Trial[] sample=[Check(1,1),Check(4,3),Check(9,1)];
        return assess ? [..sample,Check(30,30),Check(13,2)] : sample;
    }
}
