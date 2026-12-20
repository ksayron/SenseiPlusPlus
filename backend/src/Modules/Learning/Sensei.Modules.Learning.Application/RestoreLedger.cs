namespace Sensei.Modules.Learning.Application;

public static class RestoreLedger
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("restore-orders", 2, "restore-orders-1", "postgresql-backup",
            L("Восстановление до ошибочной записи", "Recover before the bad write"), L("Собери цепочку восстановления, не потеряв последнюю подтверждённую продажу.", "Recover the last confirmed sale without replaying the accidental write."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Снимок на метке 12. С какой записи продолжаем восстановление?", "The snapshot ends at 12. Which record comes next?"), [new("o0", L("12", "12")), new("o1", L("13", "13")), new("o2", L("14", "14"))], "o1",
                L("Какая последняя запись уже есть в снимке?", "What is the last change already included?"), L("13", "13")),
             new("restore-orders-v1", "restore-orders-policy", "transfer", L("Восстановление до ошибочной записи", "Recover before the bad write"),
                L("База на метке 10 содержит 40 заказов, на 12 уже 43. Журнал: 11 +2, 12 +1, 13 +4, 14 +2, 15 ошибочно обнуляет счётчик. Резервный снимок 16 сделан после инцидента. Выбери базу, источник WAL и границу; остановись ровно на 14 даже при других объёмах продаж. Локальный WAL иногда имеет пропуски, архив полон.", "Base 10 holds 40 orders; base 12 holds 43. Journal: 11 +2, 12 +1, 13 +4, 14 +2, 15 accidentally resets the counter. Backup 16 is after the incident. Choose a base, WAL source and stop boundary; land exactly on 14 even when sales vary. Local WAL may have gaps; archive is complete."), [], "restore-orders-v1", L("Какая последняя запись уже есть в снимке?", "What is the last change already included?"), L("Нужна непрерывная цепочка с первого изменения после снимка по 14 включительно. Снимок после инцидента нельзя отмотать вперёд проигрыванием WAL.", "Replay every change after the base through 14 inclusive. Forward replay cannot undo an incident already in a snapshot."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("10" or "12" or "16") ||
            p[1] is not ("local" or "archive" or "both") ||
            p[2] is not ("13" or "14" or "15") ||
            p[3] is not ("include" or "exclude"))
            throw new ArgumentException("invalid_plan");
        Trial Replay(int gap, int lastSale)
        {
            int cursor = int.Parse(p[0]), count = cursor switch { 10 => 40, 12 => 43, _ => 1 };
            int stop = int.Parse(p[2]) - (p[3] == "exclude" ? 1 : 0);
            var log = new List<string> { $"Base {cursor} · {count}" };
            while (cursor < stop)
            {
                int next = cursor + 1;
                if (gap == next && p[1] == "local") { log.Add($"WAL {next} missing"); break; }
                var src = p[1] == "archive" || next == gap ? "archive" : "local";
                count = next switch { 11 => count+2, 12 => count+1, 13 => count+4, 14 => count+lastSale, _ => 0 };
                log.Add($"{src} WAL {next} → {count}");
                cursor++;
            }
            log.Add($"WAL {cursor} / 14 · orders {count} / {47+lastSale}");
            return new($"WAL {gap switch {0 => "OK", _ => "-" + gap}} · +{lastSale}", log.ToArray(), cursor == 14 && count == 47+lastSale);
        }
        Trial[] sample = [Replay(0,2), Replay(13,2), Replay(11,5)];
        return assess ? [..sample, Replay(14,3), Replay(12,6)] : sample;
    }
}
