namespace Sensei.Modules.Learning.Application;

// Deterministic two-session READ COMMITTED model, not an SQL interpreter.
// Both buyers can read before either writes. Writes serialize on the inventory row.
public static class TicketRace
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en) => locale == "ru" ? ru : en;
        return new("sql-last-ticket",2,"tickets-1","sql-transactions-isolation",
            L("Последний билет","The last ticket"),
            L("Два покупателя одновременно видят свободное место. Исправьте транзакцию продажи и проверьте повтор после сбоя.",
              "Two buyers see one remaining seat. Repair the sale transaction and test a retry after failure."),
            "lab",null,[],[],
            [new("race","choice","learning",L("Две сессии","Two sessions"),
              L("READ COMMITTED · A и B прочитали остаток 1. Оба выполняют SET seats = 0 по старому значению и создают по брони. Чему равны остаток и число броней после обоих COMMIT?",
                "READ COMMITTED · A and B both read 1. Both execute SET seats = 0 from that snapshot and each inserts a booking. What remains after both commits?"),
              [new("one",L("0 мест, 1 бронь","0 seats, 1 booking")),new("two",L("0 мест, 2 брони","0 seats, 2 bookings")),new("negative",L("−1 место, 2 брони","−1 seat, 2 bookings"))],
              "two",L("Какое значение записывает B?","Which value does B write?"),
              L("B записывает тот же ноль. Проверка только остатка не обнаружит вторую продажу.","B writes zero again. Checking the counter alone misses the extra booking.")),
             new("tickets-v1","ticket-policy","transfer",L("Исправьте продажу","Repair the sale"),
              L("Продайте ровно по одному месту на запрос, пока есть билеты. При сбое перед INSERT повторите продажу целиком. После потери ответа тот же request_id не должен списать ещё одно место. Модель: READ COMMITTED, повтор после завершения первой попытки.",
                "Sell one seat per request while stock lasts. On failure before INSERT, retry the sale. After a lost response the same request_id must not consume another seat. Model: READ COMMITTED, retries after the first attempt ends."),
              [],"tickets-v1",L("Сопоставьте фактические брони и списанные места после повторной попытки.","Compare bookings with stock consumed after the retry."),
              L("Сериализуйте проверку остатка блокировкой строки либо условным UPDATE с проверкой числа строк. Списание и бронь должны откатываться вместе. При повторе верните сохранённый результат по request_id.",
                "Lock the inventory row before reading, or guard the UPDATE and check its row count. Roll back stock and booking together. Replay a committed result by request_id."))]);
    }

    public sealed record Trial(string Case,int Stock,int Left,string[] Sales,string[] Trace,bool Passed);
    public static Trial[] Run(string? source,bool assess)
    {
        var p=(source??"").Split('|');
        if(p.Length!=4 || p[0] is not ("read" or "lock") || p[1] is not ("snapshot" or "guard" or "blind")
            || p[2] is not ("split" or "tx") || p[3] is not ("repeat" or "lookup"))
            throw new ArgumentException("invalid_ticket_policy");
        Trial Race(int stock,string first,string? second,string fault)
        {
            int left=stock;
            var sales=new List<string>();
            var trace=new List<string>();
            var lockRow=p[0]=="lock";
            if(second!=null) trace.Add(lockRow ? $"{second}: WAIT" : $"{second}: SELECT → {stock}");
            void Buy(string id,int snapshot,bool fail)
            {
                if(p[3]=="lookup" && sales.Contains(id)){trace.Add($"{id}: REPLAY"); return;}
                if(lockRow) snapshot=left;
                trace.Add($"{id}: SELECT → {snapshot}");
                if(snapshot==0){trace.Add($"{id}: SOLD OUT");return;}
                if(p[1]=="guard" && left<=0){trace.Add($"{id}: UPDATE 0 → SOLD OUT");return;}
                var prev=left;
                left=(p[1]=="snapshot"?snapshot:left)-1;
                trace.Add($"{id}: UPDATE 1 → {left}");
                if(fail)
                {
                    if(p[2]=="tx") left=prev;
                    trace.Add($"{id}: INSERT ✕ · {(p[2]=="tx"?"ROLLBACK":"UPDATE COMMITTED")} → {left}");
                    return;
                }
                sales.Add(id);
                trace.Add($"{id}: INSERT · COMMIT");
            }
            Buy(first,stock,fault=="rollback");
            if(second!=null) Buy(second,stock,false);
            if(fault!="race"){
                trace.Add(fault=="timeout"?"TIMEOUT → RETRY":"RETRY");
                Buy(first,left,false);
            }
            var expected=Math.Min(stock,second==null?1:2);
            return new(fault,stock,left,sales.ToArray(),trace.ToArray(),
                left>=0 && left+sales.Count==stock && sales.Count==expected && sales.Distinct().Count()==expected);
        }
        Trial[] demo=[Race(1,"A","B","race"),Race(1,"A",null,"rollback"),Race(2,"A",null,"timeout")];
        return assess ? [..demo,Race(0,"B","A","race"),Race(2,"B","A","race"),Race(3,"B",null,"timeout"),Race(2,"B",null,"rollback")] : demo;
    }
}
