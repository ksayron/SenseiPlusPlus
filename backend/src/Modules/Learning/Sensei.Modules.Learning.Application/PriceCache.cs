namespace Sensei.Modules.Learning.Application;

// One SKU, absolute TTL, logical time. No Redis server, timers or external calls.
public static class PriceCache
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("redis-price",2,"price-1","redis-integration",
            L("Старая цена в Redis","A stale price in Redis"),
            L("Удержите цену актуальной после обновлений и не перегрузите базу данных.","Keep a cached price fresh without overloading the database."),
            "lab",null,[],[],
            [new("late-fill","choice","learning",L("Запоздалый ответ","A late cache fill"),
             L("При промахе запрос прочитал 90 из БД. Цена изменилась на 120, обработчик удалил ключ. Затем первый запрос выполнил SET 90 с TTL 60 с. Что увидит следующий GET через секунду?",
               "On a miss a request read 90 from the DB. The price changed to 120 and the consumer deleted the key. Then the first request ran SET 90 with a 60s TTL. What will GET see one second later?"),
             [new("miss",L("Промах","Miss")),new("old","90"),new("new","120")],"old",
             L("Сравните порядок DEL и SET.","Compare the order of DEL and SET."),
             L("Удаление произошло раньше поздней записи. TTL отсчитывается от SET.","The delete happened before the late write. TTL starts at SET.")),
             new("price-v1","price-policy","transfer",L("Кэш карточки товара","Product page cache"),
             L("Модель одного товара. После доставленного события все следующие чтения должны видеть текущую цену. При потере события допустимо устаревание менее 5 с. Бюджет: максимум 2 чтения БД на прогон. TTL абсолютный, каждое SET начинает новый срок. Версии растут независимо от цены.",
             "One-product model. Reads after a delivered event must see the latest price. After a lost event, staleness must stay below 5s. Budget: at most 2 DB reads per run. TTL is absolute and restarts on SET. Versions increase independently of price."),
             [],"price-v1",L("Что остаётся после DEL, с чем сравнить поздний SET?","After DEL, what remains to check a late SET against?"),
             L("Событие удаляет или заменяет цену. Храните максимальную версию отдельно и атомарно отклоняйте устаревшие записи. TTL ограничивает последствия потери события, но слишком короткий TTL увеличивает нагрузку.",
               "Invalidate or replace the price on events. Keep a separate version watermark and atomically reject older writes. TTL bounds a missed event, but too short a TTL increases load."))]);
    }

    public sealed record Trial(string Case,int Reads,int Stale,string[] Trace,bool Passed);
    public static Trial[] Run(string? source,bool assess)
    {
        var p=(source??"").Split('|');
        if(p.Length!=3 || p[0] is not ("1" or "5" or "60") || p[1] is not ("none" or "delete" or "refresh")
            || p[2] is not ("blind" or "current" or "fence")) throw new ArgumentException("invalid_price_policy");
        var ttl=int.Parse(p[0],System.Globalization.CultureInfo.InvariantCulture);
        Trial Sim(string scenario,int price,int spacing)
        {
            int reads=0,stale=0,expires=0,watermark=0;
            var trace=new List<string>();
            var db=(Version:1,Price:90);
            (int Version,int Price)? cached=null;
            void Write(int t,(int Version,int Price) value,bool delete=false)
            {
                if(t>=expires) cached=null;
                var floor=p[2] switch { "fence"=>watermark,"current"=>cached?.Version??0,_=>0 };
                if(value.Version<floor){trace.Add($"{t}s · v{value.Version} < v{floor} → SKIP");return;}
                watermark=value.Version;
                cached=delete?null:value;
                expires=t+ttl;
                trace.Add($"{t}s · {(delete?"DEL":"SET "+value.Price)} v{value.Version}");
            }
            void Get(int t,bool requireFresh=true)
            {
                if(t>=expires) cached=null;
                if(cached==null){reads++;trace.Add($"{t}s · MISS → DB");Write(t,db);}
                var wrong=cached?.Price!=db.Price && requireFresh;
                if(wrong)stale++;
                trace.Add($"{t}s · GET {cached?.Price}"+(wrong?$" ≠ {db.Price}":""));
            }
            void Event(int t,(int Version,int Price) value)
            {
                trace.Add($"{t}s · EVENT v{value.Version}");
                if(p[1]!="none")Write(t,value,p[1]=="delete");
            }
            var old=db;
            if(scenario=="fill"){reads++;trace.Add("0s · DB 90 → …");}else Get(0);
            if(scenario=="hot"){
                for(var t=spacing;t<=8;t+=spacing)Get(t);
            }else{
                db=(2,price);
                trace.Add($"1s · COMMIT {price} v2");
                if(scenario=="lost"){
                    trace.Add("1s · EVENT ×");
                    Get(2,false);Get(6);
                }else{
                    Event(1,db);
                    if(scenario=="fill")Write(2,old);
                    if(scenario=="order")Event(2,old);
                    Get(2);Get(3);
                }
            }
            return new(scenario,reads,stale,trace.ToArray(),reads<=2 && stale==0);
        }
        Trial[] demo=[Sim("hot",120,1),Sim("fill",120,1),Sim("lost",120,1)];
        return assess?[..demo,Sim("order",70,1),Sim("update",70,1),Sim("hot",70,2),Sim("fill",70,1)]:demo;
    }
}
