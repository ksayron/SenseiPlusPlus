namespace Sensei.Modules.Learning.Application;

public static class TailBudget
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("tail-budget", 2, "tail-budget-1", "performance-slo",
            L("Среднее скрывает хвост", "The mean hides the tail"), L("Настрой проверку релиза по гистограмме задержек и бюджету ошибок.", "Build a release check for latency histograms and an error budget."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("95 запросов по 100 мс, 5 по 900 мс. Чему равен p95?", "95 requests take 100 ms, five take 900 ms. What is p95?"), [new("o0", L("900", "900")), new("o1", L("100", "100")), new("o2", L("140", "140"))], "o1",
                L("Какая доля запросов уложилась в порог?", "What fraction of requests met the threshold?"), L("100", "100")),
             new("tail-budget-v1", "tail-budget-policy", "transfer", L("Среднее скрывает хвост", "The mean hides the tail"),
                L("В каждом окне 100 запросов. Пропускай релиз только если p95 всех запросов ≤ 200 мс (ближайший ранг вверх) и ошибок ≤ 1%. Сравни каждое окно отдельно, не усредняй результаты разных групп. Введи числовые пороги и выбери, что измерять.", "Each window holds 100 requests. Ship only if p95 across all requests ≤ 200 ms (nearest rank rounded up) and errors ≤ 1%. Check each window independently. Set the numeric thresholds and choose the measurements."), [], "tail-budget-v1", L("Какая доля запросов уложилась в порог?", "What fraction of requests met the threshold?"), L("Проверь 95-й элемент отсортированной выборки или долю запросов за пределом 200 мс. Условие ошибок обязательно независимо от задержки.", "Check the 95th ordered sample, or count requests over 200 ms. Apply the error budget independently."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("mean" or "p95" or "ratio" or "max") ||
            p[1].Length > 20 ||
            p[2].Length > 20 ||
            p[3] is not ("or" or "and"))
            throw new ArgumentException("invalid_plan");
        if(!int.TryParse(p[1],out var ms)||ms is <0 or >5000||!int.TryParse(p[2],out var pct)||pct is <0 or >100)
            return [new("Format",["0…5000 ms · 0…100 %"],false)];
        Trial Gate(int low,int fast,int slow,int errors)
        {
            int rank=low>=95?fast:slow, within=(fast<=ms?low:0)+(slow<=ms?100-low:0);
            double mean=(low*fast+(100-low)*slow)/100d;
            bool time=p[0] switch {"p95"=>rank<=ms,"ratio"=>within>=95,"mean"=>mean<=ms,_=>slow<=ms};
            bool ship=p[3]=="and"?time&&errors<=pct:time||errors<=pct;
            bool expected=rank<=200&&errors<=1;
            return new($"{low} × {fast} + {100-low} × {slow} ms · {errors}%",
                [$"mean {mean} · p95 {rank} · ≤{ms} ms: {within}%", $"{(ship?"PASS":"HOLD")} / {(expected?"PASS":"HOLD")}"],ship==expected);
        }
        Trial[] sample=[Gate(95,200,850,1),Gate(94,60,350,0),Gate(99,90,120,2)];
        return assess ? [..sample,Gate(95,201,220,1),Gate(94,120,200,1),Gate(99,190,300,5)] : sample;
    }
}
