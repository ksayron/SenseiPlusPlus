namespace Sensei.Modules.Learning.Application;

// Symbolic files in a single-host model only. No shell, filesystem or Docker access.
public static class RecreateVolume
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("docker-recreate",2,"volume-1","docker-runtime-volumes",
            L("Контейнер заменили. Где заказы?","Container replaced. Where are the orders?"),
            L("Сохраните заказы при пересоздании контейнера, не перенося старые настройки и временные файлы.","Keep orders across container replacement without retaining stale settings or scratch files."),
            "lab",null,[],[],
            [new("layer","choice","learning",L("Перезапуск и замена","Restart vs replacement"),
             L("Сервис записал заказ в слой контейнера без тома. Сначала тот же контейнер перезапустили, затем удалили и создали новый из исходного образа. Когда пропал заказ?",
               "An order was written to a container layer without a volume. The same container restarted, then was removed and replaced from the original image. When did the order disappear?"),
             [new("restart",L("При перезапуске","On restart")),new("replace",L("При замене","On replacement")),new("never",L("Не пропал","Never"))],"replace",
             L("Меняется ли сам контейнер?","Does the container itself change?"),
             L("Перезапуск сохраняет слой записи. Новый контейнер получает другой слой.","Restart retains the writable layer. Replacement creates a new one.")),
             new("volume-v1","volume-policy","transfer",L("Обновление на одном хосте","Single-host rollout"),
             L("Симуляция. После каждой замены сохраните все файлы /app/data, загрузите актуальную конфигурацию и начните с пустым /app/tmp. Образ содержит /app/config с настройкой по умолчанию. При запуске параметр ENV, если включён, задаёт актуальную настройку поверх файла. Замена возможна и без обновления образа.",
             "Simulation. After every replacement retain all files in /app/data, use current configuration and start with empty /app/tmp. Images ship defaults in /app/config. If enabled, ENV supplies the current setting at startup, overriding the file. The same image may be redeployed."),
             [],"volume-v1",L("Какие соседние каталоги попадут в тот же том?","Which sibling directories would share that mount?"),
             L("Подключите один и тот же том или каталог хоста к /app/data. Временные файлы оставьте в слое контейнера, настройку передавайте при развёртывании.",
               "Mount the same volume or host directory at /app/data. Keep scratch in the container layer and provide settings at deployment."))]);
    }

    public sealed record Trial(string Case,string[] Trace,bool Passed);
    public static Trial[] Run(string? source,bool assess)
    {
        var p=(source??"").Split('|');
        if(p.Length!=3 || p[0] is not ("layer" or "named" or "host" or "new")
            || p[1] is not ("app" or "data" or "tmp") || p[2] is not ("file" or "env"))
            throw new ArgumentException("invalid_volume_policy");
        Trial Replay(string scenario,params (int Image,int Config,int Writes)[] steps)
        {
            var trace=new List<string>();
            var storage=new Dictionary<string,int>();
            var expected=new List<string>();
            bool pass=true;
            var target=p[1]=="app"?"/app/":"/app/"+p[1]+"/";
            foreach(var (image,config,writes) in steps)
            {
                var layer=new Dictionary<string,int>{{"/app/config",image}};
                if(p[0]=="new") storage=new();
                // Empty named volumes receive existing image files; empty bind mounts mask them.
                if(p[0] is "named" or "new" && storage.Count==0 && target=="/app/")
                    storage["/app/config"]=image;
                Dictionary<string,int> At(string file)=>p[0]!="layer" && file.StartsWith(target,StringComparison.Ordinal)?storage:layer;
                var loaded=p[2]=="env"?config:At("/app/config").GetValueOrDefault("/app/config");
                var scratch=At("/app/tmp/job");
                var data=At("/app/data/");
                var found=expected.Count(data.ContainsKey);
                bool clean=!scratch.ContainsKey("/app/tmp/job");
                pass &= found==expected.Count && clean && loaded==config;
                trace.Add($"image:v{image} · orders {found}/{expected.Count} · config {(loaded==0?"—":loaded.ToString(System.Globalization.CultureInfo.InvariantCulture))}/{config} · tmp {(clean?0:1)}");
                for(int i=0;i<writes;i++)
                {
                    var path="/app/data/order-"+(expected.Count+1);
                    expected.Add(path);
                    data[path]=1;
                }
                scratch["/app/tmp/job"]=1;
                if(writes>0) trace.Add($"+{writes} orders · /app/tmp/job");
            }
            return new(scenario,trace.ToArray(),pass);
        }
        Trial[] visible=[
            Replay("recreate",(1,1,3),(1,1,0)),
            Replay("upgrade",(1,1,2),(2,2,1),(3,3,0)),
            Replay("config",(1,1,1),(1,2,0))];
        return assess?[..visible,
            Replay("rollback",(1,1,1),(2,2,5),(1,3,0)),
            Replay("idle",(2,2,0),(2,3,2),(2,3,0)),
            Replay("repeat",(3,4,2),(3,5,7),(4,6,3),(4,7,0))]:visible;
    }
}