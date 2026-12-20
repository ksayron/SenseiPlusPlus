namespace Sensei.Modules.Learning.Application;

public static class RevenuePipe
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("revenue-pipe", 2, "revenue-pipe-1", "mongodb-aggregation",
            L("Выручка по магазинам", "Revenue by store"), L("Собери pipeline для оплаченных позиций с учётом количества и возвратов.", "Aggregate paid lines by quantity while excluding returned lines."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Заказ с тремя позициями проходит $unwind items. Сколько документов на выходе?", "An order with three items goes through $unwind items. Output count?"), [new("o0", L("1", "1")), new("o1", L("3", "3")), new("o2", L("0", "0"))], "o1",
                L("Фильтр отбирает документы целиком или отдельные элементы?", "Does a filter select whole documents or individual elements?"), L("3", "3")),
             new("revenue-pipe-v1", "revenue-pipe-policy", "transfer", L("Выручка по магазинам", "Revenue by store"),
                L("Заказ содержит store, paid и массив items с полями price, qty, returned. Верни сумму price × qty по каждому магазину только для оплаченных и невозвращённых позиций. Пустые заказы не создают строк. Настрой стадии для симулятора документов.", "Documents contain store, paid and an items array with price, qty, returned. Sum price × qty by store for paid and non-returned lines only. Empty orders create no group. Configure the document pipeline simulator."), [], "revenue-pipe-v1", L("Фильтр отбирает документы целиком или отдельные элементы?", "Does a filter select whole documents or individual elements?"), L("Проверяй paid до или после $unwind. Поле returned фильтруй для каждой развёрнутой позиции. Суммируй произведения по store.", "Match paid before or after unwind. Filter returned per expanded item and sum the products by store."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("pre" or "post" or "off") ||
            p[1] is not ("doc" or "line" or "all") ||
            p[2] is not ("price" or "product" or "qty") ||
            p[3] is not ("store" or "all"))
            throw new ArgumentException("invalid_plan");
        Trial Check(string title,string expected,params (string Store,bool Paid,(int Price,int Qty,bool Returned)[] Lines)[] docs)
        {
            var trace=new List<string>();
            var totals=new SortedDictionary<string,int>(StringComparer.Ordinal);
            foreach(var doc in docs)
            {
                trace.Add($"{doc.Store} paid={doc.Paid} [{string.Join(",",doc.Lines.Select(x=>$"{x.Price}×{x.Qty}{(x.Returned?" R":"")}"))}]");
                if(p[0]=="pre"&&!doc.Paid || p[1]=="doc"&&!doc.Lines.Any(t=>!t.Returned))continue;
                foreach(var line in doc.Lines)
                {
                    if(p[0]=="post"&&!doc.Paid || p[1]=="line"&&line.Returned) continue;
                    string group=p[3]=="store"?doc.Store:"all";
                    totals[group]=totals.GetValueOrDefault(group)+(p[2] switch {"qty"=>line.Qty,"product"=>line.Qty*line.Price,_=>line.Price});
                }
            }
            var output=string.Join(", ",totals.Select(k=>$"{k.Key}:{k.Value}"));
            trace.Add($"{{{output}}} / {{{expected}}}");
            return new(title,trace.ToArray(),output==expected);
        }
        Trial[] sample=[Check("A","A:18",("A",true,[(6,3,false),(5,1,true)])),
            Check("A+B","A:5, B:8",("A",true,[(5,1,false)]),("B",true,[(4,2,false)])),
            Check("B","",("B",false,[(9,1,false)]),("B",true,[]))];
        return assess ? [..sample,Check("A+A","A:13",("A",true,[(5,2,false)]),("A",true,[(3,1,false)]))] : sample;
    }
}
