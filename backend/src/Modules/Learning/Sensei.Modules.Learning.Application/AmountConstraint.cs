namespace Sensei.Modules.Learning.Application;

public static class AmountConstraint
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("amount-rule", 2, "amount-rule-1", "csharp-50-01-constraints",
            L("NULL прошёл проверку", "NULL passed the check"), L("Настрой ограничения БД так, чтобы черновик можно было сохранить, но нельзя было провести без суммы.", "Allow drafts while preventing final entries without an amount."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Чему равно NULL > 0 в SQL?", "What is NULL > 0 in SQL?"), [new("o0", L("FALSE", "FALSE")), new("o1", L("UNKNOWN", "UNKNOWN")), new("o2", L("TRUE", "TRUE"))], "o1",
                L("Как отсеять именно отсутствующие значения?", "How do you distinguish missing values?"), L("UNKNOWN", "UNKNOWN")),
             new("amount-rule-v1", "amount-rule-policy", "transfer", L("NULL прошёл проверку", "NULL passed the check"),
                L("Статус всегда draft или final. Сумма целая: если указана, должна быть положительной. Черновик допускает NULL, final требует число. Построй схему ограничений. SQL CHECK блокирует только FALSE, но пропускает UNKNOWN.", "Status is always draft or final. Amount is an integer; when provided it must be positive. NULL is legal only for drafts. Assemble the constraints. SQL CHECK rejects FALSE but permits UNKNOWN."), [], "amount-rule-v1", L("Как отсеять именно отсутствующие значения?", "How do you distinguish missing values?"), L("Оставь столбец nullable. Проверяй положительность отдельно, а для final добавь явное IS NOT NULL либо COALESCE с нулём и проверку > 0.", "Keep the column nullable. Check positivity and add an explicit IS NOT NULL or COALESCE with a zero fallback for final rows."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("null" or "required") ||
            p[1] is not ("any" or "positive" or "nonnegative") ||
            p[2] is not ("positive" or "required" or "fallback"))
            throw new ArgumentException("invalid_plan");
        Trial Row(bool draft,int? amount)
        {
            bool? check=p[1]=="any"?true:amount is null?null:p[1]=="positive"?amount>0:amount>=0;
            bool? status=draft?true:p[2]=="required"?amount!=null:p[2]=="fallback"?amount.GetValueOrDefault()>0:amount==null?null:amount>0;
            bool saved=(amount.HasValue || p[0]=="null") && check!=false && status!=false;
            bool expected=amount.HasValue?amount>0:draft;
            string Flag(bool? value)=>value?.ToString()??"UNKNOWN";
            return new($"{(draft?"draft":"final")} · {amount?.ToString()??"NULL"}",
                [$"CHECK {Flag(check)} · CHECK {Flag(status)}",$"{(saved?"SAVE":"STOP")} / {(expected?"SAVE":"STOP")}"],saved==expected);
        }
        Trial[] sample=[Row(true,null),Row(false,null),Row(false,1)];
        return assess ? [..sample,Row(true,-2),Row(true,0),Row(true,8),Row(false,0),Row(false,-1)] : sample;
    }
}
