namespace Sensei.Modules.Learning.Application;

public static class MissCoordination
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("stampede", 2, "stampede-1", "cache-mechanisms-stampedes",
            L("Один ключ, сто запросов", "One key, a hundred requests"), L("Собери координацию промахов, чтобы соседние ключи не ждали друг друга.", "Coalesce cache misses without making unrelated keys wait."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Запросы A и B к разным ключам должны получить один общий результат?", "Should A and B reads for different keys share a single value?"), [new("o0", L("Да", "Yes")), new("o1", L("Нет", "No")), new("o2", L("Только при сбое", "Only on failure"))], "o1",
                L("Как долго живёт общая работа и что будет с ней после ошибки?", "What owns a shared read, and when is a fault discarded?"), L("Нет", "No")),
             new("stampede-v1", "stampede-policy", "transfer", L("Один ключ, сто запросов", "One key, a hundred requests"),
                L("В 0 мс по холодным ключам одновременно приходят пачки чтений. Одно чтение источника длится 40 мс. Нужно по одному чтению на ключ, ответ за 50 мс и правильное значение для каждого. Отмена первого клиента в 10 мс не отменяет остальных. После ошибки новая пачка должна повторить запрос, не получив старую ошибку.", "At 0 ms batches request cold keys. A source read takes 40 ms. Allow one read per key, correct values and replies within 50 ms. First caller cancellation at 10 ms must not cancel other callers. After a fault the next batch must try again, not inherit the previous error."), [], "stampede-v1", L("Как долго живёт общая работа и что будет с ней после ошибки?", "What owns a shared read, and when is a fault discarded?"), L("Объединяй промахи по ключу, а не для всего кеша. Отменяй ожидание конкретного клиента отдельно, после ошибки освобождай запись для повтора.", "Coalesce per key, not globally. Cancel an individual wait separately. Evict a failed flight so a later caller can retry."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("none" or "key" or "global") ||
            p[1] is not ("caller" or "service" or "waiters") ||
            p[2] is not ("remove" or "keep"))
            throw new ArgumentException("invalid_plan");
        Trial Check(int keys,int clients,bool cancel,bool fault)
        {
            int reads=0, served=0, max=0;
            var trace=new List<string>();
            for(int key=0; key<keys;key++)
            {
                int waiting=clients-(cancel&&key==0?1:0);
                int batches=p[0]=="none"?clients:1;
                int finish=p[0]=="global"?40*(key+1):40;
                bool abandoned=cancel&&key==0&&p[1]=="caller"&&p[0]!="none";
                bool stale=fault&&p[2]=="keep"&&p[0]!="none";
                int ok=abandoned||stale?0:waiting;
                reads+=batches+(fault&&!stale?1:0);
                max=Math.Max(max,finish);
                served+=ok;
                trace.Add($"K{key} · {finish} ms · {ok}/{waiting}"+(stale?" cached error":abandoned?" cancelled":""));
            }
            int budget=keys*(fault?2:1);
            trace.Add($"reads {reads}/{budget} · {max} / ≤50 ms");
            return new($"{keys} × {clients}"+(cancel?" · cancel":"")+(fault?" · retry":""),trace.ToArray(),
                reads==budget && max<=50 && served==keys*clients-(cancel?1:0));
        }
        Trial[] sample=[Check(1,100,false,false),Check(2,8,true,false),Check(1,4,false,true)];
        return assess ? [..sample,Check(4,5,true,false),Check(2,9,false,true)] : sample;
    }
}
