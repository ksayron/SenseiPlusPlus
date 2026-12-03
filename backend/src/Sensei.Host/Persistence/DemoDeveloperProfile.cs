using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Client.Contracts;
using Sensei.Host.Integrations;
using Sensei.Modules.Evidence.Application;
using Sensei.Modules.Evidence.Domain;
using Sensei.Modules.Identity.Domain;
using Sensei.Modules.Identity.Infrastructure;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Persistence;

public sealed record DemoDeveloperReport(Guid OwnerId, string Email, DateTimeOffset CreatedAt, bool Created,
    int Checks, KnowledgeSummary[] Knowledge);
public sealed record DemoLabelCleanupReport(int ChecksUpdated, int ObservationsUpdated);

/// <summary>Explicit synthetic history for an isolated local demo account. Never runs at server startup.</summary>
public static class DemoDeveloperProfile
{
    public const string Email = "demo.developer@sensei.local";
    public static readonly Guid OwnerId = Guid.Parse("d6c4d1bb-b021-48db-a6b1-c308747ca339");
    private const string Model = "demo-fixture-v1 (synthetic history; no AI invocation)";
    private sealed record Question(string Prompt, string Code, string Correct, string Incorrect);
    private sealed record Topic(string Key, Question[] Questions);
    private sealed record Check(int DaysAgo, string Title, string Topic, int Correct);

    private static readonly Topic[] Topics =
    [
        new("cse-methods-results", [
            new("Зачем проверять пустое название до сохранения?", "if (string.IsNullOrWhiteSpace(title)) return false;", "Чтобы не сохранить недопустимое состояние и вернуть отказ вызывающему коду.", "Проверка нужна только для ускорения сохранения."),
            new("Что означает возвращаемый bool?", "bool Rename(Guid id, string title)", "Успешность операции; false означает, что переименование не выполнено.", "Это количество переименованных записей."),
            new("Изменит ли Trim исходную строку?", "var normalized = title.Trim();", "Нет, строка неизменяема; Trim возвращает строку без крайних пробелов.", "Да, Trim меняет все ссылки на исходную строку."),
            new("Как обработать отсутствующий фильм?", "var item = Find(id); if (item is null) return false;", "Вернуть отказ до обращения к свойствам отсутствующего объекта.", "Продолжить работу: null автоматически создаст новый объект.")]),
        new("cse-objects-contracts", [
            new("Зачем сервису интерфейс хранилища?", "CatalogService(IMovieRepository movies)", "Он задаёт контракт зависимости и позволяет подменить реализацию в тесте.", "Интерфейс автоматически открывает соединение с БД."),
            new("Что гарантирует readonly для поля коллекции?", "readonly List<Movie> movies = [];", "Нельзя переназначить поле, но содержимое списка остаётся изменяемым.", "Все элементы списка становятся неизменяемыми."),
            new("Как сравнивать идентичность фильма?", "movie.Id == requestedId", "По устойчивому идентификатору, а не по совпадению названий.", "По позиции фильма в текущем списке."),
            new("Почему инвариант проверяется внутри сервиса?", "public bool Rename(Guid id, string title)", "Чтобы правило действовало для любого вызывающего клиента.", "UI всегда гарантирует корректность, серверная проверка не нужна.")]),
        new("cse-collections-cost", [
            new("Какова стоимость FindIndex в худшем случае?", "movies.FindIndex(x => x.Id == id)", "O(n): может потребоваться просмотр всего списка.", "O(1), потому что поиск задан лямбдой."),
            new("Сколько элементов может проверить Any?", "movies.Any(x => x.Title == title)", "До n элементов; поиск прекращается при первом совпадении.", "Any всегда проверяет только первый элемент."),
            new("Почему RemoveAt может быть линейным?", "movies.RemoveAt(index);", "Элементы после удалённого сдвигаются; стоимость может достигать O(n).", "RemoveAt всегда O(1), поскольку индекс известен."),
            new("Когда оправдан Dictionary по Id?", "Dictionary<Guid, Movie> byId", "При частом поиске по Id; среднее время поиска близко к O(1), ценой памяти и поддержки индекса.", "Словарь гарантирует сортировку фильмов по названию.")]),
        new("cse-linq-execution", [
            new("Когда выполняется фильтрация Where?", "var query = movies.Where(x => x.Ready);", "При перечислении результата, а не при объявлении запроса.", "Where немедленно создаёт независимую копию списка."),
            new("Для чего нужен ToList?", "var snapshot = query.ToList();", "Он выполняет запрос и сохраняет результат перечисления в новом списке.", "Он откладывает выполнение до следующего запроса."),
            new("Что даст повторное перечисление запроса?", "query.Count(); query.ToArray();", "Возможны два прохода и другие результаты, если источник изменился.", "LINQ автоматически кэширует первый результат."),
            new("Почему не нужно вызывать ToList до фильтра?", "db.Movies.Where(x => x.Ready).ToList();", "Фильтр может выполниться в БД до загрузки строк в память.", "Порядок не влияет на число загруженных строк.")]),
        new("cse-async-cancellation", [
            new("Что делает await при ожидании I/O?", "var movie = await repository.GetAsync(id, ct);", "Приостанавливает продолжение метода без обязательной блокировки потока.", "Всегда создаёт отдельный поток для каждого вызова."),
            new("Достаточно ли принять CancellationToken?", "Task SaveAsync(Movie movie, CancellationToken ct)", "Нет, его нужно передать отменяемым операциям и корректно обработать отмену.", "Да, рантайм автоматически отменит любую вложенную операцию."),
            new("Почему опасен fire-and-forget в обработчике?", "_ = repository.SaveAsync(movie, ct);", "Запрос может завершиться до сохранения; ошибки и время жизни зависимости теряются.", "Запись обязательно завершится до отправки HTTP-ответа."),
            new("Зачем возвращать Task вместо async void?", "Task UpdateAsync(CancellationToken ct)", "Вызывающий код может дождаться завершения и наблюдать исключения.", "Разницы нет, исключения всегда попадают вызывающему коду.")]),
        new("cse-errors-resources", [
            new("Зачем использовать using для потока?", "using var stream = File.OpenRead(path);", "Чтобы гарантировать Dispose при выходе из области, включая исключение.", "Чтобы файл навсегда остался открытым для повторного чтения."),
            new("Почему нельзя молча игнорировать исключение записи?", "try { Save(); } catch { }", "Клиент получит ложный успех, а данные могут не сохраниться.", "Пустой catch автоматически повторит сохранение."),
            new("Что сохраняет throw без аргумента?", "catch (IOException) { throw; }", "Исходную информацию стека исключения.", "Он заменяет исключение успешным результатом."),
            new("Нужно ли считать отмену сбоем сервера?", "catch (OperationCanceledException) when (ct.IsCancellationRequested)", "Ожидаемую отмену вызывающей стороны следует отличать от неожиданной ошибки.", "Любая отмена означает повреждение данных и HTTP 500.")])
    ];

    private static readonly Check[] History =
    [
        new(80, "Добавление фильма: валидация входных данных", "cse-methods-results", 3),
        new(68, "Каталог: контракт репозитория и модель фильма", "cse-objects-contracts", 3),
        new(56, "Поиск фильма: стоимость операций со списком", "cse-collections-cost", 1),
        new(44, "Фильтры каталога: LINQ и снимок результата", "cse-linq-execution", 2),
        new(32, "Загрузка каталога: async и отмена запроса", "cse-async-cancellation", 1),
        new(20, "Импорт каталога: ошибки и освобождение ресурсов", "cse-errors-resources", 3),
        new(12, "Переименование: нормализация и результат операции", "cse-methods-results", 4),
        new(4, "Удаление фильма: повторная проверка коллекций", "cse-collections-cost", 2)
    ];

    public static async Task<DemoDeveloperReport> SeedAsync(IServiceProvider services, IHostEnvironment environment,
        string? password, CancellationToken ct = default)
    {
        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("Demo profiles are allowed only in Development or Testing.");
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var tx = scope.ServiceProvider.GetRequiredService<TransactionRunner>();
        var knowledge = scope.ServiceProvider.GetRequiredService<KnowledgeService>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        return await tx.RunAsync(async () =>
        {
            await tx.LockAsync("demo:developer-profile:v1", ct);
            await tx.LockAsync($"learning:owner:{OwnerId}", ct);
            var profile = await db.Set<UserAccount>().SingleOrDefaultAsync(x => x.Id == OwnerId, ct);
            var created = profile is null;
            if (profile is null)
            {
                if (await db.Set<UserAccount>().AnyAsync(x => x.Email == Email, ct))
                    throw new InvalidOperationException("The demo email is already used by a different profile.");
                if (string.IsNullOrWhiteSpace(password))
                    throw new ArgumentException("Set SENSEI_DEMO_PASSWORD for the first creation of the demo account.");
                var concepts = await db.Set<Concept>().Where(x => x.IsActive).ToDictionaryAsync(x => x.Key, ct);
                if (Topics.Any(x => !concepts.ContainsKey(x.Key)))
                    throw new InvalidOperationException("Install the C# engineering curriculum before creating the demo profile. No publication is performed by this command.");
                profile = UserAccount.Create(Email, "Алексей Морозов · Demo", "ru", "ru", "Europe/Minsk", now.AddDays(-90));
                db.Entry(profile).Property(x => x.Id).CurrentValue = OwnerId;
                db.Add(profile);
                var users = scope.ServiceProvider.GetRequiredService<UserManager<LoginAccount>>();
                var identity = await users.CreateAsync(new LoginAccount { Id = OwnerId, UserName = Email, Email = Email, LockoutEnabled = true }, password);
                if (!identity.Succeeded) throw new ArgumentException(string.Join(" ", identity.Errors.Select(x => x.Description)));
                db.Add(new DeveloperFocus { OwnerId = OwnerId, Specialization = "Backend-разработчик",
                    Stack = "C#, .NET, ASP.NET Core, EF Core, PostgreSQL, LINQ" });
                await db.SaveChangesAsync(ct);
                // PostgreSQL timestamps have microsecond precision; report the persisted date on every run.
                await db.Entry(profile).ReloadAsync(ct);
                foreach (var check in History)
                {
                    var topic = Topics.Single(x => x.Key == check.Topic);
                    var concept = concepts[topic.Key].Id;
                    var at = now.AddDays(-check.DaysAgo);
                    var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"sensei-demo-history-v1:{check.Title}")));
                    var payload = new CodeQuizImport(Guid.NewGuid(), 1, fingerprint, check.Title, Model,
                        topic.Questions.Select((q, i) => new CodeQuizQuestion($"q{i + 1}", concept, q.Prompt, q.Code, q.Correct,
                            i < check.Correct ? q.Correct : q.Incorrect, i < check.Correct ? 1 : 0,
                            $"{(i < check.Correct ? "Верно. " : "Нужно повторить: ")}{q.Correct}")).ToArray(), false, false, at);
                    CodeQuizContract.Validate(payload);
                    var before = (await knowledge.Summaries(OwnerId, concept, ct)).SingleOrDefault()?.InternalEstimate;
                    var observation = EvidenceObservation.Create(OwnerId, concept, "Code understanding",
                        EvidenceSignalKind.ClientReportedAssessment, EvidenceSourceKind.CodeQuizAssessment, payload.Id,
                        AssistanceLevel.None, "Prepared history; knowledge-code-v1; client reported", at);
                    var contribution = new CodeQuizConceptContribution { OwnerId = OwnerId, AssessmentId = payload.Id,
                        ConceptId = concept, ObservationId = observation.Id, StageFingerprint = fingerprint,
                        Score = check.Correct / 4d, ReceivedAt = at };
                    db.Add(observation);
                    db.Add(contribution);
                    await knowledge.RebuildAsync(OwnerId, concept, ct, pendingCode: contribution);
                    var after = db.ChangeTracker.Entries<KnowledgeState>().Single(x => x.Entity.OwnerId == OwnerId && x.Entity.ConceptId == concept).Entity.Estimate;
                    db.Add(new CodeQuizAssessment { Id = payload.Id, OwnerId = OwnerId, StageFingerprint = fingerprint,
                        Title = payload.Title, Model = Model, PayloadJson = JsonSerializer.Serialize(payload, CodeQuizContract.Json),
                        Digest = CodeQuizContract.Digest(payload), ReceivedAt = at,
                        ImpactJson = JsonSerializer.Serialize(new[] { new CodeQuizImpact(concept, before, after, contribution.Score, true, observation.Id) }, CodeQuizContract.Json) });
                    await db.SaveChangesAsync(ct);
                }
            }
            if (profile.Email != Email) throw new InvalidOperationException("The demo profile ID belongs to a different account.");
            await db.SaveChangesAsync(ct);
            return new DemoDeveloperReport(OwnerId, Email, profile.CreatedAt, created,
                await db.Set<CodeQuizAssessment>().CountAsync(x => x.OwnerId == OwnerId, ct),
                await knowledge.Summaries(OwnerId, null, ct));
        }, ct);
    }

    public static async Task<DemoLabelCleanupReport> CleanLabelsAsync(IServiceProvider services, IHostEnvironment environment,
        CancellationToken ct = default)
    {
        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("Demo profile maintenance is allowed only in Development or Testing.");
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
        var tx = scope.ServiceProvider.GetRequiredService<TransactionRunner>();
        return await tx.RunAsync(async () =>
        {
            await tx.LockAsync("demo:developer-profile:v1", ct);
            await tx.LockAsync($"learning:owner:{OwnerId}", ct);
            if (!await db.Set<UserAccount>().AnyAsync(x => x.Id == OwnerId && x.Email == Email, ct))
                throw new InvalidOperationException("The dedicated demo account was not found.");
            var checks = await db.Set<CodeQuizAssessment>().Where(x => x.OwnerId == OwnerId && x.Model == Model).ToArrayAsync(ct);
            var changed = 0;
            foreach (var check in checks)
            {
                var original = JsonSerializer.Deserialize<CodeQuizImport>(check.PayloadJson, CodeQuizContract.Json)
                    ?? throw new InvalidOperationException("The prepared check payload is invalid.");
                var clean = original with { Title = CleanLabel(original.Title),
                    Questions = original.Questions.Select(q => q with { Feedback = CleanLabel(q.Feedback) }).ToArray() };
                CodeQuizContract.Validate(clean);
                var digest = CodeQuizContract.Digest(clean);
                if (check.Title == clean.Title && check.Digest == digest) continue;
                // Only prepared fixture records may be relabeled. Real agent submissions remain immutable.
                db.Entry(check).Property(x => x.Title).CurrentValue = clean.Title;
                db.Entry(check).Property(x => x.PayloadJson).CurrentValue = JsonSerializer.Serialize(clean, CodeQuizContract.Json);
                db.Entry(check).Property(x => x.Digest).CurrentValue = digest;
                changed++;
            }
            var ids = checks.Select(x => x.Id).ToArray();
            var observations = await db.Set<EvidenceObservation>().Where(x => x.OwnerId == OwnerId &&
                x.SourceKind == EvidenceSourceKind.CodeQuizAssessment && ids.Contains(x.SourceId) &&
                (x.Aspect == "Demo code understanding (synthetic)" || x.Conditions == "Synthetic demo history; not a real AI assessment")).ToArrayAsync(ct);
            foreach (var observation in observations)
            {
                if (observation.Aspect == "Demo code understanding (synthetic)")
                    db.Entry(observation).Property(x => x.Aspect).CurrentValue = "Code understanding";
                if (observation.Conditions == "Synthetic demo history; not a real AI assessment")
                    db.Entry(observation).Property(x => x.Conditions).CurrentValue = "Prepared history; knowledge-code-v1; client reported";
                db.Entry(observation).Property(x => x.Version).CurrentValue = observation.Version + 1;
            }
            return new DemoLabelCleanupReport(changed, observations.Length);
        }, ct);
    }

    private static string CleanLabel(string value) => value
        .Replace("[Демо-история] ", "", StringComparison.Ordinal)
        .Replace("Синтетический пример для демо. ", "", StringComparison.Ordinal);
}
