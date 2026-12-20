namespace Sensei.Modules.Learning.Application;

public static class TopicBinding
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("topic-routing", 2, "topic-routing-1", "rabbitmq-bindings",
            L("Письма не в той очереди", "Mail in the wrong queue"), L("Напиши шаблоны для topic exchange и проверь доставку по ключам.", "Write topic bindings and inspect the resulting delivery routes."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Совпадает ли ключ eu.order.paid.sms с eu.order.*?", "Does eu.order.paid.sms match eu.order.*?"), [new("o0", L("Да", "Yes")), new("o1", L("Нет", "No")), new("o2", L("Зависит от очереди", "Depends on queue"))], "o1",
                L("Проверь, сколько слов может поглотить последний сегмент.", "How many words can the final segment consume?"), L("Нет", "No")),
             new("topic-routing-v1", "topic-routing-policy", "transfer", L("Письма не в той очереди", "Mail in the wrong queue"),
                L("Ключ: регион.сервис.действие[.детали…]. В A нужны все события order из eu, с любым числом деталей. В B нужны только события order.paid из любого региона строго без деталей. Другие очереди не трогай. Укажи по одному binding; * означает одно слово, # — ноль или больше. Все ключи имеют минимум три слова.", "Keys: region.service.action[.details…]. Queue A needs all eu order events, with any detail depth. B needs order.paid from every region with no details. One binding per queue. * matches one word, # zero or more. All published keys have at least three words."), [], "topic-routing-v1", L("Проверь, сколько слов может поглотить последний сегмент.", "How many words can the final segment consume?"), L("A: eu.order.# охватывает любое число деталей. B: *.order.paid требует ровно три слова. Один ключ может попасть в обе очереди.", "A: eu.order.# covers arbitrary detail depth. B: *.order.paid requires exactly three words. A key can reach both queues."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 2 ||
            p[0].Length > 20 ||
            p[1].Length > 20)
            throw new ArgumentException("invalid_plan");
        static bool Match(string pattern,string key)
        {
            var words=key.Split('.');
            var state=new bool[words.Length+1];
            state[0]=true;
            foreach(string part in pattern.Trim().Split('.'))
            {
                if(part=="#")
                {
                    for(int i=1;i<=words.Length;i++) state[i]|=state[i-1];
                }
                else
                {
                    for(int i=words.Length;i>0;i--) state[i]=state[i-1] && (part=="*" || part==words[i-1]);
                    state[0]=false;
                }
            }
            return state[^1];
        }
        Trial Route(string key,string target)
        {
            string queues=(Match(p[0],key)?"A":"")+(Match(p[1],key)?"B":"");
            if(queues=="")queues="∅";
            return new(key,[$"{key} → {queues} / {target}"],queues==target);
        }
        Trial[] sample=[Route("eu.order.paid","AB"),Route("eu.order.sent.sms","A"),Route("us.order.paid","B")];
        return assess ? [..sample,Route("apac.order.paid.mail","∅"),Route("eu.mail.paid","∅"),
            Route("eu.order.cancelled.email.fr","A"),Route("uk.other.order.paid","∅"),Route("eu.order.paid.sms","A")] : sample;
    }
}
