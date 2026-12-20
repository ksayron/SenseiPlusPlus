namespace Sensei.Modules.Learning.Application;

public static class BookEndpoint
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("book-endpoint", 2, "book-endpoint-1", "csharp-30-aspnet-01-03-endpoints",
            L("Возврат книги", "Returning a book"), L("Почини обработчик возврата: повторный запрос не должен создавать ещё одну запись.", "Repair a returns endpoint so retrying does not create another record."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Книга уже на полке. Сколько новых событий допускает повторный возврат?", "The book is already on the shelf. How many new events may another return create?"), [new("o0", L("1", "1")), new("o1", L("0", "0")), new("o2", L("2", "2"))], "o1",
                L("Раздели результат запроса и его побочный эффект.", "Separate the response from its side effect."), L("0", "0")),
             new("book-endpoint-v1", "book-endpoint-policy", "transfer", L("Возврат книги", "Returning a book"),
                L("POST /books/{id}/return. Неизвестная книга → 404. При первом возврате запиши событие и верни 204 без тела. Повторный возврат → 204 без новых событий. Не меняй другие книги.", "POST /books/{id}/return. Unknown book → 404. First return: record one event, reply 204 without a body. Repeated return → 204 without another event. Other books stay unchanged."), [], "book-endpoint-v1", L("Раздели результат запроса и его побочный эффект.", "Separate the response from its side effect."), L("Проверь наличие книги. Запиши событие только при переходе из «выдана» в «возвращена». Для обеих успешных веток верни NoContent.", "Check existence, append only on the loaned → returned transition and return NoContent in both successful branches."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("200" or "404" or "204") ||
            p[1] is not ("always" or "unique" or "change" or "skip") ||
            p[2] is not ("200" or "204" or "404") ||
            p[3] is not ("404" or "200" or "204"))
            throw new ArgumentException("invalid_plan");
        Trial Try(string requests)
        {
            var trace = new List<string>();
            var onLoan = new HashSet<char> { 'A', 'B' };
            var log = new List<char> { 'C' };
            var seen = new HashSet<char> { 'C' };
            bool pass = true;
            foreach (var book in requests)
            {
                bool missing = book == 'X', first = onLoan.Remove(book);
                var actual = p[missing ? 0 : first ? 2 : 3];
                var before = log.Count;
                if (!missing && (p[1] == "always" || p[1] == "unique" && !log.Contains(book) || p[1] == "change" && first))
                    log.Add(book);
                int expected = !missing && seen.Add(book) ? 1 : 0;
                var status = missing ? "404" : "204";
                trace.Add($"POST /books/{book}/return → {actual} / {status} · Δ events {log.Count-before} / {expected}");
                pass &= actual == status && log.Count-before == expected;
            }
            return new(requests, trace.ToArray(), pass);
        }
        Trial[] sample = [Try("A"), Try("X"), Try("AA")];
        return assess ? [..sample, Try("CBXABCA"), Try("XXCAB")] : sample;
    }
}
