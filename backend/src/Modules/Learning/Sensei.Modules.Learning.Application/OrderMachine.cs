namespace Sensei.Modules.Learning.Application;

public static class OrderMachine
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("order-transitions", 2, "order-transitions-1", "architecture-boundaries-state-machines",
            L("Два финала заказа", "Two terminal states"), L("Исправь переходы заказа: после отмены нельзя отгружать, после отправки нельзя отменять.", "Fix order transitions: do not ship after cancellation or cancel after dispatch."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Заказ в Paid получает cancel и ещё один cancel. Сколько возвратов?", "A Paid order receives cancel twice. Refund count?"), [new("o0", L("0", "0")), new("o1", L("1", "1")), new("o2", L("2", "2"))], "o1",
                L("Проверь, откуда разрешён каждый переход.", "Check which states allow each transition."), L("1", "1")),
             new("order-transitions-v1", "order-transitions-policy", "transfer", L("Два финала заказа", "Two terminal states"),
                L("Собери автомат. Заказ начинается в New. pay переводит в Paid, ship возможен только из Paid. cancel разрешён из New и Paid, но во втором случае нужен один возврат. Shipped и Cancelled окончательны. Невозможные и повторные события игнорируются. За каждый переход фиксируется ровно один эффект.", "Build a state machine. Orders start New. pay moves to Paid; ship requires Paid. cancel works in New or Paid, with exactly one refund in Paid only. Shipped and Cancelled are final. Ignore invalid and repeated events. Each valid transition emits one effect."), [], "order-transitions-v1", L("Проверь, откуда разрешён каждый переход.", "Check which states allow each transition."), L("Ограничь платёж состоянием New, отправку состоянием Paid. Раздели простую отмену и отмену с возвратом. Из обоих конечных состояний переходов нет.", "Pay only in New, ship only in Paid. Distinguish cancellation with and without refund. Both terminal states have no outgoing transitions."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("any" or "new" or "open") ||
            p[1] is not ("open" or "paid" or "any") ||
            p[2] is not ("refund" or "cancel" or "auto") ||
            p[3] is not ("refund" or "cancel" or "auto"))
            throw new ArgumentException("invalid_plan");
        Trial Check(string events,string end,string expected)
        {
            string state="New", effects="";
            var trace=new List<string>();
            foreach (string e in events.Split(' '))
            {
                string prior=state, effect="";
                bool Allowed(string rule,string from) => rule=="any" || state==from || rule=="open" && state is "New" or "Paid";
                if(e=="pay" && Allowed(p[0],"New")) {state="Paid";effect="P";}
                if(e=="ship" && Allowed(p[1],"Paid")) {state="Shipped";effect="S";}
                if(e=="cancel" && state is "New" or "Paid")
                {
                    string action=p[state=="New"?2:3];
                    effect=action=="refund" || action=="auto" && state=="Paid" ? "R" : "C";
                    state="Cancelled";
                }
                effects+=effect;
                trace.Add($"{prior} + {e} → {state} [{effect}]");
            }
            trace.Add($"{state} / {end} · {effects} / {expected}");
            return new(events,trace.ToArray(),state==end && effects==expected);
        }
        Trial[] sample=[Check("pay ship","Shipped","PS"),Check("pay cancel cancel","Cancelled","PR"),Check("ship cancel","Cancelled","C")];
        return assess ? [..sample,Check("pay pay ship cancel","Shipped","PS"),Check("cancel pay ship","Cancelled","C"),Check("pay ship ship pay","Shipped","PS")] : sample;
    }
}
