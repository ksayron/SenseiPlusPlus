namespace Sensei.Modules.Learning.Application;

public static class LogProjection
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("safe-log", 2, "safe-log-1", "security-protection-logging",
            L("Что попадёт в журнал?", "What reaches the log?"), L("Сохрани связь между событиями запроса, не записывая персональные поля.", "Keep request events correlated without recording personal fields."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Два запроса одного человека должны получать…", "Two requests by the same person need…"), [new("o0", L("Общий идентификатор", "The same ID")), new("o1", L("Разные идентификаторы", "Distinct IDs")), new("o2", L("Только имя", "A name only"))], "o1",
                L("Проверь, что меняется именно на границе запроса.", "What changes at a request boundary?"), L("Разные идентификаторы", "Distinct IDs")),
             new("safe-log-v1", "safe-log-policy", "transfer", L("Что попадёт в журнал?", "What reaches the log?"),
                L("Имитатор журналирования. Для каждого события сохрани код операции, итог и связь с другими событиями того же запроса. Для разных запросов метки должны отличаться, даже если сотрудник один. В выходном журнале разрешены только эти три поля. Тело, адрес и имя не нужны ни на одном уровне.", "Log simulation. Keep operation, outcome and a correlation label for every event. Labels must group the same request and distinguish different requests, even for one employee. Only these three fields are allowed. Never include contact, name or body, regardless of severity."), [], "safe-log-v1", L("Проверь, что меняется именно на границе запроса.", "What changes at a request boundary?"), L("Используй техническую метку запроса или её локальный порядковый номер. Во всех ветках сохраняй одинаковый набор разрешённых полей.", "Use a technical request ID or a local sequence per request. Keep the same allowlist on every path."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("person" or "request" or "series" or "event") ||
            p[1] is not ("summary" or "detail" or "profile" or "none") ||
            p[2] is not ("summary" or "detail" or "profile" or "none"))
            throw new ArgumentException("invalid_plan");
        Trial Check(string pattern)
        {
            var trace = new List<string>();
            var labels = new Dictionary<char,string>();
            bool ok = true;
            foreach (var (e,i) in pattern.Select((e,i)=>(e,i)))
            {
                char request=char.ToUpperInvariant(e);
                string tag=p[0] switch {"person"=>"employee","request"=>request.ToString(),
                    "event"=>i.ToString(),_=>pattern.ToUpperInvariant().Distinct().ToList().IndexOf(request).ToString()};
                bool stable=labels.TryGetValue(request,out string? old)?old==tag:!labels.ContainsValue(tag);
                labels[request]=tag;
                var fields=p[char.IsLower(e)?2:1] switch {"summary"=>"operation,outcome",
                    "detail"=>"operation,outcome,body","profile"=>"operation,name,contact",_=>"∅"};
                trace.Add($"{request} {(char.IsLower(e)?"ERR":"OK")} → #{tag} ({fields}) · {(stable?"✓":"ID mismatch")}");
                ok &= stable && fields=="operation,outcome" && p[0]!="person";
            }
            return new(pattern,trace.ToArray(),ok);
        }
        Trial[] sample=[Check("AA"),Check("ABAB"),Check("Aa")];
        return assess ? [..sample,Check("ACbaCB"),Check("bbA")] : sample;
    }
}
