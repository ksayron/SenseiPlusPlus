using Sensei.Modules.Learning.Domain;

namespace Sensei.Modules.Learning.Application;

public sealed record PracticeOption(string Id, string Text);
public sealed record ScenarioStep(string Id, string Kind, string Phase, string Title, string Prompt, PracticeOption[] Options, string Expected, string Hint, string Reference, string? Failure = null);
public sealed record PracticeDefinition(string Key, int SchemaVersion, string Revision, string ConceptKey, string Title, string Description, string Layout, string? MaterialKey, ContentBlock[] Article, string[] Sources, ScenarioStep[] Steps)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Hash => PracticePolicy.Hash(System.Text.Json.JsonSerializer.Serialize(this, PracticePolicy.Json));
}
public static class PracticeCatalogue
{
    public const string MaterialKey = "backend-source:rabbitmq";
    public const string Starter = """
using Microsoft.Extensions.DependencyInjection;

public static class Solution
{
    public static void Configure(IServiceCollection services)
    {
        services.AddScoped<WorkUnit>();
        services.AddSingleton<IProcessor, Processor>();
    }
}

public sealed class Processor(WorkUnit unit) : IProcessor
{
    public void Run() => unit.Execute();
}
""";
    public const string ReferenceCode = """
using Microsoft.Extensions.DependencyInjection;

public static class Solution
{
    public static void Configure(IServiceCollection services)
    {
        services.AddScoped<WorkUnit>();
        services.AddSingleton<IProcessor, Processor>();
    }
}

public sealed class Processor(IServiceScopeFactory scopes) : IProcessor
{
    public void Run()
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<WorkUnit>().Execute();
    }
}
""";
    public static PracticeDefinition[] All(string locale, int variant = 0) => [Messaging(locale, variant), Dependency(locale, variant), Http(locale, variant), TicketRace.Definition(locale), PriceCache.Definition(locale), CheckoutTrace.Definition(locale), ReleaseRace.Definition(locale), RecreateVolume.Definition(locale), RollingUpdate.Definition(locale), EfOrders.Definition(locale), SlotCancellation.Definition(locale), BookEndpoint.Definition(locale), RestoreLedger.Definition(locale), ReleaseIndex.Definition(locale), LayerBuild.Definition(locale), StreamDecoder.Definition(locale), BoundarySuite.Definition(locale), ApiContract.Definition(locale), WorkerQuota.Definition(locale), RosterAccess.Definition(locale), OrderMachine.Definition(locale), LogProjection.Definition(locale), ServiceMatch.Definition(locale), TopicBinding.Definition(locale), OffsetCursor.Definition(locale), MissCoordination.Definition(locale), PageCursor.Definition(locale), TailBudget.Definition(locale), InvoiceRows.Definition(locale), OrderKeys.Definition(locale), AmountConstraint.Definition(locale), RowRevision.Definition(locale), ForeignSwitch.Definition(locale), RevenuePipe.Definition(locale), LocalTransaction.Definition(locale), ScopedImport.Definition(locale), TrackedPreview.Definition(locale), InvoiceRounding.Definition(locale), DrainChannel.Definition(locale), PipelineOrder.Definition(locale), DeadlineChain.Definition(locale), ..ChapterPrograms.All.Select(p => p.Definition(locale))];
    public static PracticeDefinition Get(string key, string locale, int variant = 0) => All(locale, variant).SingleOrDefault(x => x.Key == key) ?? throw new ArgumentException("unknown_scenario");
    private static PracticeDefinition Messaging(string locale, int variant)
    {
        var ru = locale == "ru";
        string L(string a, string b) => ru ? a : b;
        PracticeOption O(string id, string a, string b) => new(id, L(a, b));
        ScenarioStep S(string id, string kind, string phase, string a, string b, string pa, string pb, PracticeOption[] opts, string expected, string ha, string hb, string ra, string rb, string? failure = null) => new(id, kind, phase, L(a,b), L(pa,pb), opts, expected, L(ha,hb), L(ra,rb), failure);
        return new("message-ack", 2, "ack-4", "messaging-mechanisms-acknowledgements",
            L("Подтверждение и повторная доставка", "Acknowledgements and redelivery"),
            L("Соедините компоненты и проверьте обработку сообщения при сбое.", "Connect components and test message processing under failure."), "lesson", MaterialKey,
            Article(ru), ["https://www.rabbitmq.com/docs/confirms", "https://www.rabbitmq.com/docs/reliability"],
            [S("predict", "choice", "learning", "Сбой после подтверждения", "Failure after acknowledgement",
                "Потребитель отправил ack, затем остановился до записи заказа. Вернёт ли брокер это сообщение после восстановления соединения?", "The consumer sent ack, then stopped before storing the order. Will the broker redeliver this message after reconnection?",
                [O("yes", "Да", "Yes"), O("no", "Нет", "No"), O("unknown", "Неизвестно", "Unknown")], "no",
                "Что брокер узнал из ack?", "What did ack tell the broker?", "Ack разрешает убрать доставку. Брокер не проверяет запись в БД.", "Ack permits removal of the delivery. The broker does not inspect the database."),
             S("model", "graph", "learning", "Соберите обработку", "Build the processing flow",
                "Настройте доставку, запись и ack. До запуска выберите исход. Проверьте остановку до записи и после записи до ack.", "Configure delivery, write and ack. Predict the outcome before running. Test a stop before the write and after the write but before ack.", [], "safe",
                "Ack после записи защищает от потери. Повтор после записи всё ещё возможен.", "Acknowledging after the write protects against loss. Redelivery after a write remains possible.",
                "Доставка: брокер → потребитель. Запись: потребитель → БД. Ack: потребитель → брокер, после записи. Уникальный ID сообщения и эффект записываются атомарно.", "Delivery: broker → consumer. Write: consumer → database. Ack: consumer → broker, after the write. Record the unique message ID and its effect atomically.", "after-write"),
             S("rule", "choice", "learning", "Восстановите правило", "Reconstruct the rule",
                "Почему одного переноса ack после записи недостаточно для защиты от двойного списания?", "Why is moving ack after the write insufficient to prevent a double debit?",
                [O("window", "Запись могла завершиться, а ack — не дойти", "The write may finish while ack never arrives"), O("broker", "Брокер читает БД перед повтором", "The broker reads the database before retrying"), O("never", "После записи повторов нет", "There are no retries after a write")], "window",
                "Рассмотрите остановку между двумя действиями.", "Consider a stop between the two actions.", "Потерянный ack оставляет неопределённость. Повтор должен узнавать уже применённый эффект по стабильному ID.", "A lost ack leaves uncertainty. A retry must recognize an already applied effect by a stable ID."),
             new("refund-v1", "lab", "transfer", L("Один возврат, два зачисления", "One refund, two credits"),
                L("Исправьте обработку повторных доставок.", "Repair redelivery handling."), [], "refund-v1",
                L("Что переживает перезапуск?", "What survives a restart?"),
                L("Фиксируйте эффект и стабильный идентификатор вместе либо сделайте получателя идемпотентным. Подтверждайте только после записи.",
                  "Store the effect and stable ID together or make the receiver idempotent. Acknowledge only after commit."))]);
    }
    private static ContentBlock[] Article(bool ru) => ru ?
    [new("heading", "Подтверждение и повторная доставка"),
     new("paragraph", "Сообщение об оплате проходит через брокер, потребитель и базу заказов. Эти компоненты не выполняют общую атомарную операцию. Между получением сообщения, записью результата и отправкой подтверждения процесс может остановиться. Надёжную обработку определяет поведение в этих промежутках."),
     new("heading", "Что подтверждает ack"),
     new("paragraph", "В ручном режиме потребитель посылает ack брокеру, когда считает доставку обработанной. После этого брокер может убрать её. Это не проверка базы данных. Publisher confirm относится к другому участку: отправителю и брокеру; он не подтверждает выполнение бизнес-операции потребителем."),
     new("heading", "Два промежутка сбоя"),
     new("paragraph", "Сначала ack, затем запись: остановка между ними оставит заказ несохранённым, хотя доставка уже подтверждена. Сначала запись, затем ack: потеря соединения между ними может привести к повторной доставке. Перенос ack меняет риск потери на необходимость корректно обработать повтор."),
     new("heading", "Как сохранить один эффект"),
     new("paragraph", "В учебной модели каждое событие имеет стабильный messageId. В одной транзакции БД вставляет этот ID в таблицу обработанных сообщений и изменяет заказ. Уникальное ограничение отклоняет повторную вставку ID, поэтому повтор не создаёт второй эффект. Ack отправляется после фиксации транзакции. Если транзакция не завершилась, ID и эффект не сохраняются, а повтор может выполнить операцию."),
     new("paragraph", "Для внешнего платежа одной транзакции локальной БД недостаточно: внешний сервис тоже должен поддерживать идемпотентную операцию либо потребуется отдельный протокол согласования. Флаг redelivered полезен для диагностики, но не заменяет стабильный ID и защиту операции."),
     new("heading", "Проверьте модель"),
     new("paragraph", "Перед каждым экспериментом предскажите результат. Сравните остановку до записи и после записи до ack. Спросите у модели, какое состояние сохранила БД и какое состояние знает брокер. Затем перенесите правило на начисление баллов: одно событие должно дать один эффект даже при двух доставках.")]
    : [new("heading", "Acknowledgements and redelivery"),
       new("paragraph", "A payment message passes through a broker, a consumer and an orders database. They do not share one atomic operation. The process can stop between receiving the message, storing its effect and acknowledging delivery. Reliable processing depends on what happens in those gaps."),
       new("heading", "What ack confirms"),
       new("paragraph", "In manual mode the consumer sends ack when it considers a delivery processed. The broker can then remove it. This does not verify the database. Publisher confirms cover a different boundary, from publisher to broker; they do not confirm the consumer's business operation."),
       new("heading", "Two failure windows"),
       new("paragraph", "Ack then write: a stop between them can leave an order missing after the delivery was acknowledged. Write then ack: a connection failure between them can lead to redelivery. Moving ack changes the loss risk into a requirement to handle a repeat correctly."),
       new("heading", "Preserve one effect"),
       new("paragraph", "In this model every event carries a stable messageId. One database transaction inserts that ID into a processed-messages table and changes the order. A unique constraint rejects a second insertion, so a repeat cannot create another effect. Send ack after commit. If the transaction fails, neither the ID nor the effect remains, and redelivery can perform the operation."),
       new("paragraph", "A local database transaction cannot include an external payment by itself. That service must also support idempotent operations, or a separate coordination protocol is needed. The redelivered flag helps diagnosis; it does not replace a stable ID and protection of the operation."),
       new("heading", "Test the model"),
       new("paragraph", "Predict before each experiment. Compare a stop before the write with a stop after the write but before ack. Track what the database stored and what the broker knows. Then transfer the rule to awarding points: one event should produce one effect even when delivered twice.")];
    public const string StageStarter = """
using Microsoft.Extensions.DependencyInjection;

public static class Solution
{
    public static void Configure(IServiceCollection services)
    {
        services.AddScoped<WorkUnit>();
        services.AddSingleton<IProcessor, Processor>();
    }
}

public sealed class Processor(IServiceScopeFactory scopes) : IProcessor
{
    public void Run()
    {
        using var scope = scopes.CreateScope();
        var unit = scope.ServiceProvider.GetRequiredService<WorkUnit>();
        unit.Execute();
        unit.Execute();
    }
}
""";
    public const string StageReference = """
using Microsoft.Extensions.DependencyInjection;

public static class Solution
{
    public static void Configure(IServiceCollection services)
    {
        services.AddScoped<WorkUnit>();
        services.AddSingleton<IProcessor, Processor>();
    }
}

public sealed class Processor(IServiceScopeFactory scopes) : IProcessor
{
    public void Run()
    {
        ExecuteStage();
        ExecuteStage();
    }

    private void ExecuteStage()
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<WorkUnit>().Execute();
    }
}
""";
    private static PracticeDefinition Dependency(string locale, int variant)
    {
        var ru = locale == "ru"; string L(string a,string b) => ru?a:b;
        var hint = L("Создавайте scope внутри Run и освобождайте его после работы. Не сохраняйте WorkUnit между вызовами.", "Create a scope inside Run and dispose it after work. Do not retain WorkUnit between calls.");
        return new("di-scope",2,"di-3","csharp-30-aspnet-03-02-lifetimes",L("Scoped-зависимость в singleton", "Scoped dependency in a singleton"),L("Найдите захваченную зависимость и исправьте C# с проверкой поведения.","Find the captured dependency and repair C# with behavioral tests."),"lab",null,[],["https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes"],
            [new("diagnose","choice","learning",L("Найдите причину","Find the cause"),L("Singleton Processor хранит scoped WorkUnit. Что нарушено?","Singleton Processor retains scoped WorkUnit. What is wrong?"),
                [new("capture",L("Зависимость живёт дольше своего scope","The dependency outlives its scope")),new("slow",L("Scoped всегда работает медленнее","Scoped is always slower")),new("none",L("Нарушений нет","Nothing is wrong"))],"capture",hint,L("Singleton должен получать отдельный scope для каждой операции.","The singleton needs a separate scope for each operation.")),
             new("repair","code","learning",L("Исправьте обработчик","Repair the processor"),L("Сохраните IProcessor как singleton. Каждый Run должен выполнить WorkUnit ровно один раз в новом scope и освободить его до возврата. IProcessor и WorkUnit предоставляет стенд; их менять нельзя. Работают Microsoft.Extensions.DependencyInjection, WorkUnit.Execute().","Keep IProcessor singleton. Each Run must execute WorkUnit exactly once in a new scope and dispose it before returning. The harness supplies IProcessor and WorkUnit; do not redefine them. Microsoft.Extensions.DependencyInjection and WorkUnit.Execute() are available."),[],"pass",hint,ReferenceCode),
             new("transfer-isolated-stages","code","transfer",L("Новый случай: двухэтапная обработка","New case: a two-stage processor"),L("Один вызов Run выполняет два последовательных этапа. Сейчас оба используют один WorkUnit. Оставьте IProcessor singleton и WorkUnit scoped. Каждый этап должен вызвать Execute один раз в собственной области. Если первый этап выбросил исключение, не запускайте второй и не подавляйте ошибку. Освободите созданные WorkUnit даже при сбое; параллельные вызовы Run не должны их разделять.","Each Run performs two sequential stages. Both currently reuse the same WorkUnit. Keep IProcessor singleton and WorkUnit scoped. Each stage calls Execute once in a separate scope. If the first stage throws, do not execute the second stage or suppress the exception. Dispose the created WorkUnits even on failure; concurrent Runs must not share them."),[],"pass",L("Что вернёт повторное разрешение scoped-сервиса в той же области?","What does resolving a scoped service twice in the same scope give you?"),StageReference)]);
    }
    private static PracticeDefinition Http(string locale, int variant)
    {
        var ru=locale=="ru"; string L(string a,string b)=>ru?a:b;
        var options=new[]{new PracticeOption("retry",L("Повторить тот же запрос","Retry the same request")),new PracticeOption("status",L("Проверить статус операции","Check operation status")),new PracticeOption("unknown",L("Уточнить контракт API","Clarify the API contract"))};
        ScenarioStep S(string id,string phase,string title,string prompt,string expected,string reference)=>new(id,"choice",phase,title,prompt,options,expected,L("Тайм-аут не сообщает, применил ли сервер операцию. Проверьте семантику и идентификатор операции.","A timeout does not tell you whether the server applied the operation. Check semantics and operation identity."),reference);
        return new("http-retry",2,"http-3","http-semantics-idempotency",L("Повтор HTTP-запроса после тайм-аута","Retry an HTTP request after timeout"),L("Сопоставьте похожие сбои с разными гарантиями API.","Distinguish similar failures with different API guarantees."),"lab",null,[],["https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2.2"],
            [S("put","learning",L("Замена настройки","Replace a setting"),L("PUT /settings/theme задаёт значение dark. Ответ потерян. Контракт гарантирует идемпотентную замену без дополнительных действий. Что допустимо?","PUT /settings/theme sets dark. The response was lost. The contract guarantees idempotent replacement without additional actions. What is allowed?"),"retry",L("Повтор задаёт то же конечное состояние; это не обещает одинаковый ответ или отсутствие записей в журнале.","Repeating requests the same final state; it does not promise identical responses or no log entries.")),
             S("payment","learning",L("Платёж без ключа","Payment without a key"),L("POST /payments мог списать деньги. Ключа идемпотентности нет. Статус доступен по заранее созданному operationId. Что сделать до нового платежа?","POST /payments may have charged money. There is no idempotency key. Status is available by the pre-created operationId. What should happen before another payment?"),"status",L("Узнайте исход существующей операции; новый платёж может повторить списание.","Find the existing operation's outcome; a new payment could charge again.")),
             S("contract","learning",L("Заголовок без гарантий","A header without guarantees"),L("Клиент отправил POST /orders с Idempotency-Key. Про поддержку ключа, срок хранения и область действия сервер ничего не сообщает. Достаточно ли этого для безопасного повтора?","The client sent POST /orders with Idempotency-Key. The server documents no support, retention window or scope for the key. Is that enough for safe retry?"),"unknown",L("Название заголовка не устанавливает поведение сервера. Нужен контракт обработки повторов.","A header name does not establish server behavior. A deduplication contract is needed.")),
             new("reservation-policy-v1","http-policy","transfer",L("Одна бронь после тайм-аута","One booking after a timeout"),
                L("Ответ на POST /reservations потерян. Соберите обработчик, который вернёт подтверждённую бронь ровно один раз. В пределах 10 минут тот же ключ и тело возвращают прежний результат, с 10:00 гарантия исчезает. GET по ID операции доступен всегда. pending завершится при повторном опросе, absent окончательно исключает запись. Не меняйте тело запроса.",
                  "POST /reservations timed out. Recover exactly one confirmed booking. Replaying the same key and body within 10 minutes returns the original result. At 10:00 that guarantee ends. GET by operation ID remains available. A pending booking settles on the next poll; absent definitively rules out a write. Keep the payload unchanged."),
                [],"policy-v1",L("Проверьте границу окна и незавершённый запрос.","Check the window boundary and the in-flight request."),
                L("Пока ключ действует, допустим повтор с тем же ключом или сверка. После истечения сначала уточните статус. Дождитесь решения pending; новую запись создавайте только при подтверждённом отсутствии брони.",
                  "Within the window, replay the same key or reconcile. After expiry, read status first. Poll pending; only create a new booking after definitive absence."))]);
    }
}
