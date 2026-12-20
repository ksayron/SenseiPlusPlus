namespace Sensei.Modules.Learning.Application;

public static class OffsetCursor
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("offset-cursor", 2, "offset-cursor-1", "kafka-offsets",
            L("Рестарт посреди пачки", "A restart mid-batch"), L("Рассчитай точки возобновления трёх разделов после параллельной обработки.", "Set restart positions for three partitions after parallel processing."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Единственная запись 17 успешно обработана. С какого offset читать дальше?", "The only record at 17 finished. Which offset comes next?"), [new("o0", L("17", "17")), new("o1", L("18", "18")), new("o2", L("16", "16"))], "o1",
                L("Где первая дыра в завершённом префиксе?", "Where is the first hole in the completed prefix?"), L("18", "18")),
             new("offset-cursor-v1", "offset-cursor-policy", "transfer", L("Рестарт посреди пачки", "A restart mid-batch"),
                L("Введи offset, с которого каждая партиция продолжит чтение после рестарта. Диапазон включительный; ✓ обработано, × ещё нет. Нельзя пропустить незавершённое или заново читать уже обработанный непрерывный префикс. Повторный эффект для одной пары (партиция, offset) недопустим. При повторном чтении выбери способ записи. Сохраняй ровно одно число на партицию.", "Enter the offset each partition must read next on restart. Inclusive ranges; ✓ finished, × unfinished. Never skip unfinished records or replay a completed contiguous prefix. Prevent duplicate effects per (partition, offset) when replaying. Select a write strategy. Save exactly one number per partition."), [], "offset-cursor-v1", L("Где первая дыра в завершённом префиксе?", "Where is the first hole in the completed prefix?"), L("P0: первая дыра на 42, поэтому 43 и 44 придут повторно. P1: после 92 читаем 93. P2: не завершена первая запись 7.", "P0: first gap at 42, so 43 and 44 replay. P1: resume after 92 at 93. P2: first record 7 remains unfinished."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0].Length > 20 ||
            p[1].Length > 20 ||
            p[2].Length > 20 ||
            p[3] is not ("append" or "upsert" or "unique"))
            throw new ArgumentException("invalid_plan");
        Trial Resume(int i,int first,string records)
        {
            if(!int.TryParse(p[i],out int cursor) || cursor<first || cursor>first+records.Length)
                return new($"P{i}",[$"{first}…{first+records.Length}"],false);
            int next=first+records.TakeWhile(c=>c=='+').Count();
            bool once=true;
            var trace=new List<string>();
            for(int j=0;j<records.Length;j++)
            {
                int offset=first+j;
                string outcome = offset<cursor ? records[j]=='+'?"done":"SKIPPED"
                    : offset<next?"avoidable replay":records[j]=='+'?"replay":"retry";
                if (offset>=cursor && records[j]=='+' && p[3]=="append") {once=false;outcome="DUPLICATE";}
                trace.Add($"{offset} · {outcome}");
            }
            return new($"P{i} → {cursor}",trace.ToArray(),cursor==next && once);
        }
        return [Resume(0,40,"++-++"),Resume(1,90,"+++"),Resume(2,7,"-+-")];
    }
}
