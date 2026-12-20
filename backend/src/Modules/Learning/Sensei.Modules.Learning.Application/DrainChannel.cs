namespace Sensei.Modules.Learning.Application;

public static class DrainChannel
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("drain-channel", 2, "drain-channel-1", "dotnet-runtime-channels",
            L("Дочитать очередь при остановке", "Drain the queue on shutdown"), L("Настрой канал: не теряй записи при всплеске и закончи обработку после закрытия писателя.", "Preserve bursts and finish processing queued entries when the writer closes."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("В канале две записи, писатель вызвал TryComplete(). Что нужно сделать читателю?", "Two items remain after TryComplete(). What should the reader do?"), [new("o0", L("Выйти", "Exit")), new("o1", L("Дочитать", "Drain")), new("o2", L("Очистить", "Discard"))], "o1",
                L("Чем завершение записи отличается от окончания чтения?", "How does closing the writer differ from finishing reads?"), L("Дочитать", "Drain")),
             new("drain-channel-v1", "drain-channel-policy", "transfer", L("Дочитать очередь при остановке", "Drain the queue on shutdown"),
                L("Один производитель передаёт номера событий по порядку. Очередь вмещает не более 3 событий, потребитель читает по одному. Когда производство закончено, требуется получить все события ровно один раз в исходном порядке и дождаться завершения канала. При TryWrite=false можно дать читателю освободить место и повторить запись.", "One producer sends numbered events in order. Capacity is at most 3. One consumer reads one item at a time. Deliver all events exactly once in order and observe channel completion after the producer finishes. If TryWrite returns false, a reader can free a slot before retry."), [], "drain-channel-v1", L("Чем завершение записи отличается от окончания чтения?", "How does closing the writer differ from finishing reads?"), L("Используй ограниченный канал Wait и повтори неподтверждённую запись. Заверши writer и дочитай очередь до конца.", "Use bounded Wait and retry pending writes. Complete the writer and drain until empty."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("1" or "2" or "3") ||
            p[1] is not ("Wait" or "DropWrite" or "DropOldest") ||
            p[2] is not ("skip" or "retry") ||
            p[3] is not ("stop" or "drain" or "open"))
            throw new ArgumentException("invalid_plan");
        Trial Check(int count)
        {
            var queue=System.Threading.Channels.Channel.CreateBounded<int>(new System.Threading.Channels.BoundedChannelOptions(int.Parse(p[0]))
                {FullMode=Enum.Parse<System.Threading.Channels.BoundedChannelFullMode>(p[1])});
            var observed=new List<int>();
            var input=Enumerable.Range(1,count).ToArray();
            foreach(int i in input)
            {
                if(!queue.Writer.TryWrite(i) && p[2]=="retry" && queue.Reader.TryRead(out int n))
                {
                    observed.Add(n);
                    queue.Writer.TryWrite(i);
                }
            }
            if(p[3]!="open")queue.Writer.TryComplete();
            int left=queue.Reader.Count;
            if(p[3]!="stop")while(queue.Reader.TryRead(out int n))observed.Add(n);
            bool done=queue.Reader.Completion.IsCompletedSuccessfully;
            return new($"×{count}",[$"queued {left}",$"[{string.Join(",",observed)}] / [{string.Join(",",input)}]",$"completed {done} / True"],
                done && input.SequenceEqual(observed));
        }
        Trial[] sample=[Check(1),Check(4),Check(7)];
        return assess ? [..sample,Check(0),Check(12)] : sample;
    }
}
