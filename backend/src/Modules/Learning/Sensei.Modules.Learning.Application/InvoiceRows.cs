namespace Sensei.Modules.Learning.Application;

public static class InvoiceRows
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("invoice-totals", 2, "invoice-totals-1", "sql-queries-joins",
            L("Заказ, которого нет в отчёте", "A missing invoice"), L("Исправь отчёт: платежи размножаются после JOIN, а пустые заказы исчезают.", "Repair a report that multiplies payments after a join and drops empty orders."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Две строки и три платежа одного заказа. Сколько строк после двух обычных JOIN по orderId?", "Two lines and three payments on one order. How many rows after two raw joins on orderId?"), [new("o0", L("5", "5")), new("o1", L("6", "6")), new("o2", L("2", "2"))], "o1",
                L("Какая уникальность нужна до соединения?", "Which side is unique before the join?"), L("6", "6")),
             new("invoice-totals-v1", "invoice-totals-policy", "transfer", L("Заказ, которого нет в отчёте", "A missing invoice"),
                L("Orders(id), Lines(orderId, amount), Payments(orderId, amount). Выдай по строке на заказ: сумму строк и сумму оплат, по нулю для отсутствующих. Равные суммы могут быть разными платежами. Настрой источник обеих сторон JOIN, сохранение пустых заказов и итоговый SUM.", "Orders(id), Lines(orderId, amount), Payments(orderId, amount). Return one row per order with both sums, zero when missing. Equal amounts may be independent payments. Configure both joined inputs, retention of empty rows and how amounts are summed."), [], "invoice-totals-v1", L("Какая уникальность нужна до соединения?", "Which side is unique before the join?"), L("Сверни обе стороны до одной суммы на заказ до LEFT JOIN. Или возьми обе суммы отдельными коррелированными подзапросами. COALESCE заменяет отсутствующие значения нулём.", "Aggregate both sides to one total per order before left joining, or use correlated scalar sums. Coalesce missing values to zero."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("raw" or "group" or "scalar") ||
            p[1] is not ("raw" or "group" or "scalar") ||
            p[2] is not ("inner" or "left") ||
            p[3] is not ("all" or "distinct"))
            throw new ArgumentException("invalid_plan");
        Trial Check(int[] lines,int[] payments)
        {
            string title=$"Lines [{string.Join(",",lines)}] · Payments [{string.Join(",",payments)}]";
            if (p[2]=="inner" && (lines.Length==0 || payments.Length==0))return new(title,["0 rows / 1 row"],false);
            int[] Side(int[] values,string mode)=>mode=="raw"?values.DefaultIfEmpty(0).ToArray():[values.Sum()];
            var joined=(from l in Side(lines,p[0]) from r in Side(payments,p[1]) select (l,r)).ToArray();
            int Sum(IEnumerable<int> values)=>(p[3]=="distinct"?values.Distinct():values).Sum();
            int amount=p[0]=="scalar"?lines.Sum():Sum(joined.Select(t=>t.l));
            int paid=p[1]=="scalar"?payments.Sum():Sum(joined.Select(t=>t.r));
            return new(title,[$"rows: {joined.Length}",$"Lines {amount} / {lines.Sum()}",$"Payments {paid} / {payments.Sum()}"],amount==lines.Sum() && paid==payments.Sum());
        }
        Trial[] sample=[Check([20,10],[5,5,8]),Check([],[4]),Check([9,9],[])];
        return assess ? [..sample,Check([],[]),Check([12,12,8],[6,6]),Check([2],[1,1])] : sample;
    }
}
