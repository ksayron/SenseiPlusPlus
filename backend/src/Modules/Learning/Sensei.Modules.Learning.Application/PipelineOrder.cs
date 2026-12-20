namespace Sensei.Modules.Learning.Application;

public static class PipelineOrder
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("asp-pipeline",2,"asp-1","aspnet-requests-pipeline-order",
            L("Соберите конвейер ASP.NET Core","Wire the ASP.NET Core pipeline"),L("Переставьте middleware, чтобы журнал видел итоговый статус даже при сбое.","Reorder middleware so logs capture final status even on errors."),"lab",null,[],[],
            [new("intro","choice","learning",L("Перед стартом","Before you start"),
             L("Первый компонент вызывает следующий и записывает статус после его возврата. Следующий сразу возвращает 404. Что попадёт в журнал?","The outer middleware logs status after the next component returns. The next immediately returns 404. What is logged?"),[new("o0",L("200","200")),new("o1",L("404","404")),new("o2",L("Ничего","Nothing"))],"o1",
             L("Что происходит после await next()?","What happens after await next()?"),L("404","404")),
             new("asp-v1","asp-policy","transfer",L("Соберите конвейер ASP.NET Core","Wire the ASP.NET Core pipeline"),L("Модель ASP.NET Core. GET /orders → 200, неизвестный путь → 404. Ошибки маршрутизации и обработчика превращайте в ProblemDetails 500. Журнал должен записать ровно один итоговый статус для каждого запроса.","ASP.NET Core model. GET /orders → 200, unknown path → 404. Convert routing and handler errors to ProblemDetails 500. Log exactly one final status per request."),
             [],"asp-v1",L("Что происходит после await next()?","What happens after await next()?"),L("Журнал оборачивает обработчик исключений. Обработка ошибок охватывает и маршрутизацию, и выполнение. Endpoint читает результат маршрутизации.","Wrap exception handling in logging. Catch failures from routing and execution. Endpoint reads routing metadata."))]);
    }
    public sealed record Trial(string Case,string[] Trace,bool Passed);
    public static Trial[] Run(string? source,bool assess)
    {
        var p=(source??"").Split('|');
        string[] required=["log","catch","route","execute","id"];
        if(p.Length!=5 || required.Except(p).Any())throw new ArgumentException("invalid_pipeline");
        Trial Replay(string name,bool match,string fault,int expected)
        {
            var trace=new List<string>();
            int status=404,logged=0;
            bool routed=false,problem=false;
            void Next(int i)
            {
                if(i==p.Length)return;
                trace.Add("→ "+p[i]);
                switch(p[i])
                {
                    case "log": Next(i+1);logged=status;trace.Add($"← LOG {status}");break;
                    case "catch":
                        try{Next(i+1);}
                        catch(InvalidOperationException){status=500;problem=true;trace.Add("← ProblemDetails 500");}
                        break;
                    case "route":
                        if(fault=="route")throw new InvalidOperationException();
                        routed=match;Next(i+1);break;
                    case "execute":
                        if(!routed){Next(i+1);break;}
                        if(fault=="execute")throw new InvalidOperationException();
                        status=name=="empty"?204:200;trace.Add("END "+status);break;
                    default:trace.Add("Request-ID");Next(i+1);break;
                }
            }
            try{Next(0);}catch(InvalidOperationException){status=0;trace.Add("UNHANDLED");}
            trace.Add($"HTTP {status}/{expected} · LOG {logged}/{expected}");
            return new(name,trace.ToArray(),status==expected && (fault=="route" || trace.Contains("Request-ID")) && logged==status && problem==(expected==500));
        }
        Trial[] sample=[Replay("orders",true,"",200),Replay("error",true,"execute",500),Replay("route",true,"route",500)];
        return assess?[..sample,Replay("missing",false,"",404),Replay("empty",true,"",204)]:sample;
    }
}
