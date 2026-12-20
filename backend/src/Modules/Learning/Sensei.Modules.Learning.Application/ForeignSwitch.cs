namespace Sensei.Modules.Learning.Application;

public static class ForeignSwitch
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("sqlite-links", 2, "sqlite-links-1", "sqlite-foreign-keys",
            L("Осиротевшие строки", "Orphaned rows"), L("Сделай проверку внешних ключей одинаковой на каждом подключении.", "Make foreign-key checks consistent on every connection."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Соединение A включило foreign_keys. Что у нового B?", "A enabled foreign_keys. What about new connection B?"), [new("o0", L("ON", "ON")), new("o1", L("OFF", "OFF")), new("o2", L("Зависит от таблицы", "Depends on table"))], "o1",
                L("Какая настройка локальна для подключения?", "Which setting is local to a connection?"), L("OFF", "OFF")),
             new("sqlite-links-v1", "sqlite-links-policy", "transfer", L("Осиротевшие строки", "Orphaned rows"),
                L("SQLite в модели открывает каждое физическое подключение с foreign_keys=OFF. Есть Parent(1) и Child с объявленным FK на Parent. Сохраняй ссылку 1, отклоняй 9, не оставляй сирот. Изменение PRAGMA внутри открытой транзакции не действует. Пул может вернуть другое соединение, включая новое.", "Every simulated SQLite connection starts with foreign_keys=OFF. Parent(1) exists, Child declares a foreign key. Insert reference 1 and reject 9 without leaving orphans. PRAGMA changes inside an open transaction have no effect. The pool may return another connection, including a new one."), [], "sqlite-links-v1", L("Какая настройка локальна для подключения?", "Which setting is local to a connection?"), L("Включай PRAGMA при открытии каждого физического соединения или до BEGIN каждого использования. При нарушении FK заверши транзакцию и сообщи об ошибке.", "Enable the pragma on each physical open or before BEGIN on every checkout. On FK failure roll back and report rejection."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("first" or "open" or "lease") ||
            p[1] is not ("inside" or "before") ||
            p[2] is not ("rollback" or "ignore"))
            throw new ArgumentException("invalid_plan");
        Trial Sequence(string leases)
        {
            var sockets=new Dictionary<char,bool>();
            var trace=new List<string>();
            bool ok=true;
            foreach(char item in leases)
            {
                char slot=char.ToUpperInvariant(item);
                bool opened=sockets.TryAdd(slot,false);
                bool setup=p[0] switch {"first"=>slot=='A'&&opened,"open"=>opened,_=>true};
                if(setup && p[1]=="before")sockets[slot]=true;
                bool valid=char.IsUpper(item);
                bool stored=valid||!sockets[slot], success=stored||p[2]=="ignore";
                ok &= stored==valid && success==valid;
                trace.Add($"{slot} FK={(sockets[slot]?"ON":"OFF")} · parent {(valid?1:9)} · {(stored?"saved":"rejected")} · {(success?"OK":"ERR")} / {(valid?"OK":"ERR")}");
            }
            return new(leases,trace.ToArray(),ok);
        }
        Trial[] sample=[Sequence("Aa"),Sequence("Ab"),Sequence("ABba")];
        return assess ? [..sample,Sequence("BcCa"),Sequence("aAbBccC")] : sample;
    }
}
