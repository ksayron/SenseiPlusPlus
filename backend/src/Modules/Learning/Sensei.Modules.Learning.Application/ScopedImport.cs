namespace Sensei.Modules.Learning.Application;

public static class ScopedImport
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("ef-import", 2, "ef-import-1", "csharp-40-efcore-01-01-context",
            L("Импорт без чужих записей", "Independent import batches"), L("Раздели DbContext между параллельными пакетами и сохрани только успешные.", "Separate parallel batches and persist only successful ones."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Вернёт ли Dispose сохранённые через SaveChanges строки назад?", "Will Dispose revert a completed SaveChanges?"), [new("o0", L("Да", "Yes")), new("o1", L("Нет", "No")), new("o2", L("Только при исключении", "Only on exception"))], "o1",
                L("Когда пакет становится проверенным целиком?", "When has the entire batch been validated?"), L("Нет", "No")),
             new("ef-import-v1", "ef-import-policy", "transfer", L("Импорт без чужих записей", "Independent import batches"),
                L("Два импорта идут одновременно, каждый добавляет строки заказа, затем проверяет итог. Невалидный пакет должен исчезнуть целиком. Используй один контекст на пакет, не дели его между потоками и не оставляй открытым. Без внешней транзакции каждый SaveChanges сразу фиксирует записи.", "Two imports overlap. Each adds order lines, then validates the total. An invalid batch must disappear entirely. Use one context per batch, never share across threads, and release every context. Without an outer transaction each SaveChanges commits immediately."), [], "ef-import-v1", L("Когда пакет становится проверенным целиком?", "When has the entire batch been validated?"), L("Контекст принадлежит одному пакету. Добавь строки в трекер, дождись валидации, сохрани один раз и освободи контекст на любом выходе.", "Own the context per batch. Track pending lines, validate, save once and dispose on every exit."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("shared" or "factory" or "scope" or "row") ||
            p[1] is not ("row" or "valid" or "skip") ||
            p[2] is not ("using" or "success"))
            throw new ArgumentException("invalid_plan");
        Trial Sim(string batches,int rows)
        {
            int created=0,disposed=0,committed=0;
            var trace=new List<string>();
            foreach((char x,int i) in batches.Select((x,i)=>(x,i)))
            {
                int contexts=p[0] switch {"shared"=>i==0?1:0,"row"=>rows,_=>1};
                created+=contexts;
                int saved=p[1] switch {"row"=>rows,"valid" when x=='+' => p[0]=="row"?1:rows,_=>0};
                committed+=saved;
                if(p[2]=="using"||x=='+') disposed+=contexts;
                trace.Add($"batch {i+1} {x} · contexts +{contexts} · stored {saved}/{(x=='+'?rows:0)}");
            }
            int target=batches.Count(x=>x=='+')*rows;
            trace.Add($"contexts {created}/{batches.Length} · open {created-disposed}/0 · stored {committed}/{target}");
            return new($"{batches} × {rows}",trace.ToArray(),created==batches.Length && created==disposed && target==committed);
        }
        Trial[] sample=[Sim("++",3),Sim("-+",2),Sim("+-",4)];
        return assess ? [..sample,Sim("--",2),Sim("+-+",6)] : sample;
    }
}
