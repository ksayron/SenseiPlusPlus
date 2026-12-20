namespace Sensei.Modules.Learning.Application;

public static class CheckoutTrace
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("trace-checkout",2,"trace-1","telemetry-tracing",
            L("Медленная корзина","Slow checkout"),
            L("Найдите узкое место на временной шкале и ускорьте полный ответ корзины.","Use a waterfall to find the bottleneck and speed up a complete cart response."),
            "lab",null,[],[],
            [new("fork","choice","learning",L("Параллельные вызовы","Parallel calls"),
             L("В 0 мс запущены два вызова. Один длится 80 мс, второй 120 мс. Когда готовы оба результата?",
               "Two calls start at 0 ms. One takes 80 ms, the other 120 ms. When are both ready?"),
             [new("first","80 ms"),new("both","120 ms"),new("sum","200 ms")],"both",
             L("Вызовы пересекаются.","Calls overlap."),
             L("Ожидание заканчивается по последнему ответу.","The last response ends the wait.")),
             new("checkout-v1","trace-policy","transfer",L("Корзина в час пик","Peak-hour cart"),
             L("Симуляция. Для 1–32 товаров верните цены и остатки полностью за ≤180 мс, не занимая больше двух одновременных соединений с БД цен. Выберите на исходной трассе участок для изменения. Сравните результат при разной нагрузке.",
             "Simulation. Return all prices and stock for 1–32 items in ≤180 ms with at most two concurrent price DB connections. Select a span in the original trace to tune. Compare under different loads."),
             [],"checkout-v1",L("Какую работу повторяет длинная ветвь?","Which work repeats on the long branch?"),
             L("Корзина ждёт наиболее долгую ветвь. Объединяйте повторные запросы цен в пачки, учитывая лимит соединений и время одной пачки.",
               "Checkout waits for its longest branch. Batch repeated price calls within the connection budget and per-batch deadline."))]);
    }

    public sealed record Span(string Name,int Start,int Duration);
    public sealed record Trial(int Items,int Total,int Returned,int Peak,Span[] Spans,bool Passed);
    public static Trial[] Run(string? source,bool assess)
    {
        var p=(source??"").Split('|');
        if(p.Length!=4 || p[0] is not ("cart" or "stock" or "price") || p[1] is not ("1" or "4" or "8" or "16")
            || p[2] is not ("1" or "2" or "4") || p[3] is not ("50" or "90" or "200"))
            throw new ArgumentException("invalid_trace_policy");
        int N(int i)=>int.Parse(p[i],System.Globalization.CultureInfo.InvariantCulture);
        Trial Sim(int items,int latency,int stock)
        {
            // Fixed request overhead 12 + 8. Only the leaf price client fans out over items.
            var batch=p[0]=="price"?N(1):1;
            var workers=new int[p[0]=="price"?N(2):1];
            var calls=new List<Span>();
            int returned=0;
            for(int i=0;i<items;i+=batch)
            {
                var count=Math.Min(batch,items-i);
                var slot=Array.IndexOf(workers,workers.Min());
                int cost=latency+2*count,elapsed=Math.Min(cost,p[0]=="price"?N(3):200);
                calls.Add(new(cost==elapsed?"SELECT":"timeout",12+workers[slot],elapsed));
                workers[slot]+=elapsed;
                if(cost==elapsed) returned+=count;
            }
            var time=workers.Max();
            var stockTime=p[0]=="stock"?Math.Min(stock,N(3)):stock;
            var wall=20+Math.Max(stockTime,time);
            if(stockTime<stock) returned=0;
            if(p[0]=="cart" && N(3)<wall)
            {
                // Parent cancels downstream work at the request deadline.
                wall=N(3);returned=0;
                time=Math.Min(time,wall-12);stockTime=Math.Min(stockTime,wall-12);
                calls=calls.Where(c=>c.Start<wall).Select(c=>c.Start+c.Duration>wall?new Span("cancel",c.Start,wall-c.Start):c).ToList();
            }
            int peak=calls.Max(c=>calls.Count(x=>x.Start<=c.Start && x.Start+x.Duration>c.Start));
            return new(items,wall,returned,peak,[new("cart",0,wall),new("stock",12,stockTime),new("price",12,time),..calls],
                wall<=180 && returned==items && peak<=2);
        }
        Trial[] visible=[Sim(12,40,65),Sim(32,40,94),Sim(1,38,124)];
        return assess?[..visible,Sim(31,45,91),Sim(17,42,110),Sim(29,46,80),Sim(9,43,122)]:visible;
    }
}