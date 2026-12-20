namespace Sensei.Modules.Learning.Application;

public static class ApiContract
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("paging-contract", 2, "paging-contract-1", "testing-backend-contracts",
            L("Граница страницы", "Across the page boundary"), L("Составь проверки API, которые заметят пропуски и повторы, но не сломаются при смене сервера.", "Write API checks that detect gaps and duplicates without coupling to the server."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Какой порядок ID нужен для offset=1, limit=2?", "Which IDs does offset=1, limit=2 return?"), [new("o0", L("AB", "AB")), new("o1", L("BC", "BC")), new("o2", L("CD", "CD"))], "o1",
                L("Сколько элементов пропускает offset?", "How many entries does offset skip?"), L("BC", "BC")),
             new("paging-contract-v1", "paging-contract-policy", "transfer", L("Граница страницы", "Across the page boundary"),
                L("GET /events?offset=N&limit=L возвращает по порядку срез [A,B,C,D,E]. Введи три проверки «offset,limit:ID» (например 0,2:AB; для пустой страницы используй -). Покрой начальную страницу, неполную последнюю и запрос за концом. Обе корректные версии должны пройти, даже если у другой добавилось поле trace. Найди три дефекта: неверное смещение после первой страницы, потерю короткого хвоста и возврат первой страницы вместо пустой.", "GET /events?offset=N&limit=L returns an ordered slice of [A,B,C,D,E]. Write three offset,limit:IDs assertions (e.g. 0,2:AB; use - for empty). Cover first, partially filled last and out-of-range pages. Accept both correct versions even if one adds a trace field. Detect shifted non-first pages, dropped short tails and wrapping to the first page when empty."), [], "paging-contract-v1", L("Сколько элементов пропускает offset?", "How many entries does offset skip?"), L("Проверяй только обещанный порядок идентификаторов. Включи запросы со смещением 0, у конца и за концом.", "Assert ordered IDs, not incidental fields. Query offset zero, just before the end and beyond it."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0].Length > 20 ||
            p[1].Length > 20 ||
            p[2].Length > 20 ||
            p[3] is not ("snapshot" or "ids"))
            throw new ArgumentException("invalid_plan");
        var tests = new List<(int Offset,int Limit,string Ids)>();
        foreach (var spec in p.Take(3))
        {
            var cells = spec.Split(',',':');
            if (cells.Length != 3 || !int.TryParse(cells[0], out int offset) || offset is <0 or >9 ||
                !int.TryParse(cells[1], out int limit) || limit is <1 or >5)
                return [new("Format",["offset,limit:IDs"],false)];
            tests.Add((offset,limit,cells[2].Trim().ToUpperInvariant()));
        }
        Trial Check(string version)
        {
            var trace = new List<string>();
            bool rejected = false;
            foreach (var (n,l,expected) in tests)
            {
                int skip = version switch { "wrap" when n>=5 => 0, "shift" when n is >0 and <5 => n-1, _=>n };
                string actual = string.Concat("ABCDE".Skip(skip).Take(l));
                if (actual == "" || version == "tail" && actual.Length < l) actual = "-";
                if (version == "v2" && p[3]=="snapshot") actual += " + trace";
                trace.Add($"{n},{l} → {actual} / {expected}");
                rejected |= actual != expected;
            }
            bool valid = version is "v1" or "v2";
            trace.Add((rejected?"REJECT":"ACCEPT")+" / "+(valid?"ACCEPT":"REJECT"));
            return new(version,trace.ToArray(),rejected != valid);
        }
        Trial[] sample = [Check("v1"),Check("v2"),Check("tail")];
        if (!assess) return sample;
        return [..sample,Check("shift"),Check("wrap"),
            new("offset",["offset = 0"],tests.Any(t=>t.Offset==0))];
    }
}
