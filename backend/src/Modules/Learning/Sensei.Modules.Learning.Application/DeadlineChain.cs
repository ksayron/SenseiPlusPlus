namespace Sensei.Modules.Learning.Application;

public static class DeadlineChain
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("network-deadline",2,"deadline-1","network-realtime-deadlines",
            L("Один дедлайн на три сервиса","One deadline across three services"),
            L("Оставьте время на обратный путь и остановите бесполезные вычисления.","Reserve the return trip and stop wasted work."),
            "lab",null,[],[],
            [new("remaining","choice","learning",L("Бюджет запроса","Request budget"),
             L("Клиент ждёт 200 мс. До последнего сервиса уже прошло 70 мс, на возврат нужно 20 мс. Сколько осталось на обработку?",
               "The caller allows 200 ms. Reaching the final service took 70 ms. Returning takes 20 ms. How much processing time remains?"),
             [new("full","200 ms"),new("net","130 ms"),new("work","110 ms")],"work",
             L("Учтите оба направления.","Account for both directions."),
             L("200 − 70 − 20 = 110 мс.","200 − 70 − 20 = 110 ms.")),
             new("deadline-v1","deadline-policy","transfer",L("Поиск маршрута","Route planner"),
             L("Модель: клиент → шлюз → поиск → расчёт. Ответ идёт назад 20 мс. Верните точный маршрут, если он успевает, иначе резервный из памяти. Не отдавайте резервный раньше необходимости. После отмены клиента не ждите ответа и не продолжайте работу. Отмена мгновенная. Время в мс.",
             "Simulation: caller → gateway → search → solver. The return trip takes 20 ms. Return the exact route if it fits, otherwise use an in-memory fallback. Never fall back prematurely. Stop all work on caller cancellation. Cancellation is instantaneous. Times in ms."),
             [],"deadline-v1",L("Уменьшает ли очередь время на расчёт?","Does queueing reduce the solver budget?"),
             L("Передавайте общий срок с резервом на возврат. Если передаёте остаток, вычитайте каждый переход и очередь. Передавайте отмену до расчёта.",
               "Carry a shared deadline with return headroom. For relative budgets debit each hop and queue. Propagate caller cancellation to the solver."))]);
    }

    public sealed record Trial(string Case,string[] Trace,bool Passed);
    public static Trial[] Run(string? source,bool assess)
    {
        var p=(source??"").Split('|');
        if(p.Length!=3 || p[0] is not ("reset" or "absolute" or "relative" or "freeze")
            || p[1] is not ("0" or "20" or "40") || p[2] is not ("local" or "chain"))
            throw new ArgumentException("invalid_deadline_policy");
        Trial Replay(string name,int deadline,int gateway,int search,int queue,int cost,int? cancel=null)
        {
            var arrival=gateway+search;
            var start=arrival+queue;
            var reserve=int.Parse(p[1],System.Globalization.CultureInfo.InvariantCulture);
            var remaining=deadline-reserve;
            foreach(var elapsed in new[]{gateway,search}) remaining-=elapsed;
            var limit=p[0] switch {
                "reset"=>start+deadline-reserve,
                "relative"=>start+remaining-queue,
                "freeze"=>start+remaining,
                _=>deadline-reserve
            };
            var finish=start+cost;
            var cutoff=deadline-20;
            var stop=Math.Min(Math.Min(finish,limit),p[2]=="chain"?cancel??int.MaxValue:int.MaxValue);
            bool exact=stop==finish;
            var response=stop+20;
            bool aborted=cancel!=null && cancel<=response;
            var expected=cancel!=null?"CANCEL":finish<=cutoff?"EXACT":"CACHE";
            var actual=aborted?"CANCEL":response>deadline?"TIMEOUT":exact?"EXACT":"CACHE";
            int waste=Math.Max(0,stop-Math.Min(cutoff,cancel??int.MaxValue));
            return new(name,[
                $"D={deadline} · gateway 0→{gateway} · search {gateway}→{arrival}",
                $"queue {arrival}→{Math.Min(start,stop)} · solver {cost} ms · limit {limit}",
                $"CPU {Math.Max(0,stop-start)} ms · stop {stop} · waste {waste} ms",
                $"{actual} @ {(aborted?cancel:response)} · target {expected}"],
                actual==expected && waste==0 && (aborted || response<=deadline));
        }
        Trial[] visible=[
            Replay("tight",200,25,30,20,105),Replay("busy",200,32,28,73,90),
            Replay("cancel",180,20,10,20,85,70)];
        return assess?[..visible,Replay("queued",210,25,19,87,101,63),
            Replay("late",140,14,30,10,67),Replay("fast",300,30,30,20,60),Replay("long",200,30,20,144,11)]:visible;
    }
}