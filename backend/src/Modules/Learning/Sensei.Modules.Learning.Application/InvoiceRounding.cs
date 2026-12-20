namespace Sensei.Modules.Learning.Application;

public static class InvoiceRounding
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("money-round", 2, "money-round-1", "dotnet-libraries-decimal",
            L("Копейка расхождения", "The missing cent"), L("Исправь округление счёта с дробными ценами и отрицательными корректировками.", "Reconcile fractional invoice amounts including negative corrections."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Округление 0.005 от нуля до двух знаков?", "Round 0.005 away from zero to two places."), [new("o0", L("0.00", "0.00")), new("o1", L("0.01", "0.01")), new("o2", L("0.05", "0.05"))], "o1",
                L("На каком шаге теряются доли копейки?", "Where do fractions disappear?"), L("0.01", "0.01")),
             new("money-round-v1", "money-round-policy", "transfer", L("Копейка расхождения", "The missing cent"),
                L("Входные цены — десятичные строки с точкой (не больше трёх знаков после точки). По договору сложи их без потери точности, затем округли сумму один раз до двух знаков. Ровно половину копейки округляй от нуля даже для возврата. Сохрани два знака и точку независимо от культуры.", "Prices use decimal strings with a dot and at most three fractional digits. Sum without losing precision. Round the total once to two decimals, with exact half-cent ties away from zero even for refunds. Always emit two digits and a decimal point regardless of locale."), [], "money-round-v1", L("На каком шаге теряются доли копейки?", "Where do fractions disappear?"), L("Сложи decimal без предварительного округления или используй целые тысячные. Затем Round(...,2,AwayFromZero) и F2 с InvariantCulture.", "Sum decimal or exact integer thousandths first. Then Round(...,2,AwayFromZero) and F2 using InvariantCulture."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("double" or "decimal" or "mills") ||
            p[1] is not ("each" or "total") ||
            p[2] is not ("even" or "away") ||
            p[3] is not ("local" or "fixed"))
            throw new ArgumentException("invalid_plan");
        Trial Check(params decimal[] rows)
        {
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            var mode=p[2]=="away"?MidpointRounding.AwayFromZero:MidpointRounding.ToEven;
            var values=rows.Select(x=>p[1]=="each"?Math.Round(x,2,mode):x).ToArray();
            decimal answer = p[0] switch {
                "double"=>(decimal)Math.Round(values.Sum(x=>(double)x),2,mode),
                "mills"=>Math.Round(values.Sum(x=>(long)(x*1000))/1000m,2,mode),
                _=>Math.Round(values.Sum(),2,mode) };
            string shown=answer.ToString("F2",p[3]=="local"?System.Globalization.CultureInfo.GetCultureInfo("ru-RU"):culture);
            string expected=Math.Round(rows.Sum(),2,MidpointRounding.AwayFromZero).ToString("F2",culture);
            return new(string.Join(" + ",rows.Select(d=>d.ToString(culture))),[$"{shown} / {expected}"],shown==expected);
        }
        Trial[] sample=[Check(0.005m,0.005m),Check(-1.005m),Check(9m,1m)];
        return assess ? [..sample,Check(1.005m),Check(0.004m,0.004m,-0.003m)] : sample;
    }
}
