namespace Sensei.Modules.Learning.Application;

public sealed record ChapterCase(string Key, string Expression, string Expected);
public sealed record ChapterProgram(string Key, string Concept, string TitleRu, string TitleEn,
    string PromptRu, string PromptEn, string IntroRu, string IntroEn, string[] AnswersRu, string[] AnswersEn,
    string HintRu, string HintEn, string Starter, string Reference, ChapterCase[] Visible, ChapterCase[] Extra)
{
    public string Revision => Key + "-1";
    public PracticeDefinition Definition(string locale)
    {
        bool ru = locale == "ru";
        string title = ru ? TitleRu : TitleEn;
        string hint = ru ? HintRu : HintEn;
        var choices = ru ? AnswersRu : AnswersEn;
        return new(Key, 2, Revision, Concept, title, hint, "lab", null, [], [],
        [
            new("intro","choice","learning",ru ? "Перед стартом" : "Before you start",
                ru ? IntroRu : IntroEn, [new("o0",choices[0]),new("o1",choices[1]),new("o2",choices[2])],"o1",hint,choices[1]),
            new(Revision,"code","transfer", title, ru ? PromptRu : PromptEn, [],"pass",hint,Reference)
        ]);
    }

    // Only the adapter and inputs travel into the sandbox, never the expected values.
    public ChapterCase[] Tests(bool grade) => grade ? [..Visible, ..Extra] : Visible;
    public string Adapter(bool grade)
    {
        var calls = Tests(grade).Select(test => "Record(() => " + test.Expression + ");");
        return """

internal static class SenseiChecks
{
    static void Record(System.Func<object?> call)
    {
        try { System.Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(call())); }
        catch (System.Exception) { System.Console.WriteLine("EXCEPTION"); }
    }
    public static void Main()
    {
""" + "\n" + string.Join("\n", calls) + "\n    }\n}\n";
    }
}

public static class ChapterPrograms
{
    public static readonly ChapterProgram[] All =
    [
        new("cs-greeting",
            "csharp-01-01-program",
            "Запуск с аргументами",
            "Launch arguments",
            "Заверши функцию, которую вызывает точка входа утилиты. Она получает args без имени программы. Верни «Hello, Имя!» для первого аргумента, убрав пробелы по краям. Если его нет или он пустой, используй world. Не печатай результат: вывод делает вызывающий код. Проверь [\"Ada\"] и пустой массив.",
            "Complete the function called by a console entry point. args excludes the executable. Return “Hello, Name!” for the trimmed first argument. Missing or blank means world. Return the string; the caller handles printing. Try [\"Ada\"] and no arguments.",
            "Команда tool Ada Bob. Какое значение у args[0]?",
            "Running tool Ada Bob, what is args[0]?",
            ["tool", "Ada", "Bob"], ["tool", "Ada", "Bob"],
            "Обработай запуск без аргументов и запуск с именем.",
            "Handle a name and a launch with no arguments.",
            """
public static class Solution
{
    public static string Greet(string[] args)
    {
        return "Hello, " + args[0] + "!";
    }
}
""",
            """
public static class Solution
{
    public static string Greet(string[] args)
    {
        var name = args.Length == 0 ? "" : args[0].Trim();
        return $"Hello, {(name.Length == 0 ? "world" : name)}!";
    }
}
""",
            [new("first", "Solution.Greet([\"Ada\"])", "\"Hello, Ada!\""),
             new("empty", "Solution.Greet([])", "\"Hello, world!\"")],
            [new("trim", "Solution.Greet([\"  Lin  Mei   \",\"other\"])", "\"Hello, Lin  Mei!\""),
             new("space", "Solution.Greet([\"  \",\"Bob\"])", "\"Hello, world!\"")]),
        new("cs-streak",
            "csharp-02-04-loops",
            "Самая длинная серия",
            "Longest streak",
            "Напиши Longest. Верни длину самой длинной непрерывной серии значений строго больше limit. Пустой массив даёт 0. Не сортируй массив. Для [4,5,0,9] с limit=3 ответ 2, а для [3,3] ответ 0.",
            "Implement Longest. Return the longest consecutive run of values strictly greater than limit, or 0 for an empty array. Do not sort. [4,5,0,9] at 3 gives 2; [3,3] gives 0.",
            "Значения 4,0,4 при пороге 3. Самая длинная серия?",
            "Values 4,0,4 at threshold 3. Longest streak?",
            ["2", "1", "0"], ["2", "1", "0"],
            "Различай текущую серию и лучший результат.",
            "Track a current streak separately from the best.",
            """
public static class Solution
{
    public static int Longest(int[] values, int limit)
    {
        int count = 0;
        foreach (var value in values)
            if (value > limit) count++;
        return count;
    }
}
""",
            """
public static class Solution
{
    public static int Longest(int[] values, int limit)
    {
        int best = 0, current = 0;
        foreach (var value in values)
        {
            current = value > limit ? current + 1 : 0;
            best = Math.Max(best, current);
        }
        return best;
    }
}
""",
            [new("split", "Solution.Longest([4,5,0,9],3)", "2"),
             new("equal", "Solution.Longest([3,3],3)", "0")],
            [new("empty", "Solution.Longest([],1)", "0"),
             new("tail", "Solution.Longest([-4,-3,-1,-1],-3)", "2"),
             new("inner", "Solution.Longest([1,4,4,4,1],2)", "3")]),
        new("cs-contact",
            "csharp-03-04-null",
            "Карточка без имени",
            "Missing display name",
            "Верни первое непустое после Trim поле: Display, затем Alias. Если контакта или обоих имён нет, верни #id. Не изменяй исходный объект. Примеры: Display=\"  \", Alias=\" Mia \" → Mia, null и id=4 → #4.",
            "Return the first nonblank trimmed field: Display, then Alias. For no contact or no names, return #id. Never mutate the object. Display=\"  \", Alias=\" Mia \" gives Mia; null and id=4 gives #4.",
            "Является ли строка из пробелов null?",
            "Is a whitespace-only string null?",
            ["Да", "Нет", "Только после Trim"], ["Yes", "No", "Only after Trim"],
            "Сравни отсутствие объекта, отсутствие значения и пробелы.",
            "Distinguish a missing object, missing value and whitespace.",
            """
public class Contact
{
    public string? Display { get; set; }
    public string? Alias { get; set; }
}
public static class Solution
{
    public static string Label(Contact? contact, int id)
        => contact!.Display ?? "unknown";
}
""",
            """
public class Contact
{
    public string? Display { get; set; }
    public string? Alias { get; set; }
}
public static class Solution
{
    public static string Label(Contact? contact, int id)
    {
        if (!string.IsNullOrWhiteSpace(contact?.Display)) return contact.Display.Trim();
        if (!string.IsNullOrWhiteSpace(contact?.Alias)) return contact.Alias.Trim();
        return $"#{id}";
    }
}
""",
            [new("alias", "Solution.Label(new Contact{Display=\"  \",Alias=\" Mia \"},2)", "\"Mia\""),
             new("empty", "Solution.Label(null,4)", "\"#4\"")],
            [new("none", "Solution.Label(new Contact(),32)", "\"#32\""),
             new("keep", "new System.Func<string>(()=>{var c=new Contact{Display=\" Ada \",Alias=\"Bob\"};return Solution.Label(c,3)+\":\"+c.Display;})()", "\"Ada: Ada \"")]),
        new("cs-shipping",
            "csharp-04-01-inheritance",
            "Скидка без проверки типа",
            "Discount without a type switch",
            "Исправь полиморфный расчёт: обычная доставка стоит 5 + 2 за килограмм, экспресс добавляет 8. Суммируй тарифы через виртуальный Quote для любого подкласса, без проверки типа. Пример: обычная + экспресс при 2 кг стоят 26. Не меняй имена классов и сигнатуры.",
            "Repair polymorphic pricing. Regular delivery costs 5 plus 2 per kg. Express adds 8. Sum any subclasses via virtual Quote, without type checks. Regular plus express at 2 kg costs 26. Keep class names and signatures.",
            "Какой метод базового класса можно переопределить через override?",
            "Which base method can be overridden?",
            ["static", "virtual", "private"], ["static", "virtual", "private"],
            "Проверь, как вызывается метод через базовую ссылку.",
            "Check dispatch through a base reference.",
            """
public class Rate
{
    public virtual int Quote(int kg) => 5 + 2 * kg;
}
public class Express : Rate
{
    public new int Quote(int kg) => 8;
}
public static class Solution
{
    public static int Total(Rate[] rates, int kg) => rates.Sum(x => x.Quote(kg));
}
""",
            """
public class Rate
{
    public virtual int Quote(int kg) => 5 + 2 * kg;
}
public class Express : Rate
{
    public override int Quote(int kg) => base.Quote(kg) + 8;
}
public static class Solution
{
    public static int Total(Rate[] rates, int kg) => rates.Sum(x => x.Quote(kg));
}
""",
            [new("mix", "Solution.Total([new Rate(),new Express()],2)", "26"),
             new("base", "Solution.Total([new Rate()],0)", "5")],
            [new("override", "typeof(Express).GetMethod(\"Quote\")!.GetBaseDefinition().DeclaringType == typeof(Rate) && ((Rate)new Express()).Quote(5)==23", "true"),
             new("empty", "Solution.Total([],4)", "0")]),
        new("cs-optional",
            "csharp-05-01-exceptions",
            "Не потеряй исключение",
            "Do not swallow the failure",
            "Read вызывает load один раз. Верни число или fallback при FormatException. Остальные исключения передай вызывающему коду без замены. Всегда вызови finish один раз после load, даже при ошибке. Проверки: успешная загрузка 7 и неверный формат.",
            "Read calls load exactly once. Return its number or fallback for FormatException. Propagate every other exception without replacement. Always call finish once after load, even on failure. Preview: a successful 7 and malformed input.",
            "Выполнится ли finally при return из try?",
            "Does finally run when returning from try?",
            ["Нет", "Да", "Только при ошибке"], ["No", "Yes", "Only on errors"],
            "Раздели обработку ожидаемой ошибки и обязательную очистку.",
            "Separate expected recovery from unconditional cleanup.",
            """
public static class Solution
{
    public static int Read(Func<int> load, int fallback, Action finish)
    {
        try { return load(); }
        catch (Exception) { return fallback; }
    }
}
""",
            """
public static class Solution
{
    public static int Read(Func<int> load, int fallback, Action finish)
    {
        try { return load(); }
        catch (FormatException) { return fallback; }
        finally { finish(); }
    }
}
""",
            [new("success", "new Func<string>(()=>{var log=\"\";int n=Solution.Read(()=>{log+=\"L\";return 7;},2,()=>log+=\"F\");return log+n;})()", "\"LF7\""),
             new("parse", "new Func<int[]>(()=>{int n=0;return [Solution.Read(()=>throw new FormatException(),-3,()=>n++),n];})()", "[-3,1]")],
            [new("propagate", "new Func<bool>(()=>{var ex=new InvalidOperationException();int n=0;try{Solution.Read(()=>throw ex,1,()=>n++);}catch(Exception err){return ReferenceEquals(err,ex)&&n==1;}return false;})()", "true")]),
        new("cs-capture",
            "csharp-06-02-captures",
            "Кнопки открывают одну запись",
            "Every button opens the same record",
            "Для каждого ID создай отдельный обработчик. Он должен возвращать именно этот ID на момент регистрации даже после изменения массива. Сохрани порядок и повторяющиеся значения. Пример: [2,5] → два обработчика, которые возвращают 2 и 5.",
            "Create one callback per ID returning its original value at registration even after the array changes. Preserve order and duplicate IDs. Example: [2,5] produces callbacks yielding 2 and 5.",
            "Когда лямбда () => x читает захваченную переменную x?",
            "When does () => x read captured x?",
            ["При создании", "При вызове", "Только при компиляции"], ["At construction", "At invocation", "At compile time"],
            "Раздели переменную между итерациями, не меняя исходные данные.",
            "Use a separate variable per iteration without changing the source.",
            """
public static class Solution
{
    public static Func<int>[] Bind(int[] ids)
    {
        var buttons = new Func<int>[ids.Length];
        for (int i = 0; i < ids.Length; i++)
            buttons[i] = () => ids[i];
        return buttons;
    }
}
""",
            """
public static class Solution
{
    public static Func<int>[] Bind(int[] ids)
        => ids.Select(id => new Func<int>(() => id)).ToArray();
}
""",
            [new("index", "Solution.Bind([2,5]).Select(f=>f()).ToArray()", "[2,5]"),
             new("snapshot", "new Func<int>(()=>{int[] x=[8];var click=Solution.Bind(x)[0];x[0]=0;return click();})()", "8")],
            [new("repeat", "Solution.Bind([4,4,-2]).Reverse().Select(f=>f()).ToArray()", "[-2,4,4]"),
             new("none", "Solution.Bind([]).Length", "0")]),
        new("cs-channel",
            "csharp-07-01-contracts",
            "Резервный канал",
            "Fallback channel",
            "Реализуй отправку через произвольные IChannel. Перебирай в порядке массива, передавай неизменный текст. После первого true остановись и верни true. Если никто не принял сообщение или массив пуст — false. Приёмники из примера можно использовать для пробы. Оставь Probe без изменений.",
            "Dispatch via arbitrary IChannel instances. Keep array order and message text. Stop at the first true and return true. Return false when no channel accepts, including an empty array. Use the sample probes for rehearsal. Keep Probe unchanged.",
            "Какой объект может принять метод с параметром IChannel?",
            "What may be passed as an IChannel?",
            ["Только Probe", "Любая реализация IChannel", "Любой объект"], ["Only Probe", "Any IChannel implementation", "Any object"],
            "Проверь, сколько раз вызывается каждый канал.",
            "Check call counts per channel.",
            """
public interface IChannel { bool TrySend(string message); }
sealed class Probe : IChannel
{
    readonly bool result;
    public string? Last;
    public int Calls;
    public Probe(bool result) => this.result = result;
    public bool TrySend(string message) { Calls++; Last=message; return result; }
}
public static class Solution
{
    public static bool Send(IChannel[] channels, string message)
        => channels[0].TrySend(message);
}
""",
            """
public interface IChannel { bool TrySend(string message); }
sealed class Probe : IChannel
{
    readonly bool result;
    public string? Last;
    public int Calls;
    public Probe(bool result) => this.result = result;
    public bool TrySend(string message) { Calls++; Last=message; return result; }
}
public static class Solution
{
    public static bool Send(IChannel[] channels, string message)
        => channels.Any(c => c.TrySend(message));
}
""",
            [new("fallback", "new Func<object[]>(()=>{Probe a=new Probe(false), b=new Probe(true);bool ok=Solution.Send([a,b],\"ping\");return [ok,a.Calls,b.Calls,a.Last,b.Last];})()", "[true,1,1,\"ping\",\"ping\"]"),
             new("first", "new Func<object[]>(()=>{Probe a=new Probe(true), b=new Probe(true);bool ok=Solution.Send([a,b],\"ok\");return [ok,a.Calls,b.Calls,a.Last,b.Last];})()", "[true,1,0,\"ok\",null]")],
            [new("empty", "Solution.Send([],\"x\")", "false"),
             new("failed", "new Func<object[]>(()=>{Probe a=new Probe(false), b=new Probe(false);bool ok=Solution.Send([a,b],\" abc \");return [ok,a.Calls,b.Calls,a.Last,b.Last];})()", "[false,1,1,\" abc \",\" abc \"]")]),
        new("cs-tags",
            "csharp-10-02-dictionary",
            "Статистика тегов",
            "Tag frequencies",
            "Верни словарь частот тегов. Удали пробелы по краям, отбрасывай пустые строки. Все операции поиска в результате должны игнорировать регистр по OrdinalIgnoreCase. Для [\" A \", \"a\",\"b\"] частоты A=2, B=1. Не меняй входной массив.",
            "Return tag frequencies. Trim whitespace, skip blank tags and support OrdinalIgnoreCase lookups in the result. [\" A \", \"a\",\"b\"] should yield A=2 and B=1. Leave the input unchanged.",
            "Что возвращает TryGetValue для отсутствующего ключа?",
            "What does TryGetValue return for an absent key?",
            ["true", "false", "null"], ["true", "false", "null"],
            "Отдели нормализацию пробелов от сравнения ключей.",
            "Separate trimming from key comparison.",
            """
public static class Solution
{
    public static Dictionary<string,int> Count(string[] tags)
    {
        var result = new Dictionary<string,int>();
        foreach (var tag in tags) result[tag] = 1;
        return result;
    }
}
""",
            """
public static class Solution
{
    public static Dictionary<string,int> Count(string[] tags)
    {
        var counts = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in tags)
        {
            var key = tag.Trim();
            if (key.Length == 0) continue;
            counts.TryGetValue(key, out int seen);
            counts[key] = seen + 1;
        }
        return counts;
    }
}
""",
            [new("case", "Solution.Count([\" A \",\"a\",\"b\"])[\"A\"]", "2"),
             new("blank", "Solution.Count([\" \",\"\",\"  \"]).Count", "0")],
            [new("query", "Solution.Count([\"Ab\",\"AB\",\"ab\",\"ab\"])[\"aB\"]", "4"),
             new("original", "new Func<string>(()=>{string[] t=[\" ab \"];Solution.Count(t);return t[0];})()", "\" ab \"")]),
        new("cs-counter",
            "csharp-14-01-shared-state",
            "Последний пропуск",
            "The last pass",
            "Реализуй потокобезопасный Gate. TryEnter возвращает true только если остался пропуск, потребляя один. Параллельные вызовы не должны выдавать лишних пропусков. Remaining никогда не отрицателен. Экземпляры независимы. Входной запас неотрицательный. Проба: 2 пропуска и 3 желающих; нулевой запас.",
            "Make Gate thread-safe. TryEnter succeeds only with a remaining pass, consuming exactly one. Parallel callers must not overbook. Remaining never goes negative. Instances are independent. Initial counts are nonnegative. Preview: 2 passes for 3 callers and zero passes.",
            "Достаточно ли volatile для атомарности проверки и списания вместе?",
            "Does volatile make a combined check and decrement atomic?",
            ["Да", "Нет", "При двух потоках"], ["Yes", "No", "With two threads"],
            "Проверка и уменьшение должны иметь одну точку принятия решения.",
            "Make checking and consuming a single atomic decision.",
            """
public sealed class Gate(int count)
{
    private int left = count;
    public int Remaining => left;
    public bool TryEnter() => --left >= 0;
}
""",
            """
public sealed class Gate(int count)
{
    private readonly object sync = new();
    private int left = count;
    public int Remaining { get { lock (sync) return left; } }
    public bool TryEnter()
    {
        lock (sync)
        {
            if (left == 0) return false;
            left--;
            return true;
        }
    }
}
""",
            [new("last", "new Func<int[]>(()=>{var g=new Gate(2);return [g.TryEnter()?1:0,g.TryEnter()?1:0,g.TryEnter()?1:0,g.Remaining];})()", "[1,1,0,0]"),
             new("empty", "new Func<bool>(()=>{var g=new Gate(0);return !g.TryEnter()&&g.Remaining==0;})()", "true")],
            [new("race", "new Func<int[]>(()=>{var g=new Gate(1500);int n=0;Parallel.For(0,8000,new ParallelOptions{MaxDegreeOfParallelism=4},i=>{if(g.TryEnter()) Interlocked.Increment(ref n);});return [n,g.Remaining];})()", "[1500,0]"),
             new("instance", "new Func<int[]>(()=>{var a=new Gate(4);var b=new Gate(2);b.TryEnter();return [a.Remaining,b.Remaining];})()", "[4,1]")]),
        new("cs-feed",
            "csharp-17-02-execution",
            "Снимок очереди",
            "Queue snapshot",
            "Построй снимок первых трёх различных положительных чисел в порядке поступления. Верни IEnumerable<int>, но прочитай источник при вызове Snapshot и ровно один раз. Не читай элементы после третьего уникального числа. Если значений меньше, верни доступные. Пример: [0,4,4,1,7,9] → [4,1,7].",
            "Build a snapshot of the first three distinct positive integers in arrival order. Return IEnumerable<int>, but read the source once during Snapshot. Do not fetch past the third distinct number. Return fewer when necessary. Example: [0,4,4,1,7,9] → [4,1,7].",
            "Какой метод материализует результат немедленно?",
            "Which method materializes the result immediately?",
            ["Where", "ToArray", "Select"], ["Where", "ToArray", "Select"],
            "Сначала отфильтруй и убери повторы, затем ограничь результат.",
            "Filter and deduplicate before limiting the result.",
            """
public static class Solution
{
    public static IEnumerable<int> Snapshot(IEnumerable<int> source)
        => source.Take(3);
}
""",
            """
public static class Solution
{
    public static IEnumerable<int> Snapshot(IEnumerable<int> source)
        => source.Where(n => n > 0).Distinct().Take(3).ToArray();
}
""",
            [new("order", "Solution.Snapshot([0,4,4,1,7,9]).ToArray()", "[4,1,7]"),
             new("few", "Solution.Snapshot([-1,0,9,9]).ToArray()", "[9]")],
            [new("eager", "new Func<int[]>(()=>{int[] x=[5,4,1];var y=Solution.Snapshot(x);x[1]=7;return y.ToArray();})()", "[5,4,1]"),
             new("once", "new Func<int[]>(()=>{int count=0;var y=Solution.Snapshot(Enumerable.Range(1,8).Select(i=>{count++;return i;}));int before=count;return [before,y.Count(),y.Count(),count];})()", "[3,3,3,3]")]),
        new("cs-resource",
            "csharp-21-01-disposal",
            "Кто закроет поток?",
            "Who owns the stream?",
            "Read открывает Stream через open один раз, читает первый байт (−1 при EOF) и всегда освобождает полученный поток ровно один раз. Не скрывай ошибки открытия и чтения. Проба: байт 42 и пустой поток. Вспомогательный Probe оставь без изменений.",
            "Read acquires a Stream by calling open once, reads one byte (−1 at EOF) and always disposes the acquired stream exactly once. Propagate open and read failures. Preview: byte 42 and an empty stream. Keep the Probe helper unchanged.",
            "При исключении из тела using вызывается Dispose?",
            "Does using dispose after the body throws?",
            ["Нет", "Да", "Только при EOF"], ["No", "Yes", "Only at EOF"],
            "Учитывай ранний return и исключение при чтении.",
            "Account for early return and read exceptions.",
            """
public sealed class Probe(byte[] data, bool fail = false) : MemoryStream(data)
{
    public int Closed { get; private set; }
    public override int ReadByte() => fail ? throw new IOException() : base.ReadByte();
    protected override void Dispose(bool disposing)
    {
        if (disposing) Closed++;
        base.Dispose(disposing);
    }
}
public static class Solution
{
    public static int Read(Func<Stream> open)
    {
        var stream = open();
        return stream.ReadByte();
    }
}
""",
            """
public sealed class Probe(byte[] data, bool fail = false) : MemoryStream(data)
{
    public int Closed { get; private set; }
    public override int ReadByte() => fail ? throw new IOException() : base.ReadByte();
    protected override void Dispose(bool disposing)
    {
        if (disposing) Closed++;
        base.Dispose(disposing);
    }
}
public static class Solution
{
    public static int Read(Func<Stream> open)
    {
        using var stream = open();
        return stream.ReadByte();
    }
}
""",
            [new("one", "new Func<int[]>(()=>{var s=new Probe([42,12]);int n=0;return [Solution.Read(()=>{n++;return s;}),s.Closed,n];})()", "[42,1,1]"),
             new("eof", "new Func<int[]>(()=>{var s=new Probe([]);return [Solution.Read(()=>s),s.Closed];})()", "[-1,1]")],
            [new("io", "new Func<bool>(()=>{var s=new Probe([1],true);try{Solution.Read(()=>s);}catch(IOException){return s.Closed==1;}return false;})()", "true"),
             new("open", "new Func<bool>(()=>{int n=0;try{Solution.Read(()=>{n++;throw new IOException();});}catch(IOException){return n==1;}return false;})()", "true")]),
        new("cs-record",
            "csharp-language-additions-records",
            "Черновик без общей коллекции",
            "A draft without a shared list",
            "Сделай копию карточки для редактирования. Вариант должен сохранить ID, заменить заголовок и добавить тег в конец списка, сохранив прежние теги и их порядок. Не меняй оригинал. После возврата изменение любого списка не должно затрагивать другой. Проверки: один старый тег и два независимых снимка.",
            "Create an editable card copy. Keep the ID, replace the title and append a tag while preserving existing tags in order. Never mutate the original. Later changes to either list must not affect the other. Preview: a prior tag and independent snapshots.",
            "Клонирует ли with автоматически вложенный List<string>?",
            "Does with automatically clone a nested List<string>?",
            ["Да", "Нет", "Только когда пуст"], ["Yes", "No", "Only when empty"],
            "Копирование записи и её вложенного списка — разные операции.",
            "Copying a record and its list are separate operations.",
            """
public record Card(int Id, string Title, List<string> Tags);
public static class Solution
{
    public static Card Draft(Card original, string title, string tag)
    {
        var next = original with { Title = title };
        next.Tags.Add(tag);
        return next;
    }
}
""",
            """
public record Card(int Id, string Title, List<string> Tags);
public static class Solution
{
    public static Card Draft(Card original, string title, string tag)
        => original with { Title = title, Tags = [..original.Tags, tag] };
}
""",
            [new("source", "new Func<string[]>(()=>{var c=new Card(7,\"v1\",[\"api\"]);var d=Solution.Draft(c,\"v2\",\"db\");return [c.Title,string.Join(\",\",c.Tags),d.Title,string.Join(\",\",d.Tags)];})()", "[\"v1\",\"api\",\"v2\",\"api,db\"]"),
             new("copy", "new Func<bool>(()=>{var c=new Card(2,\"A\",[]);var d=Solution.Draft(c,\"B\",\"x\");d.Tags.Clear();c.Tags.Add(\"a\");return d.Tags.Count==0&&d.Id==2;})()", "true")],
            [new("order", "Solution.Draft(new Card(9,\"A\",[\"b\",\"a\"]),\"B\",\"b\").Tags.ToArray()", "[\"b\",\"a\",\"b\"]")]),
    ];
    public static ChapterProgram? Find(string id) => All.FirstOrDefault(x => x.Revision == id);
}
