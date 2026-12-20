namespace Sensei.Modules.Learning.Application;

public static class RowRevision
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("row-revision", 2, "row-revision-1", "sqlserver-rowversion",
            L("Правка поверх чужой", "Overwriting another edit"), L("Исправь условие UPDATE и реакцию на конфликт версий.", "Fix the UPDATE predicate and handle concurrent edits."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Может ли новая rowversion быть больше старой на 5?", "Can the new rowversion exceed the old one by 5?"), [new("o0", L("Нет", "No")), new("o1", L("Да", "Yes")), new("o2", L("Это время в секундах", "It is seconds elapsed"))], "o1",
                L("Откуда взята версия для WHERE?", "Where does the WHERE version come from?"), L("Да", "Yes")),
             new("row-revision-v1", "row-revision-policy", "transfer", L("Правка поверх чужой", "Overwriting another edit"),
                L("Два менеджера открыли одну карточку с rowversion 10. Пока первый меняет адрес, второй сохраняет новый номер телефона. Устаревший полный снимок не должен затирать телефон или применяться без решения пользователя. Если версия свежая — сохрани и верни реальную новую rowversion. Счётчик общий для всей БД и может перескочить.", "Two managers opened a card at rowversion 10. While one edits its address, the other saves a new phone. A stale full snapshot must not overwrite the phone or apply without user resolution. On fresh writes return the actual new rowversion. The database-wide counter may jump."), [], "row-revision-v1", L("Откуда взята версия для WHERE?", "Where does the WHERE version come from?"), L("Сравни с версией открытой карточки, а не с повторным SELECT перед UPDATE. Если обновлено ноль строк, верни конфликт. Читай вставленную версию через OUTPUT.", "Compare against the opened revision, not one reloaded before the write. Zero rows indicates conflict. Read the stored revision via OUTPUT."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("opened" or "fresh" or "id") ||
            p[1] is not ("success" or "retry" or "conflict") ||
            p[2] is not ("plus" or "output" or "locked"))
            throw new ArgumentException("invalid_plan");
        Trial Save(int row,int counter)
        {
            bool writes=p[0]!="opened" || row==10;
            var trace=new List<string>{$"opened 10 · row {row} · DB {counter}",$"rows: {(writes?1:0)}"};
            if(!writes && p[1]=="retry"){writes=true;trace.Add("reload → UPDATE");}
            int status=writes||p[1]=="success"?200:409;
            int sent=writes?(p[2]=="plus"?11:counter+1):0;
            int goal=row==10?counter+1:0;
            trace.Add($"HTTP {status} / {(row==10?200:409)} · rv {sent} / {goal}");
            trace.Add($"phone: {(writes&&row!=10?"lost":"kept")}");
            return new($"rv {row} · DB {counter}",trace.ToArray(),sent==goal && status==(row==10?200:409) && writes==(row==10));
        }
        Trial[] sample=[Save(10,10),Save(11,11),Save(10,28)];
        return assess ? [..sample,Save(18,24),Save(10,611)] : sample;
    }
}
