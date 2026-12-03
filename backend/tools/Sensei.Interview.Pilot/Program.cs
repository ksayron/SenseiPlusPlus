using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Sensei.Modules.Interviews.Domain;
using Sensei.Modules.Interviews.Application;
using Sensei.Modules.Interviews.Infrastructure;

var full = args.Contains("--full", StringComparer.Ordinal);
var outputIndex = Array.IndexOf(args, "--output");
var output = outputIndex >= 0 && outputIndex + 1 < args.Length ? args[outputIndex + 1] : ".local/interviews/probe.json";
var wavIndex = Array.IndexOf(args, "--wav-directory");
var recordings = wavIndex >= 0 && wavIndex + 1 < args.Length ? args[wavIndex + 1] : null;
using var runtime = new LocalInterviewRuntime(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Interviews:Profile"] = Environment.GetEnvironmentVariable("Interviews__Profile") ?? "cpu" }).Build());
var availability = await runtime.CheckAsync(default);
if (!availability.LanguageModel || !availability.Transcription || !availability.Speech) { Console.Error.WriteLine("Start scripts/Start-InterviewRuntime.ps1 before measuring. No downloads are performed."); return 1; }
var samples = new List<object>(); var latencies = new List<double>(); var failed = 0;
foreach (var language in new[] { "en", "ru" })
{
    var topics = full ? new[] { "async", "collections", "dependency injection", "sql", "http", "testing" } : ["async"];
    var questions = new List<InterviewQuestion>();
    foreach (var topic in topics)
    {
        var session = InterviewSession.Create(Guid.NewGuid(), InterviewMode.Voice, InterviewTarget.Topics, topic, "junior", language, DateTimeOffset.UtcNow);
        InterviewCatalog.Populate(session); questions.AddRange(session.Questions);
    }
    var count = full ? 20 : 1;
    for (var i = 0; i < count; i++)
    {
        var q = questions[i % questions.Count]; var sampleId = $"{language}-{i + 1:00}";
        var partial = i >= 10;
        var answer = partial ? language == "ru" ? "Я думаю, это зависит от ситуации, но пока не могу объяснить механизм." : "I think it depends on the situation, but I cannot explain the mechanism yet." : Answer(q, language);
        if (!partial && i >= 8) answer += language == "ru" ? " Я бы проверил это на небольшом примере." : "I would verify this with a small example.";
        var watch = new Stopwatch(); var stage = "prepare-speech";
        try
        {
            byte[] wav;
            if (recordings is not null) wav = await File.ReadAllBytesAsync(Path.Combine(recordings, sampleId + ".wav"));
            else wav = Resample((await runtime.SynthesizeAsync(answer, language, default)).Bytes);
            stage = "transcription";
            watch.Start(); var recognized = await runtime.TranscribeAsync(wav, language, default); var recognitionSeconds = watch.Elapsed.TotalSeconds;
            var probe = InterviewQuestion.Create(Guid.NewGuid(), 0, q.Topic, q.Prompt, q.Rubric, q.Explanation); probe.Draft(recognized);
            stage = "assessment";
            var assessment = await runtime.AssessAsync(language, "junior", probe, default); var hintSeconds = watch.Elapsed.TotalSeconds;
            stage = "reply-speech";
            _ = await runtime.SynthesizeAsync(string.IsNullOrWhiteSpace(assessment.Followup) ? q.Prompt : assessment.Followup, language, default); watch.Stop();
            latencies.Add(hintSeconds);
            samples.Add(new { id = sampleId, language, source = recordings is null ? "synthetic-piper-voice" : "provided-recording", q.Topic, question = q.Prompt, reference = answer, recognized, assessment, recognitionSeconds, hintSeconds, voiceReplySeconds = watch.Elapsed.TotalSeconds, requiresManualSemanticReview = true });
            Console.WriteLine($"{sampleId}: score={assessment.Score?.ToString() ?? "unassessed"}, recognition={recognitionSeconds:F2}s, hint={hintSeconds:F2}s, voice={watch.Elapsed.TotalSeconds:F2}s");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { failed++; samples.Add(new { id = sampleId, language, stage, error = error.GetType().Name }); Console.WriteLine($"{sampleId}: {stage}: {error.GetType().Name}"); }
    }
}
var sorted = latencies.Order().ToArray(); var p95 = sorted.Length > 0 ? sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1] : (double?)null;
var report = new
{
    createdAt = DateTimeOffset.UtcNow, availability.Profile, full, failed, samples,
    componentHintP95Seconds = p95,
    scope = "Local component probe. Browser VAD, application polling, persistence, microphone behavior and human speech quality require separate application acceptance.",
    syntheticSpeech = recordings is null,
    acceptanceComplete = false,
    nextValidation = "Manually inspect transcripts and rubric judgments, then measure the complete application with representative human English/Russian speech. Synthetic speech is not human-quality acceptance."
};
var path = Path.GetFullPath(output); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
await File.WriteAllTextAsync(path, JsonSerializer.Serialize(report, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
Console.WriteLine($"Saved component results to {path}. Full application acceptance is still required.");
return failed > 0 ? 1 : 0;

static string Answer(InterviewQuestion q, string language)
{
    var ru = language == "ru";
    if (q.Topic == "async" && (q.Prompt.Contains("cancel", StringComparison.OrdinalIgnoreCase) || q.Prompt.Contains("отмен", StringComparison.OrdinalIgnoreCase)))
        return ru ? "Нужно передать CancellationToken в операцию. Отмена кооперативная; поздний результат не должен перезаписать новое состояние." : "Pass CancellationToken into the operation. Cancellation is cooperative, and a late result must not overwrite newer state.";
    return q.Topic switch
    {
        "async" => ru ? "Await не блокирует поток при ожидании ввода-вывода. Task позволяет дождаться завершения и обработать исключения." : "Await waits for I O without blocking the thread. Return Task so callers can await completion and handle exceptions.",
        "collections" => ru ? "Dictionary использует хеширование для поиска по уникальному ключу, обычно за константное время. Он требует больше памяти, чем List." : "Dictionary uses hashing for unique key lookups, usually in constant time. It needs extra memory compared with a List.",
        "dependency-injection" => ru ? "Transient создаётся при разрешении, scoped на область запроса, singleton на контейнер. Singleton не должен захватывать scoped DbContext." : "Transient is created per resolution, scoped per request, singleton per container. A singleton must not capture a scoped DbContext.",
        "sql" when q.Prompt.Contains("seat") || q.Prompt.Contains("место") => ru ? "Проверку наличия места и обновление нужно выполнить атомарно в БД. Обычная транзакция сама по себе не устраняет гонку." : "Check and update seat availability atomically in the database. A transaction alone does not eliminate the read then write race.",
        "sql" => ru ? "Рассмотрю составной индекс по клиенту и дате, проверю EXPLAIN ANALYZE. Индексы занимают место и замедляют запись." : "Consider a composite customer and date index and check EXPLAIN ANALYZE. Indexes cost storage and make writes more expensive.",
        "http" => ru ? "Ключ идемпотентности связан с владельцем и запросом. Изменение и результат сохраняются атомарно; повтор возвращает сохранённый результат." : "Bind an idempotency key to the owner and request. Save changes and the receipt atomically; replays return the saved result.",
        _ => ru ? "Модульные тесты проверяют правила, интеграционные — реальные ограничения БД. Также проверю отмену, тайм-ауты и повторные запросы." : "Unit tests check domain rules; integration tests check real database constraints. Also test cancellation, timeouts, and duplicate requests."
    };
}
static byte[] Resample(byte[] input)
{
    if (input.Length < 44 || !input.AsSpan(0, 4).SequenceEqual("RIFF"u8)) throw new InvalidDataException("Expected PCM WAV.");
    var rate = BinaryPrimitives.ReadInt32LittleEndian(input.AsSpan(24)); var channels = BinaryPrimitives.ReadInt16LittleEndian(input.AsSpan(22));
    if (channels != 1 || BinaryPrimitives.ReadInt16LittleEndian(input.AsSpan(34)) != 16 || !input.AsSpan(36, 4).SequenceEqual("data"u8)) throw new InvalidDataException("Expected canonical mono 16-bit WAV.");
    var samples = (input.Length - 44) / 2; var count = Math.Min(16 * 16000, (int)((long)samples * 16000 / rate)); var result = new byte[44 + count * 2];
    "RIFF"u8.CopyTo(result); BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), result.Length - 8); "WAVEfmt "u8.CopyTo(result.AsSpan(8)); BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(16), 16); BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(20), 1); BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(22), 1); BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(24), 16000); BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(28), 32000); BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(32), 2); BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(34), 16); "data"u8.CopyTo(result.AsSpan(36)); BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(40), result.Length - 44);
    for (var i = 0; i < count; i++) { var source = Math.Min(samples - 1, (int)((long)i * rate / 16000)); BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(44 + i * 2), BinaryPrimitives.ReadInt16LittleEndian(input.AsSpan(44 + source * 2))); }
    return result;
}
