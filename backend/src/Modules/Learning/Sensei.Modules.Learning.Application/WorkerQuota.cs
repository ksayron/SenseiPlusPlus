namespace Sensei.Modules.Learning.Application;

public static class WorkerQuota
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("bulkhead-pool", 2, "bulkhead-pool-1", "architecture-resilience-bulkheads",
            L("Заказы стоят за письмами", "Orders stuck behind emails"), L("Раздели шесть воркеров между заказами и медленной рассылкой.", "Share six workers between checkout and a slow mailing job."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Все воркеры заняты до 120 мс. Когда впервые стартует приоритетный заказ?", "All workers are busy until 120 ms. When can a priority order first start?"), [new("o0", L("10 ms", "10 ms")), new("o1", L("120 ms", "120 ms")), new("o2", L("40 ms", "40 ms"))], "o1",
                L("Сколько воркеров гарантированно останется на 10-й миллисекунде?", "How many workers remain at 10 ms?"), L("120 ms", "120 ms")),
             new("bulkhead-pool-v1", "bulkhead-pool-policy", "transfer", L("Заказы стоят за письмами", "Orders stuck behind emails"),
                L("В 0 мс пришла пачка писем (по 120 мс), в 10 мс — заказы (по 40 мс). На 6 воркерах без прерываний заверши до 6 заказов не позднее 90 мс, до 8 писем — не позднее 360 мс. Очереди FIFO, без потерь. Приоритеты не прерывают занятого воркера.", "At 0 ms emails arrive (120 ms each). At 10 ms orders arrive (40 ms each). Six nonpreemptive workers must complete up to 6 orders by 90 ms and up to 8 emails by 360 ms. FIFO per queue, no drops. Priority cannot interrupt running work."), [], "bulkhead-pool-v1", L("Сколько воркеров гарантированно останется на 10-й миллисекунде?", "How many workers remain at 10 ms?"), L("Резервируй три воркера заказам и три почте. Или ограничь параллелизм почты тремя воркерами, позволяя заказам использовать свободные места.", "Reserve three workers for each class, or cap mail at three and let checkout use the rest."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("1" or "2" or "3" or "4" or "5" or "6") ||
            p[1] is not ("1" or "2" or "3" or "4" or "5" or "6") ||
            p[2] is not ("wait" or "drop"))
            throw new ArgumentException("invalid_plan");
        Trial Sim(int mail, int orders)
        {
            var trace = new List<string>();
            var jobs = new List<(bool Order,int Finish)>();
            int m = mail, n = orders;
            for (int time=0; time<=360; time+=10)
            {
                foreach (var order in new[]{true,false})
                {
                    if (order && time < 10) continue;
                    int active = jobs.Count(j=>j.Finish>time);
                    int limit = int.Parse(p[order?1:0]) - jobs.Count(j=>j.Finish>time && j.Order==order);
                    int run = Math.Min(Math.Min(limit,6-active),order?n:m);
                    if (run>0)
                    {
                        int finish = time + (order?40:120);
                        for (int j=0;j<run;j++) jobs.Add((order,finish));
                        trace.Add($"{time} → {finish} ms · {(order?"order":"mail")} × {run}");
                        if(order) n-=run; else m-=run;
                    }
                    if (p[2]=="drop") {if(order)n=0;else m=0;}
                }
            }
            int okOrders=jobs.Count(j=>j.Order && j.Finish<=90), okMail=jobs.Count(j=>!j.Order && j.Finish<=360);
            trace.Add($"≤ 90 ms: {okOrders}/{orders} · ≤ 360 ms: {okMail}/{mail}");
            return new($"Mail ×{mail}, orders ×{orders}",trace.ToArray(),okOrders==orders && okMail==mail);
        }
        Trial[] sample=[Sim(2,2),Sim(8,6),Sim(6,5)];
        return assess ? [..sample,Sim(7,6),Sim(8,1)] : sample;
    }
}
