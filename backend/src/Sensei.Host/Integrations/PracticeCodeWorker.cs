using Microsoft.EntityFrameworkCore;
using Sensei.BuildingBlocks.Persistence;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Integrations;

public sealed class PracticeCodeWorker(IServiceScopeFactory scopes, PracticeCodeExecutor executor, ILogger<PracticeCodeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!executor.Enabled) return;
        // Restarted work never silently completes a different draft.
        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<SenseiDbContext>();
                await db.Set<PracticeCodeJob>().Where(x => x.State == "Running" && x.CreatedAt < DateTimeOffset.UtcNow.AddMinutes(-2))
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, "Interrupted").SetProperty(x => x.Output, "execution_interrupted"), stoppingToken);
                var job = await db.Set<PracticeCodeJob>().AsNoTracking().Where(x => x.State == "Queued").OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(stoppingToken);
                if (job == null) { await Task.Delay(500, stoppingToken); continue; }
                if (await db.Set<PracticeCodeJob>().Where(x => x.Id == job.Id && x.State == "Queued").ExecuteUpdateAsync(s => s.SetProperty(x => x.State, "Running"), stoppingToken) != 1) continue;
                var run = await db.Set<PracticeRun>().AsNoTracking().SingleAsync(x => x.Id == job.RunId, stoppingToken);
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                var definition = System.Text.Json.JsonSerializer.Deserialize<Sensei.Modules.Learning.Application.PracticeDefinition>(run.DefinitionJson, PracticePolicy.Json);
                var step = definition?.Steps.ElementAtOrDefault(job.Step);
                if (step is null || definition!.Hash != run.DefinitionHash) throw new InvalidOperationException("scenario_revision_unavailable");
                var transfer = step.Phase == "transfer" && job.TestVersion != PracticeRuntime.PreviewVersion;
                var isolatedStages = definition.Revision == "di-3" && step.Id == "transfer-isolated-stages";
                var execution = executor.Execute(job.Source, transfer, run.Variant, cancellation.Token, isolatedStages, definition.Revision == "orders-1" && step.Id == "orders-query", definition.Revision == "cancel-1" && step.Id == "slot-ownership", definition.Revision == step.Id ? Sensei.Modules.Learning.Application.ChapterPrograms.Find(step.Id) : null);
                while (!execution.IsCompleted)
                {
                    await Task.WhenAny(execution, Task.Delay(300, stoppingToken));
                    if (!await db.Set<PracticeCodeJob>().AnyAsync(x => x.Id == job.Id && x.State == "Running", stoppingToken)) cancellation.Cancel();
                }
                var result = await execution;
                await scope.ServiceProvider.GetRequiredService<TransactionRunner>().RunAsync(async () =>
                {
                    var updated = await db.Set<PracticeCodeJob>().Where(x => x.Id == job.Id && x.State == "Running").ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.State, result.Passed == null ? "Failed" : "Completed").SetProperty(x => x.Passed, result.Passed)
                        .SetProperty(x => x.Output, result.Output).SetProperty(x => x.FinishedAt, DateTimeOffset.UtcNow), stoppingToken);
                    if (updated == 1 && result.Passed != null && transfer)
                    {
                        var runtime = scope.ServiceProvider.GetRequiredService<PracticeRuntime>();
                        var current = await runtime.Find(job.OwnerId, job.RunId, stoppingToken);
                        await runtime.Command(job.OwnerId, job.RunId, current.Version, new(job.Id, "submit"), stoppingToken);
                    }
                    return true;
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("Practice worker could not process a job: {Type}", ex.GetType().Name); await Task.Delay(2000, stoppingToken); }
        }
    }
}
