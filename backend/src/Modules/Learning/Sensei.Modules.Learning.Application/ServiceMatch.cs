namespace Sensei.Modules.Learning.Application;

public static class ServiceMatch
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("service-match", 2, "service-match-1", "k8s-workloads-labels",
            L("Сервис потерял реплики", "The service lost its replicas"), L("Введи селектор, который переживёт смену версии и не захватит соседний сервис.", "Write a selector that survives a version change without including another service."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Селектор app=shop,role=api. Подойдёт ли shop-worker?", "Does app=shop,role=api match shop-worker?"), [new("o0", L("Да", "Yes")), new("o1", L("Нет", "No")), new("o2", L("Только v1", "Only v1"))], "o1",
                L("Какие метки постоянны между релизами?", "Which labels remain stable across releases?"), L("Нет", "No")),
             new("service-match-v1", "service-match-policy", "transfer", L("Сервис потерял реплики", "The service lost its replicas"),
                L("В одном namespace у Pod есть app=shop|billing, role=api|worker, lane=stable|preview, version=v1|v2, service=shop-api и аналогично для других пар app-role. Нужны все готовые Pod shop-api stable обеих версий. Введи до трёх равенств key=value. Все условия соединяются И, прочерк отключает условие.", "Pods share a namespace. Labels: app=shop|billing, role=api|worker, lane=stable|preview, version=v1|v2 and service=shop-api or the corresponding app-role pair. Route to every ready stable shop-api pod across both versions. Enter up to three key=value requirements. They are ANDed; use - to omit one."), [], "service-match-v1", L("Какие метки постоянны между релизами?", "Which labels remain stable across releases?"), L("Соедини app и role либо выбери service. Укажи lane, не закрепляй версию. Готовность проверяется отдельно.", "Combine app and role, or use service. Select the stable lane without pinning a version. Readiness is evaluated separately."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0].Length > 20 ||
            p[1].Length > 20 ||
            p[2].Length > 20)
            throw new ArgumentException("invalid_plan");
        Trial Match(string title, params string[] pods)
        {
            var trace=new List<string>();
            bool ok=true;
            foreach(var pod in pods)
            {
                var a=pod.Split('/');
                string[] tags=["app="+a[0],"role="+a[1],"service="+a[0]+"-"+a[1],"lane="+a[2],"version="+a[3]];
                bool actual=a.Length==4 && p.All(term=>term.Trim()=="-" || tags.Contains(term.Trim()));
                bool expected=a.Length==4 && pod.StartsWith("shop/api/stable/",StringComparison.Ordinal);
                trace.Add($"{pod} · {(actual?"✓":"×")} / {(expected?"✓":"×")}");
                ok &= actual==expected;
            }
            return new(title,trace.ToArray(),ok);
        }
        Trial[] sample=[Match("v1","shop/api/stable/v1","shop/worker/stable/v1"),Match("v1 + v2","shop/api/stable/v2","shop/api/stable/v1","shop/api/stable/v2/cold"),
            Match("preview","shop/api/preview/v2","billing/api/stable/v2")];
        return assess ? [..sample,Match("v2","shop/api/stable/v2","billing/worker/stable/v1","shop/worker/preview/v1","shop/api/preview/v1")] : sample;
    }
}
