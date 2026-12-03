# Dependency injection and per-unit scopes

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-dependency-lifetimes` · revision 1 · en · Intermediate

## Dependency injection and per-unit scopes

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Choose transient, scoped and singleton ownership deliberately.
- Avoid capturing a scoped service in a singleton.
- Give independent background units explicit scopes.

Dependency injection constructs a service graph and controls the lifetime of container-owned objects. Transient creates a new instance for each resolution; scoped reuses an instance within a scope; singleton reuses one container-wide instance. These are reuse boundaries. They do not make an object thread-safe or automatically define a database transaction.

A web request commonly supplies a scope, but a background worker does not get one per loop iteration automatically. A singleton worker should create a scope for one independently completed unit, resolve its scoped collaborator there, await the operation and then dispose the scope. Moving scope creation outside the loop changes the reuse boundary. Scope validation helps expose a captive scoped dependency.

A DbContext should not be used for overlapping operations. Sharing a scope in parallel does not fix that. Use sequential awaits or separate context instances for genuinely independent work. Choosing per-unit scopes also does not establish durable queues, idempotent effects or retry correctness; those belong to separate mechanisms in later modules.

## Work through an example

```csharp
await using var scope = scopeFactory.CreateAsyncScope();
var handler = scope.ServiceProvider.GetRequiredService<JobHandler>();
await handler.RunAsync(ct);
// The scope ends after the awaited unit completes.
```

## Try it beyond the quiz

Instrument a scoped handler with an instance ID. Resolve it twice in one scope and then in a second scope. Add two worker iterations and demonstrate exactly where instance reuse changes.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Dependency injection service lifetimes](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes)

- [Scoped services in a BackgroundService](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service)

- [DbContext lifetime and threading](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/#avoiding-dbcontext-threading-issues)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A worker creates one scope outside its infinite loop. Explain the resulting scoped-service reuse and a safe per-job alternative.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The long-lived scope reuses its scoped instances across iterations. Create one owned scope per independent unit, resolve inside it, await the work, then dispose. Parallel units need independent context instances.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: lifetimes, workers, context.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

A service is registered once as scoped. Resolve it twice from the same ordinary scope, without custom factories. How many instances represent those two resolutions?

- `c3`: One global instance shared with every other scope.
- `c1`: One shared instance in that scope.
- `c2`: Two instances because every method call creates a scope.

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: One shared instance in that scope.

Feedback: Scoped reuse is per scope, not per method call or container-wide.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: lifetimes, workers, context.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c4`: A scope guarantees exactly-once business effects.
- `c1`: A singleton worker can inject a scope factory and create per-unit scopes.
- `c2`: The scope must remain alive until its awaited work has finished.
- `c3`: AddScoped makes DbContext safe for parallel calls.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A singleton worker can inject a scope factory and create per-unit scopes. | The scope must remain alive until its awaited work has finished.

Feedback: Lifetime ownership does not establish thread safety or delivery guarantees.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: lifetimes, workers, context.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

For one worker unit, order its owned scope lifecycle.

- `c1`: Create an asynchronous scope.
- `c3`: Await the job handler's operation.
- `c2`: Resolve the scoped job handler from that scope.
- `c4`: Dispose the scope.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Create an asynchronous scope. → Resolve the scoped job handler from that scope. → Await the job handler's operation. → Dispose the scope.

Feedback: The handler must be resolved from its owner scope and finish using its dependencies before disposal.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: lifetimes, workers, context.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match the registration to its normal reuse boundary.

- `c3`: Singleton
- `c2`: Scoped
- `c1`: Transient
- `r3`: One instance for the container lifetime.
- `r2`: One instance within a given scope.
- `r1`: A new instance for each resolution.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Transient: A new instance for each resolution. | Scoped: One instance within a given scope. | Singleton: One instance for the container lifetime.

Feedback: Choose the boundary according to ownership and dependency requirements.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: lifetimes, workers, context.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The worker is a singleton and Handler is registered scoped. Identify the lifetime defect.

```csharp
sealed class Worker(Handler handler) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken ct)
        => handler.RunAsync(ct);
}
```

- `c1`: The singleton captures a scoped handler instead of resolving it inside an owned scope.
- `c3`: CancellationToken makes the handler transient.
- `c2`: Every BackgroundService constructor automatically creates a job scope.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The singleton captures a scoped handler instead of resolving it inside an owned scope.

Feedback: Inject a scope factory and resolve the scoped handler inside a deliberate unit-of-work scope.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: lifetimes, workers, context.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `lifetimes`: [Dependency injection service lifetimes](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes); .NET 10 / C# 14 learning target; checked 2026-11-16. Scoped registrations are reused within a scope, while singletons live at container scope.
- `workers`: [Scoped services in a BackgroundService](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service); .NET 10 / C# 14 learning target; checked 2026-11-16. A background worker creates an explicit scope for scoped collaborators.
- `context`: [DbContext lifetime and threading](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/#avoiding-dbcontext-threading-issues); .NET 10 / C# 14 learning target; checked 2026-11-16. DbContext does not support concurrent operations on the same instance.
