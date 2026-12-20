namespace Sensei.Modules.Learning.Application;

// One-second controller ticks, immediate termination and endpoint updates.
// No cluster, external traffic or actual orchestration API.
public static class RollingUpdate
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("k8s-rollout",2,"rollout-1","k8s-operations-readiness",
            L("Обновление без холодного трафика","Roll out without cold traffic"),
            L("Замените три реплики, не отправляя запросы на непрогретые поды.","Replace three replicas without routing requests to cold pods."),
            "lab",null,[],[],
            [new("probe","choice","learning",L("Процесс запущен","Process running"),
             L("В 1 с /live отвечает 200, но до 4 с запросы к каталогу возвращают 503. Когда можно направить на под трафик каталога?",
               "At 1s /live returns 200, but catalog requests return 503 until 4s. When can the pod accept catalog traffic?"),
             [new("zero","0 s"),new("live","1 s"),new("ready","4 s")],"ready",
             L("Что проверяет /live?","What does /live verify?"),
             L("Живой процесс не обязательно готов обслуживать каталог.","A live process may not be ready to serve the catalog.")),
             new("rollout-v1","rollout-policy","transfer",L("Новая версия каталога","Catalog rollout"),
             L("Симуляция. За 15 с замените 3 пода v1 на 3 прогретых v2. Всегда нужны минимум 2 обслуживающих пода, максимум 4 пода всего и ни одного 503. Каждый доступный через Service под получает запрос раз в секунду. Прогрев занимает 1–5 с.",
             "Simulation. Replace 3 v1 pods with 3 warm v2 pods within 15s. Keep at least 2 serving pods, at most 4 total and zero 503s. Each Service endpoint receives one request per second. Warm-up takes 1–5s."),
             [],"rollout-v1",L("Сопоставьте время включения в Service и завершения прогрева.","Compare Service admission with warm-up completion."),
             L("Проверяйте готовность каталога, не только процесса. Для замены нужен запас: один дополнительный под или одна временно недоступная реплика.",
               "Check catalog readiness, not just process health. Make room by allowing one extra pod or one temporarily unavailable replica."))]);
    }

    public sealed record Trial(string Case,string[] Trace,bool Passed);
    public static Trial[] Run(string? source,bool assess)
    {
        var p=(source??"").Split('|');
        if(p.Length!=3 || p[0] is not ("live" or "ready" or "delay")
            || p[1] is not ("0" or "1" or "2") || p[2] is not ("0" or "1" or "2"))
            throw new ArgumentException("invalid_rollout_policy");
        int surge=p[1][0]-'0',unavailable=p[2][0]-'0';
        Trial Replay(string scenario,params int[] warm)
        {
            if(surge==0 && unavailable==0)
                return new(scenario,["maxSurge + maxUnavailable = 0 ✗"],false);
            int old=3,errors=0;
            bool safe=true;
            var trace=new List<string>();
            var starts=new List<int>();
            for(int t=0;t<=15;t++)
            {
                bool Changed()=>starts.Select((s,i)=>t==s+warm[i]).Any(x=>x);
                var count=starts.Count;
                var before=old;
                int Warm()=>starts.Where((s,i)=>t>=s+warm[i]).Count();
                int Eligible()=>starts.Where((s,i)=>t>=s+(p[0] switch {"live"=>1,"delay"=>3,_=>warm[i]})).Count();
                while(true)
                {
                    if(starts.Count<3 && old+starts.Count<3+surge){starts.Add(t);continue;}
                    if(old>0 && old+Eligible()>3-unavailable){old--;continue;}
                    break;
                }
                int cold=starts.Where((s,i)=>t<s+warm[i] && t>=s+(p[0] switch {"live"=>1,"delay"=>3,_=>warm[i]})).Count();
                errors+=cold;
                var serving=old+Eligible()-cold;
                var total=old+starts.Count;
                safe &= serving>=2 && total<=4 && errors==0;
                bool done=old==0 && Warm()==3 && Eligible()==3;
                if(t==0||t==15||done||count!=starts.Count||before!=old||cold>0||Changed())
                    trace.Add($"{t}s · v1:{old} v2:{Warm()}/{starts.Count} · pods:{total} · OK:{serving} · 503:{cold}");
                if(done)return new(scenario,trace.ToArray(),safe);
            }
            return new(scenario,trace.ToArray(),false);
        }
        Trial[] visible=[Replay("warm",1,1,1),Replay("cold",5,5,5),Replay("mixed",4,1,3)];
        return assess?[..visible,Replay("tail",1,2,5),Replay("middle",2,5,2),Replay("other",3,4,5)]:visible;
    }
}