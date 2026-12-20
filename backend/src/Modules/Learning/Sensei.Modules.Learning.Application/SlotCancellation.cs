namespace Sensei.Modules.Learning.Application;

public static class SlotCancellation
{
    public const string Starter = """
public static class Solution
{
    public static async Task<int> RunAsync(SemaphoreSlim slots,
        Func<CancellationToken, Task<int>> io, CancellationToken token)
    {
        await slots.WaitAsync(token);
        var result = await io(token);
        slots.Release();
        return result;
    }
}
""";
    public const string Reference = """
public static class Solution
{
    public static async Task<int> RunAsync(SemaphoreSlim slots,
        Func<CancellationToken, Task<int>> io, CancellationToken token)
    {
        await slots.WaitAsync(token);
        try
        {
            return await io(token);
        }
        finally
        {
            slots.Release();
        }
    }
}
""";
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("dotnet-cancellation",2,"cancel-1","csharp-16-03-cancellation",
            L("Отмена запроса без утечки слота","Cancellation without leaking a slot"),
            L("Исправьте зависание очереди при отмене запроса. C# и настоящий SemaphoreSlim.","Repair a queue stall after cancellation. C# and a real SemaphoreSlim."),
            "lab",null,[],[],
            [new("ownership","choice","learning",L("Чей слот?","Whose slot?"),
             L("Единственный слот занят A. Запрос B ждёт в WaitAsync и получает отмену до выхода A. Сколько свободных слотов должно быть сразу после отмены B?",
               "A holds the only permit. B is cancelled while waiting in WaitAsync, before A exits. How many free permits should there be right after B is cancelled?"),
             [new("zero","0"),new("one","1"),new("two","2")],"zero",
             L("Удалось ли B войти?","Did B enter?"),
             L("Отмена ожидания не передаёт владение слотом.","Cancelling a wait does not give the waiter a permit.")),
             new("slot-ownership","code","transfer",L("Следующий запрос завис","The next request hangs"),
             L("Клиент отменил активную загрузку, очередь остановилась. Исправьте RunAsync. Ожидание слота должно отменяться, без слота не вызывайте io. После входа ровно раз вызовите io с исходным токеном, дождитесь завершения и верните результат. Не скрывайте отмену и ошибки. Сохраните исходную ёмкость общего семафора, даже если io бросает исключение до возврата Task. Проба проверяет очередь, отмену внутри io и следующий запрос. При сдаче добавятся ранняя отмена, ошибки и два слота.",
             "A client cancelled an active download and the queue stalled. Fix RunAsync. Waiting must be cancellable. Never call io without a permit. Once admitted, call io exactly once with the original token, await completion and return its result. Propagate cancellation and errors. Preserve shared capacity even when io throws before returning a Task. Preview covers queued and running cancellation and the next request. Grading adds early cancellation, errors and two permits."),
             [],"pass",L("Где начинается и заканчивается владение слотом?","Where does permit ownership start and end?"),Reference)]);
    }
}