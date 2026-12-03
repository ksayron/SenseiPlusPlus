# First learning pack: review copy

Status: **Draft — awaiting a named human reviewer.** No human approval is claimed. This review copy is generated from the bundled JSON; changes require a new pack revision after installation.

Pack key: `dotnet-background-scopes`; revision: 1; content locale: `en`. Target: .NET 10 / EF Core 10. Authoring assistance: Codex. Technical sources checked on 5 November 2026; source checks and automated tests are not human rubric approval.

Pack version ID: `5555adf8-75f9-0b36-dab4-2a4e8e372bf0`.
Normalized content SHA-256: `A75D70A587C3D589ABED38868258EEBC26ED514052AA3A9523757CE1EACD57F6`.

## Learning scope

Choose and explain safe scope boundaries for .NET background work, including reuse and parallel DbContext operations.

Five exercises share four families. The two prediction variants deliberately share one family, so a session does not count both as independent breadth. The explanation uses saved notes and explicit self-review; it is not automatically graded. This pack makes no promise of scheduling, offline execution, live AI feedback, or a complete .NET curriculum.

## Lesson

### Scoped dependencies in background workers

This short pack targets .NET 10 and EF Core 10. You will explain a worker's lifetime boundary, put scope operations in order, and inspect a changed scenario. Objective questions check only their stated conditions. The explanation task uses your own self-review; it does not grade your prose.

### The boundary you need to choose

A service registered with AddHostedService is a singleton. AddScoped does not create a scope for each loop iteration or method call. Resolving the same scoped registration twice inside one scope normally gives the same instance. A hosted worker has no incoming HTTP request to supply a request scope.

Choose a scope around one independently completed unit of work. Resolve the job handler from that scope, await its operation, then dispose the scope. Inject IServiceScopeFactory into the worker instead of capturing the scoped handler in the worker constructor. With scope validation enabled, resolving a scoped dependency from the root or capturing it in a singleton is rejected.

### One unit, one owned scope

```csharp
static async Task RunOneAsync(
    IServiceScopeFactory scopes, CancellationToken ct)
{
    await using var scope = scopes.CreateAsyncScope();
    var job = scope.ServiceProvider
        .GetRequiredService<IUnitOfWorkJob>();
    await job.RunAsync(ct);
}
```

This helper is called once per unit from the worker; IUnitOfWorkJob is a scoped application service. The scope stays alive until the awaited operation finishes. The container disposes its owned services when the scope ends. Async scope disposal also supports dependencies that need asynchronous cleanup.

### When conditions change

Moving scope creation outside a long-running loop reuses that scope's dependencies across iterations. That may be deliberate, but AddScoped alone no longer gives a fresh unit for each iteration. Creating a scope also does not make its objects thread-safe. In particular, do not run overlapping EF Core operations on one DbContext: await them sequentially, or use distinct context instances for genuinely independent parallel work.

This lifetime pattern does not promise retries, transactional isolation, idempotency, or exactly-once effects. Those need their own design. First check which object owns the scope and which awaited operation marks the end of the unit.

### Sources and content review

The links below were checked on 5 November 2026. These are original learning summaries, not copies of the linked articles. Publication requires a recorded review of this exact lesson, all questions, hints, and rubric criteria.

- [Scoped services in a BackgroundService](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service)
- [Dependency injection service lifetimes](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes)
- [Dependency injection disposal guidance](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/guidelines)
- [EF Core DbContext lifetime and threading](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/#avoiding-dbcontext-threading-issues)
- [Background tasks with hosted services](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0)

## Questions, feedback and review rubrics

### 1. Explain the worker boundary

Key: `explain-scope`; family: `explain-ownership`; format: Flashcard; estimate: 120 seconds.

A singleton worker handles queued jobs through a scoped IUnitOfWorkJob. Explain who should create the scope, where the handler comes from, and when cleanup can safely happen. Write your reasoning before revealing the checklist.

This is an explanation and self-review task. Your note is saved without automatic technical grading.

Authored hint: Track the owner of the scope separately from the lifetime of the worker.

Expected review: learner chooses Again / Partly / Recalled after reveal; no objective score.

Feedback: Your rating records your own review, not an objective assessment of the explanation.

Reference/checklist shown after answering or reveal: Self-check: the worker uses a scope factory; it creates a scope for the chosen unit, resolves the scoped handler inside it, awaits completion, and disposes the scope afterward. The worker must not retain that handler for later units. Explain why a request scope is absent. Neither scope creation nor disposal supplies retry safety.

Rubric criteria:

- `worker-lifetime`: Identify the hosted worker as a singleton with no automatic per-job request scope. Sources: [worker-scopes](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service), [hosted-services](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0).
- `owned-unit`: Resolve the handler inside an explicit scope whose boundary matches one completed unit. Sources: [service-lifetimes](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes), [worker-scopes](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service).
- `await-before-cleanup`: Await work before disposing the scope; do not manually dispose container-owned dependencies. Sources: [scope-disposal](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/guidelines).

Accepted alternatives:

- A synchronous scope can be suitable when all scoped dependencies support synchronous disposal; async-only cleanup needs an async scope.

Misconceptions to avoid:

- AddScoped automatically creates a new instance on every method call.
- Starting a task and immediately disposing its scope safely waits for that task.

### 2. Find the captive dependency

Key: `constructor-capture`; family: `scope-reuse`; format: Prediction; estimate: 60 seconds.

The host registers Worker with AddHostedService and IUnitOfWorkJob with AddScoped. Worker takes IUnitOfWorkJob in its constructor. Scope validation is enabled. What does this configuration imply?

Choices:

- `reject`: Scope validation rejects the singleton capturing the scoped dependency.
- `per-call`: The container automatically supplies a fresh scoped job on every worker method call.
- `request`: The worker gets the next HTTP request's scope.

Authored hint: Compare the lifetime of the consumer with the lifetime of its constructor dependency.

Accepted objective answer: reject.

Feedback: The worker is a singleton. Injecting the scoped job directly captures a dependency with an incompatible lifetime.

Reference/checklist shown after answering or reveal: Inject a scope factory into the worker and resolve the scoped job inside a deliberately owned scope.

Rubric criteria:

- `captive-dependency`: Recognize the singleton-to-scoped capture and reject an implicit per-call scope. Sources: [service-lifetimes](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes), [scope-disposal](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/guidelines).

Accepted alternatives:

- An explicit scope factory can move resolution to the appropriate unit boundary.

Misconceptions to avoid:

- Disabling validation fixes the underlying lifetime mismatch.

### 3. Changed scenario: one scope around the loop

Key: `scope-outside-loop`; family: `scope-reuse`; format: Prediction; estimate: 75 seconds.

Worker now injects IServiceScopeFactory. It creates one scope before a loop and resolves IUnitOfWorkJob from that same scope during every iteration. IUnitOfWorkJob is AddScoped, and the scope stays open. What is normally reused?

Choices:

- `same`: The same scoped job instance is reused across those iterations.
- `new`: Every resolution creates a new scoped job instance.
- `global`: Every other worker scope shares that same scoped job instance.

Authored hint: Count created scopes, not the number of calls to GetRequiredService.

Accepted objective answer: same.

Feedback: A scoped registration is reused within its scope; loop iterations do not create scopes.

Reference/checklist shown after answering or reveal: If each iteration is meant to be a fresh unit of work, move scope creation and disposal inside that boundary. Reuse across a larger scope must be intentional.

Rubric criteria:

- `same-scope`: Tie reuse to the explicit scope, not iteration count. Sources: [service-lifetimes](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes).
- `changed-boundary`: Explain that moving scope creation changes the unit lifetime. Sources: [worker-scopes](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service).

Accepted alternatives:

- A deliberately larger unit may intentionally retain one scope, provided concurrency and resource lifetime are suitable.

Misconceptions to avoid:

- A loop automatically resets scoped services.

### 4. Order one unit's lifetime

Key: `scope-order`; family: `scope-order`; format: Ordering; estimate: 60 seconds.

A job uses scoped services with asynchronous cleanup. Put this unit's actions in the order that keeps dependencies alive until work completes.

Choices:

- `create`: Create an async scope.
- `resolve`: Resolve the job handler from that scope.
- `await`: Await the handler's operation.
- `dispose`: Dispose the async scope.

Authored hint: Which step makes the handler available, and which step ends its dependencies' lifetime?

Accepted objective answer: create → resolve → await → dispose.

Feedback: Resolution needs an existing scope. Cleanup belongs after awaited work has finished.

Reference/checklist shown after answering or reveal: Create → resolve → await work → dispose scope. In the example, await using provides the final step even if the operation throws.

Rubric criteria:

- `ownership-order`: Keep resolution and awaited execution inside the owning scope. Sources: [scope-disposal](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/guidelines), [worker-scopes](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service).

Accepted alternatives:

- An equivalent try/finally arrangement can preserve the same lifetime and async cleanup.

Misconceptions to avoid:

- Returning an unfinished Task from inside a disposed scope preserves that scope's lifetime.

### 5. Inspect parallel database work

Key: `parallel-context`; family: `parallel-context`; format: BugSpotting; estimate: 120 seconds.

A scoped JobDbContext is shared by two independent operations started concurrently. Select the unsafe decision. Parallelism is optional; a valid repair may serialize the operations.

```csharp
await using var scope = scopes.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<JobDbContext>();
await Task.WhenAll(SaveFirstAsync(db, ct), SaveSecondAsync(db, ct));
```

Choices:

- `shared`: The two operations overlap on one DbContext instance.
- `async-scope`: The scope is disposed asynchronously after the awaited work.
- `token`: Both operations receive a cancellation token.

Authored hint: Separate lifetime safety from thread safety.

Accepted objective answer: shared.

Feedback: A scope controls lifetime; it does not make its DbContext safe for overlapping operations.

Reference/checklist shown after answering or reveal: Await the operations sequentially on the context, or give independent parallel units separate contexts and appropriate lifetime ownership. Separate contexts do not automatically create a shared transaction.

Rubric criteria:

- `no-overlap`: Identify overlapping use of the same DbContext as unsafe. Sources: [dbcontext-concurrency](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/#avoiding-dbcontext-threading-issues).
- `valid-repair`: Accept sequential awaits or independent contexts with correct ownership; avoid invented transaction guarantees. Sources: [dbcontext-concurrency](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/#avoiding-dbcontext-threading-issues), [scope-disposal](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/guidelines).

Accepted alternatives:

- Sequential awaits on the same context when parallel execution is unnecessary.
- Separate context instances per independent parallel unit, retained until each operation completes.

Misconceptions to avoid:

- Any object resolved from a scope becomes thread-safe.
- Adding Task.Run makes shared DbContext operations safe.

## Reference versions

- **worker-scopes** — [Scoped services in a BackgroundService](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service). Section: Use scoped services within a BackgroundService. Source target: .NET 10 learning target; Microsoft Learn checked 2026-11-05. Checked: 2026-11-05. Original summary: AddHostedService registers a singleton. A worker needs an explicit scope to resolve scoped collaborators.
- **service-lifetimes** — [Dependency injection service lifetimes](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes). Section: Scoped; Singleton. Source target: .NET 10 learning target; Microsoft Learn checked 2026-11-05. Checked: 2026-11-05. Original summary: A scoped registration is reused within one scope. A singleton must not capture a scoped service as a constructor dependency.
- **scope-disposal** — [Dependency injection disposal guidance](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/guidelines). Section: Disposal of services; Captive dependency. Source target: .NET 10 learning target; Microsoft Learn checked 2026-11-05. Checked: 2026-11-05. Original summary: The container owns services it creates. Dispose the owning scope after work finishes rather than manually disposing individual resolved dependencies.
- **dbcontext-concurrency** — [EF Core DbContext lifetime and threading](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/#avoiding-dbcontext-threading-issues). Section: The DbContext lifetime; Avoiding DbContext threading issues. Source target: EF Core 10 learning target; Microsoft Learn checked 2026-11-05. Checked: 2026-11-05. Original summary: A DbContext is a unit-of-work object and is not safe for concurrent operations. Await each operation or give independent parallel operations separate context instances.
- **hosted-services** — [Background tasks with hosted services](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0). Section: Consuming a scoped service in a background task. Source target: ASP.NET Core 10. Checked: 2026-11-05. Original summary: A hosted service has no automatically created request scope. Scope creation and the lifetime of delegated work must be explicit.

## Reviewer decision

Review the lesson, code, correct answers, accepted alternatives, and each cited criterion. State any corrections first. Approval must name the reviewer and the exact digest printed by the `validate`/`inspect` command. The maintainer then records review notes and publishes that digest. An updated source, wording, answer or rubric requires a new revision and review; a prior approval is not reused.
