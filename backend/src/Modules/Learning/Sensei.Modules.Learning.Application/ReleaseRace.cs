namespace Sensei.Modules.Learning.Application;

// Isolated event replay, not an actual deployment. A revision identifies an immutable workflow run.
public static class ReleaseRace
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("release-race",2,"release-1","cicd-pipelines-artifacts",
            L("Что ушло в релиз?","What shipped?"),
            L("Свяжите проверки, публикацию и откат при параллельных сборках.","Keep tests, promotion and rollback consistent across overlapping builds."),
            "lab",null,[],[],
            [new("tag","choice","learning",L("Метка latest","The latest tag"),
             L("Сборка 41 записала latest → a1 и прошла тесты. Затем 42 записала latest → b2. Что получит этап релиза 41, если он читает latest сейчас?",
               "Build 41 set latest → a1 and passed tests. Build 42 then set latest → b2. What does release 41 fetch from latest now?"),
             [new("a","a1"),new("b","b2"),new("none",L("Ничего","Nothing"))],"b",
             L("Когда читается метка?","When is the tag read?"),
             L("Проверили a1, но метка уже указывает на b2.","Tests covered a1, but the tag now points to b2.")),
             new("release-v1","release-policy","transfer",L("Два релиза, одно окружение","Two releases, one environment"),
             L("Модель CI/CD. Каждый запуск получает попытку публикации даже при красных тестах. Ставьте только проверенные байты этого запуска. Старый запуск не должен вытеснить более новый. Если smoke провалился у текущего релиза, восстановите последний подтверждённый; запоздалый сбой не должен затронуть другую версию.",
             "CI/CD simulation. Every run attempts promotion even after red tests. Ship only bytes tested by that run. An old release must not replace a newer one. If the current smoke check fails, restore the latest confirmed release. Late failures must leave other releases alone."),
             [],"release-v1",L("Сопоставьте идентификатор проверки с тем, что сейчас работает.","Compare the check owner with the currently running release."),
             L("Закрепите артефакт запуска, проверяйте результат его тестов и порядок версий при публикации. Откатывайте только свою активную версию на последнюю стабильную.",
               "Pin the run artifact, check its test verdict and revision order at promotion, then roll back only your own active release to the last stable version."))]);
    }

    public sealed record Trial(string Case,string[] Trace,bool Passed);
    public static Trial[] Run(string? source,bool assess)
    {
        var p=(source??"").Split('|');
        if(p.Length!=4 || p[0] is not ("latest" or "digest" or "run")
            || p[1] is not ("finished" or "green") || p[2] is not ("any" or "newer")
            || p[3] is not ("always" or "owner" or "none"))
            throw new ArgumentException("invalid_release_policy");
        Trial Replay(string scenario,params string[] steps)
        {
            var artifacts=new Dictionary<int,string>{{40,"f0"}};
            var pinned=new Dictionary<int,string>();
            var tests=new Dictionary<int,string>();
            int active=40,stable=40,latest=40,watermark=40;
            var trace=new List<string>{"LIVE 40:f0"};
            bool pass=true;
            foreach(var step in steps)
            {
                int id=40+step[1]-'0';
                var line=$"#{id} ";
                switch(step[0])
                {
                    case 'B':
                        latest=id;
                        artifacts[id]=id switch {41=>"a1",42=>"b2",_=>"c3"};
                        pinned[id]=artifacts[id];
                        line+="BUILD latest="+artifacts[id];break;
                    case 'T':
                        tests[id]=artifacts[id];
                        line+="TEST ✓ "+tests[id];break;
                    case 'F':
                        line+="TEST × "+artifacts[id];break;
                    case 'D':
                        var tested=tests.TryGetValue(id,out var digest);
                        var expected=tested && id>watermark;
                        if((!tested && p[1]=="green") || (id<=watermark && p[2]=="newer"))
                        {
                            line+="SKIP";break;
                        }
                        var bytes=p[0] switch {"latest"=>artifacts[latest],"digest"=>pinned[id],_=>artifacts[id]};

                        active=id;watermark=Math.Max(watermark,id);
                        line+="DEPLOY "+bytes;
                        if(!expected || bytes!=digest){pass=false;line+=" ×";}
                        break;
                    case 'S':
                        if(active==id) stable=id;
                        line+="SMOKE ✓";break;
                    case 'X':
                        line+="SMOKE ×";
                        var required=active==id?stable:active;
                        if(p[3]=="always" || (p[3]=="owner" && active==id))
                        {
                            active=stable;
                            line+=" → ROLLBACK";
                        }
                        if(active!=required){pass=false;line+=" ×";}
                        break;
                }
                trace.Add(line+$" · LIVE {active}");
            }
            return new(scenario,trace.ToArray(),pass);
        }
        Trial[] visible=[
            Replay("tag","B1","T1","B2","D1","S1","F2","D2"),
            Replay("order","B1","B2","T2","D2","T1","D1","S2"),
            Replay("late","B1","T1","D1","B2","T2","D2","X1","S2"),
            Replay("current","B1","T1","D1","S1","B2","T2","D2","X2")];
        return assess?[..visible,
            Replay("red","B1","F1","D1"),
            Replay("overlap","B1","T1","D1","B2","T2","D2","B3","T3","D3","X2","X3","X1"),
            Replay("rollback","B1","B2","T2","D2","X2","T1","D1")]:visible;
    }
}