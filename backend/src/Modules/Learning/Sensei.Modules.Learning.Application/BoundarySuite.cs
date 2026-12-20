namespace Sensei.Modules.Learning.Application;

public static class BoundarySuite
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("fee-tests", 2, "fee-tests-1", "csharp-60-01-tests",
            L("Поймай ошибку на границе", "Catch the boundary regression"), L("Спроектируй набор тестов доставки, который обнаружит четыре разных регрессии.", "Design shipping tests that catch four different regressions."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Все тесты проходят и с правильной, и со сломанной реализацией. Что это значит?", "Tests pass with correct and broken implementations. What does this tell us?"), [new("o0", L("Ошибки нет", "No bug")), new("o1", L("Набор не отличает эти версии", "Suite does not distinguish the versions")), new("o2", L("Нужно больше повторов", "Run it more times"))], "o1",
                L("Сравни соседние значения по обе стороны порога.", "Compare adjacent totals on both sides of each threshold."), L("Набор не отличает эти версии", "Suite does not distinguish the versions")),
             new("fee-tests-v1", "fee-tests-policy", "transfer", L("Поймай ошибку на границе", "Catch the boundary regression"),
                L("Доставка: при сумме заказа 0–49 стоит 7, при 50–99 стоит 3, при 100–200 бесплатна. Впиши четыре пары «сумма:тариф», например 25:7. Набор должен пропускать корректную функцию и ловить сдвиг любой границы на 1 в любую сторону.", "Shipping fee: totals 0–49 cost 7; 50–99 cost 3; 100–200 ship free. Enter four total:fee pairs, e.g. 25:7. Accept correct pricing and detect either boundary moving one unit in either direction."), [], "fee-tests-v1", L("Сравни соседние значения по обе стороны порога.", "Compare adjacent totals on both sides of each threshold."), L("Для каждой границы возьми последнее значение старого тарифа и первое значение нового. Сверяй ожидаемый тариф с договором, а не с тестируемой функцией.", "For each threshold use the last total in the old tier and the first in the new one. Derive expected fees from the contract, not the implementation."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0].Length > 20 ||
            p[1].Length > 20 ||
            p[2].Length > 20 ||
            p[3].Length > 20)
            throw new ArgumentException("invalid_plan");
        var assertions = new List<(int Total,int Fee)>();
        foreach (var row in p)
        {
            var cells = row.Split(':');
            if (cells.Length != 2 || !int.TryParse(cells[0], out int total) || total is < 0 or > 200 ||
                !int.TryParse(cells[1], out int fee) || fee is < 0 or > 200)
                return [new("Format", ["0…200 : 0…200"], false)];
            assertions.Add((total, fee));
        }
        Trial Check(int a, int b, bool correct = false)
        {
            var trace = new List<string>();
            bool rejected = false;
            foreach (var (total, fee) in assertions)
            {
                int actual = total < a ? 7 : total < b ? 3 : 0;
                rejected |= actual != fee;
                trace.Add($"Fee({total}) → {actual} / {fee}");
            }
            trace.Add((rejected ? "REJECT" : "ACCEPT") + " / " + (correct ? "ACCEPT" : "REJECT"));
            return new($"Fee · {a}, {b}", trace.ToArray(), rejected != correct);
        }
        Trial[] sample = [Check(50,100,true), Check(51,100), Check(50,99)];
        return assess ? [..sample, Check(49,100), Check(50,101)] : sample;
    }
}
