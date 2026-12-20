namespace Sensei.Modules.Learning.Application;

public static class LocalTransaction
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("ado-transfer", 2, "ado-transfer-1", "ado-transactions",
            L("Две команды, одна операция", "Two commands, one operation"), L("Исправь перемещение товара между складами при ошибке второй команды.", "Fix stock transfers when the second command fails."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Может ли Rollback(tx) отменить запись в другом соединении с автокоммитом?", "Can Rollback(tx) undo an autocommit on a separate connection?"), [new("o0", L("Да", "Yes")), new("o1", L("Нет", "No")), new("o2", L("Только при отмене", "Only on cancellation"))], "o1",
                L("В какой транзакции выполнилась каждая запись?", "Which transaction executed each write?"), L("Нет", "No")),
             new("ado-transfer-v1", "ado-transfer-policy", "transfer", L("Две команды, одна операция", "Two commands, one operation"),
                L("На A 12 коробок, на B 3. Перенеси 4 с помощью двух DbCommand. При сбое или отмене обе стороны должны остаться без изменений. Connection A открывает локальную транзакцию tx. Независимое соединение выполняет автокоммит. В конце нельзя оставлять открытую транзакцию.", "A holds 12 boxes, B holds 3. Move 4 via two DbCommands. On failure or cancellation, keep both unchanged. Connection A starts local transaction tx. An independent connection autocommits. Never leave a transaction open."), [], "ado-transfer-v1", L("В какой транзакции выполнилась каждая запись?", "Which transaction executed each write?"), L("Обе команды привяжи к одному соединению и транзакции. Commit после обеих. При ошибке откати изменения и освободи ресурсы.", "Bind both commands to the same connection and transaction. Commit after both succeed. On error, roll back and release resources."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("tx" or "auto") ||
            p[1] is not ("tx" or "auto") ||
            p[2] is not ("first" or "last") ||
            p[3] is not ("rollback" or "dispose" or "open"))
            throw new ArgumentException("invalid_plan");
        Trial Move(int stop,int qty)
        {
            int[] durable=[12,3], changes=[0,0];
            bool open=true,ok=true;
            var trace=new List<string>();
            void Commit(){open=false;durable[0]+=changes[0];durable[1]+=changes[1];trace.Add("COMMIT");}
            for(int i=0;i<2;i++)
            {
                if(stop==i){ok=false;break;}
                int delta=i==0?-qty:qty;
                if(p[i]=="auto")durable[i]+=delta;
                else if(open)changes[i]+=delta;
                else {trace.Add("tx closed");ok=false;break;}
                trace.Add($"{(i==0?"A":"B")} {delta:+0;-0} · {p[i]}");
                if(i==0 && p[2]=="first")Commit();
            }
            if(stop==2)ok=false;
            if(ok&&open)Commit();
            if(!ok&&open&&p[3]!="open"){open=false;trace.Add("ROLLBACK");}
            int moved=stop<0?qty:0;
            trace.Add($"A {durable[0]}/{12-moved} · B {durable[1]}/{3+moved} · tx {(open?"open":"closed")}");
            return new(stop switch {-1=>"A → B",0=>"cancel",1=>"B error",_=>"cancel before commit"},trace.ToArray(),
                !open && ok==(stop<0) && durable[0]==12-moved && durable[1]==3+moved);
        }
        Trial[] sample=[Move(-1,4),Move(1,4),Move(2,4)];
        return assess ? [..sample,Move(0,4),Move(-1,7),Move(2,7)] : sample;
    }
}
