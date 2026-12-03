using Sensei.Modules.Interviews.Domain;

namespace Sensei.Modules.Interviews.Application;

public static class InterviewCatalog
{
    private sealed record Item(string Topic, string[] Tags, string En, string Ru, string EnRubric, string RuRubric, string EnHelp, string RuHelp);
    private static readonly Item[] Items =
    [
        new("async", ["async", "await", "асинх", "асинхронность"],
            "What does async/await change about waiting for an HTTP request? When would you return Task rather than async void?",
            "Как async/await меняет ожидание HTTP-запроса? Когда следует возвращать Task вместо async void?",
            "Await suspends the async method without blocking the caller thread during asynchronous I/O; it does not guarantee a new thread. Task exposes completion and exceptions. async void is normally reserved for event handlers.",
            "Await приостанавливает асинхронный метод без блокировки вызывающего потока во время асинхронного ввода-вывода; новый поток не гарантируется. Task позволяет дождаться завершения и получить исключения. async void обычно нужен только обработчикам событий.",
            "Separate waiting for I/O from doing CPU work. Think about how the caller observes completion and failures.",
            "Разделите ожидание ввода-вывода и вычисления. Подумайте, как вызывающий код узнает о завершении и ошибке."),
        new("async", ["async", "await", "асинх"],
            "How would you cancel an operation when a user leaves the page? What should happen to partial results?",
            "Как отменить операцию, если пользователь закрыл страницу? Что делать с частичными результатами?",
            "Pass CancellationToken through the call chain and to cancellable I/O; cancellation is cooperative. Handle OperationCanceledException as cancellation, release resources, and prevent a late result from overwriting newer state.",
            "Передавать CancellationToken по цепочке вызовов и в отменяемый ввод-вывод; отмена кооперативная. Отличать OperationCanceledException от ошибки, освобождать ресурсы и не позволять позднему результату перезаписать новое состояние.",
            "Consider both stopping the operation and protecting the state if its result arrives late.",
            "Подумайте и об остановке операции, и о защите состояния от позднего результата."),
        new("collections", ["collection", "dictionary", "list", "коллекц", "словар"],
            "You repeatedly find a product by its ID. When would a Dictionary be preferable to a List, and what are its trade-offs?",
            "Вы часто ищете товар по ID. Когда Dictionary предпочтительнее List и каковы компромиссы?",
            "Dictionary offers expected constant-time key lookup using hashing; List search is linear. Discuss extra memory, unique keys, equality/hash correctness, ordering requirements, and worst-case behavior rather than claiming lookup is always O(1).",
            "Dictionary обеспечивает ожидаемое константное время поиска по ключу с хешированием; поиск в List линейный. Важны дополнительная память, уникальность ключей, корректные equality/hash, требования к порядку и худший случай; нельзя обещать O(1) всегда.",
            "Compare lookup cost with memory use and the meaning of a unique key.",
            "Сравните стоимость поиска, расход памяти и смысл уникального ключа."),
        new("dependency-injection", ["dependency", "injection", "lifetime", "di", "зависим", "внедрен"],
            "Explain transient, scoped, and singleton lifetimes in ASP.NET Core. Why is keeping a scoped DbContext in a singleton dangerous?",
            "Объясните transient, scoped и singleton в ASP.NET Core. Чем опасен scoped DbContext внутри singleton?",
            "Transient is created per resolution, scoped per scope (usually request), singleton per container. Capturing scoped state extends its lifetime and can share a non-thread-safe DbContext across requests. Create explicit scopes for background work.",
            "Transient создается при разрешении, scoped на область (обычно запрос), singleton на контейнер. Захват scoped-состояния продлевает его жизнь и может разделить непотокобезопасный DbContext между запросами. Фоновая работа создает явные scope.",
            "Ask how long each object lives and whether multiple requests could access the same mutable instance.",
            "Сопоставьте срок жизни объектов и возможность одновременного доступа запросов к одному изменяемому экземпляру."),
        new("sql", ["sql", "index", "database", "postgres", "индекс", "баз", "транзак"],
            "A query filters orders by customer and sorts by creation date. How would you investigate a suitable database index?",
            "Запрос фильтрует заказы по клиенту и сортирует по дате создания. Как подобрать и проверить индекс?",
            "Inspect the query and data distribution, consider a composite index starting with the equality filter then sort key, and verify with EXPLAIN ANALYZE. Indexes add storage and write costs; avoid claiming every query benefits.",
            "Изучить запрос и распределение данных, рассмотреть составной индекс с фильтром равенства перед ключом сортировки, проверить EXPLAIN ANALYZE. Индексы занимают место и замедляют запись; не каждый запрос выигрывает.",
            "Start with the real query and execution plan; explain both read benefits and write costs.",
            "Начните с реального запроса и плана выполнения; обсудите чтение и стоимость записи."),
        new("sql", ["sql", "database", "transaction", "postgres", "баз", "транзак"],
            "Two requests try to reserve the last seat. How would you prevent both from succeeding?",
            "Два запроса пытаются забронировать последнее место. Как не допустить успеха обоих?",
            "Protect the invariant in the database with an atomic conditional update, appropriate locking/isolation, or a unique constraint as applicable. A transaction alone at default isolation does not guarantee safety of a read-then-write sequence. Handle conflicts and retries deliberately.",
            "Защитить инвариант в БД атомарным условным обновлением, подходящей блокировкой/изоляцией либо уникальным ограничением. Сам факт транзакции на стандартной изоляции не защищает последовательность чтение-запись. Обработать конфликты и повторные попытки.",
            "Identify the invariant and make its check and update atomic.",
            "Сформулируйте инвариант и сделайте его проверку и изменение атомарными."),
        new("http", ["http", "api", "rest", "backend", "бэкенд", "сервер"],
            "A client retries a request after a timeout. How would you avoid creating the same payment or booking twice?",
            "Клиент повторяет запрос после тайм-аута. Как не создать платеж или бронь дважды?",
            "Use a scoped idempotency key and durable receipt with a uniqueness constraint, binding the key to request content and owner. Save business changes and the receipt atomically; return the prior result for a replay and reject conflicting reuse.",
            "Использовать ключ идемпотентности с областью владельца и сохраненный результат с уникальным ограничением; связать ключ с содержимым запроса. Атомарно сохранить изменение и результат; при повторе вернуть прежний результат, при другом содержимом отклонить ключ.",
            "A timeout does not tell the client whether the server committed. Think about recognizing a replay.",
            "Тайм-аут не сообщает клиенту, успел ли сервер сохранить результат. Подумайте, как распознать повтор."),
        new("testing", ["test", "unit", "тест"],
            "How would you test a service that writes to a database and calls an external API? Which failures matter?",
            "Как тестировать сервис, который пишет в БД и вызывает внешний API? Какие отказы важны?",
            "Separate domain/unit tests from integration tests of persistence and adapter contracts. Cover timeout, cancellation, retries/idempotency, and concurrency. A mocked database does not prove SQL constraints or transactional behavior.",
            "Разделять модульные тесты домена и интеграционные тесты хранения и контрактов адаптера. Проверять тайм-аут, отмену, повторы/идемпотентность и конкуренцию. Мок БД не доказывает работу SQL-ограничений и транзакций.",
            "Name a failure that only a real database test can reveal, and one a focused unit test can catch.",
            "Назовите отказ, который обнаружит реальная БД, и отказ, который проверяется модульно.")
    ];
    public static void Populate(InterviewSession session)
    {
        var text = session.Target.ToLowerInvariant();
        var general = new[] { "c#", "csharp", ".net", "dotnet", "си шарп" }.Any(text.Contains);
        var selected = Items.Where(i => general || i.Tags.Any(tag => tag.Length <= 3 ? text.Split([' ', ',', ';', '/', '\n'], StringSplitOptions.RemoveEmptyEntries).Contains(tag) : text.Contains(tag))).Take(5).ToArray();
        if (selected.Length == 0) throw new ArgumentException("This demo supports C#/.NET, async, collections, dependency injection, SQL, HTTP APIs, and testing. Choose one of these targets.");
        for (var n = 0; n < selected.Length; n++)
        {
            var i = selected[n]; var ru = session.Language == "ru";
            var suffix = session.Level switch
            {
                "middle" => ru ? " Покажите применение на примере и объясните выбранный компромисс." : " Apply this to a concrete implementation and explain one trade-off.",
                "senior" => ru ? " Сравните альтернативы, разберите отказ под нагрузкой и обоснуйте, как проверите решение." : " Compare alternatives, analyze a failure under load, and justify how you would validate the design.",
                _ => ""
            };
            var depth = session.Level switch
            {
                "middle" => ru ? " Для middle также нужны конкретный пример применения и обоснованный компромисс." : " At middle level, also require a concrete implementation example and a justified trade-off.",
                "senior" => ru ? " Для senior также нужны сравнение альтернатив, анализ отказов и способ проверки решения." : " At senior level, also require comparison of alternatives, failure analysis, and a validation strategy.",
                _ => ""
            };
            session.AddQuestion(InterviewQuestion.Create(session.Id, n, i.Topic, (ru ? i.Ru : i.En) + suffix, (ru ? i.RuRubric : i.EnRubric) + depth, ru ? i.RuHelp : i.EnHelp));
        }
    }
}
