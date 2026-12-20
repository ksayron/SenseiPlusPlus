namespace Sensei.Modules.Learning.Application;

public static class PageCursor
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("cursor-feed", 2, "cursor-feed-1", "api-design-pagination",
            L("Лента без пропусков", "A feed without gaps"), L("Удержи границу следующей страницы, пока приходят новые записи.", "Hold a page boundary while new entries arrive."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("После (9,5) идёт (9,4). Достаточно ли time < 9?", "After (9,5) comes (9,4). Is time < 9 enough?"), [new("o0", L("Да", "Yes")), new("o1", L("Нет", "No")), new("o2", L("Только при удалении", "Only on delete"))], "o1",
                L("Какие значения полностью задают порядок?", "Which values fully determine order?"), L("Нет", "No")),
             new("cursor-feed-v1", "cursor-feed-policy", "transfer", L("Лента без пропусков", "A feed without gaps"),
                L("Лента упорядочена по времени и ID по убыванию. Одинаковое время допустимо, ID уникальны, размер страницы 2. Между чтениями может появиться более свежая запись или исчезнуть уже прочитанная. Верни все исходные ID ровно раз в исходном порядке. Курсор передаёт значения, а не указатель на живую строку.", "Feed order is timestamp then ID, both descending. Ties are allowed; IDs are unique. Page size 2. Between reads a newer row may arrive or a read row may disappear. Return every original ID once in order. Cursor holds values, not a reference to a live row."), [], "cursor-feed-v1", L("Какие значения полностью задают порядок?", "Which values fully determine order?"), L("Сохрани время и ID последнего показанного элемента. Следующая строка должна быть строго меньше по этой паре.", "Capture time and ID of the last returned item. Seek strictly below this pair."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("offset" or "time" or "tuple" or "expanded") ||
            p[1] is not ("last" or "first") ||
            p[2] is not ("strict" or "inclusive"))
            throw new ArgumentException("invalid_plan");
        Trial Fetch(string label,(int T,int Id)[] original,bool insert,bool delete)
        {
            var first=original.Take(2).ToArray();
            var pivot=p[1]=="last"?first[1]:first[0];
            var live=original.ToList();
            if(delete) live.Remove(first[1]);
            if(insert) live.Insert(0,(22,99));
            var after=p[0]=="offset"?live.Skip(2):live.Where(row=>
                (p[0] switch {"tuple"=>row.CompareTo(pivot)<0,"expanded"=>row.T<pivot.T || row.T==pivot.T&&row.Id<pivot.Id,
                    _=>row.T<pivot.T}) || p[2]=="inclusive" && row==pivot);
            var ids=first.Concat(after.Take(2)).Select(x=>x.Id).ToArray();
            var expected=original.Select(x=>x.Id).ToArray();
            return new(label,[$"input {string.Join(" ",original.Select(x=>x.ToString()))}",$"cursor {pivot}",$"IDs {string.Join(",",ids)} / {string.Join(",",expected)}"],ids.SequenceEqual(expected));
        }
        Trial[] sample=[Fetch("+ (22,99)",[(10,2),(9,5),(9,4),(8,1)],true,false),
            Fetch("− (7,2)",[(7,8),(7,2),(6,9),(5,5)],false,true),
            Fetch("ties",[(9,9),(9,7),(9,6),(9,4)],false,false)];
        return assess ? [..sample,Fetch("refresh",[(8,7),(5,6),(5,1),(4,9)],true,true)] : sample;
    }
}
