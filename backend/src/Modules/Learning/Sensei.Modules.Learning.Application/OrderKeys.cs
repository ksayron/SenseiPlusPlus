namespace Sensei.Modules.Learning.Application;

public static class OrderKeys
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("order-keys", 2, "order-keys-1", "sql-modeling-keys",
            L("Номер строки или ID?", "Line number or ID?"), L("Спроектируй уникальность позиций заказа, не запретив повторный товар.", "Design line uniqueness without banning repeated products."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Две строки одного заказа имеют разные lineNo, но одинаковый SKU. Допустимо?", "Two lines of one order have distinct lineNo values and the same SKU. Allowed?"), [new("o0", L("Нет", "No")), new("o1", L("Да", "Yes")), new("o2", L("Только у первого заказа", "Only on the first order"))], "o1",
                L("В каком контексте lineNo однозначен?", "What is the scope of lineNo?"), L("Да", "Yes")),
             new("order-keys-v1", "order-keys-policy", "transfer", L("Номер строки или ID?", "Line number or ID?"),
                L("Заказ имеет строки с обязательным номером lineNo в пределах заказа. Разные строки могут содержать один SKU. В одной компании несколько филиалов; номер заказа orderNo уникален только в филиале. Автоматический id уникален всегда. Выбери ключ и необходимые ограничения, не запрещая допустимые записи.", "An order has mandatory line numbers (lineNo) scoped to that order. Different lines can share one SKU. An orderNo is unique only within a branch. Auto-generated id values are always distinct. Choose a primary key and constraints without rejecting legal inserts."), [], "order-keys-v1", L("В каком контексте lineNo однозначен?", "What is the scope of lineNo?"), L("Сочетание branch, orderNo, lineNo должно быть уникальным и не содержать NULL. При отдельном id добавь явные UNIQUE и NOT NULL.", "The tuple (branch, orderNo, lineNo) must be unique and non-null. With a surrogate id, add UNIQUE and NOT NULL."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("id" or "short" or "full") ||
            p[1] is not ("none" or "sku" or "short" or "full") ||
            p[2] is not ("required" or "nullable"))
            throw new ArgumentException("invalid_plan");
        Trial Insert(string b,int order,int? line,string sku,bool expected)
        {
            // Every trial starts with (A, 10, 1, tea), plus a fresh auto id.
            bool sameOrder = order==10, sameBranch = b=="A";
            bool Clash(string index) => index switch {
                "short"=>sameOrder && line==1,
                "full"=>sameBranch && sameOrder && line==1,
                "sku"=>sameBranch && sameOrder && sku=="tea",
                _=>false };
            bool notNull = p[2]=="required" || p[0]!="id";
            bool insert = !(notNull && line==null || Clash(p[0]) || Clash(p[1]));
            string Status(bool ok)=>ok?"INSERT":"REJECT";
            return new($"{b}, {order}, {line?.ToString()??"NULL"}, {sku}",
                ["A, 10, 1, tea",$"{Status(insert)} / {Status(expected)}"],insert==expected);
        }
        Trial[] sample=[Insert("A",10,2,"tea",true),Insert("A",10,1,"milk",false),Insert("B",10,1,"tea",true)];
        return assess ? [..sample,Insert("A",11,1,"tea",true),Insert("A",10,null,"tea",false),Insert("B",13,null,"tea",false)] : sample;
    }
}
