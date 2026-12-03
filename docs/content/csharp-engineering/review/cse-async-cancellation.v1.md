# Async work, task lifetime and cancellation

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-async-cancellation` · revision 1 · en · Intermediate

## Async work, task lifetime and cancellation

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Await operations whose completion your result depends on.
- Propagate cooperative cancellation.
- Separate asynchronous I/O from CPU parallelism.

A Task represents an operation's eventual completion, failure or cancellation. Await observes that completion without requiring the calling thread to block for the whole wait. Async does not mean that the operation always starts on another thread. For I/O, prefer the asynchronous API; wrapping a synchronous call in Task.Run does not turn the underlying I/O into a scalable asynchronous implementation.

The lifetime of work must fit the lifetime of its dependencies. Returning from a request while an unobserved task still uses a request-scoped database context can produce disposal errors and lost failures. Await required work, or transfer it deliberately to a durable background-work mechanism with its own ownership boundary. Task.WhenAll observes a group of started tasks; it does not make shared mutable dependencies safe.

Cancellation is cooperative. Pass a token to operations that support it and observe cancellation in your own loops. A request to cancel is not proof that a remote side effect was rolled back. Distinguish an uncertain remote result from a known failure, especially before retrying a payment or delivery operation. Avoid blocking on Result or Wait in request code when an asynchronous path is available.

## Work through an example

```csharp
static async Task<string> FetchAsync(HttpClient client,
    Uri uri, CancellationToken ct)
{
    return await client.GetStringAsync(uri, ct);
}
```

## Try it beyond the quiz

Add a cancel button or timed CancellationTokenSource to a small HTTP client. Verify cancellation before start and during a wait. Explain what you can and cannot infer about the remote server after cancellation.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Async and await](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/)

- [Task cancellation](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/task-cancellation)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A client cancels an HTTP payment request after the server may have committed it. Explain why cancellation cannot be treated as evidence that no payment exists.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Cancellation controls the local wait/cooperating work, not a guaranteed remote rollback. Preserve the operation identity, query/reconcile status or retry idempotently according to the remote contract.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: async, cancellation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

The asynchronous helper returns a completed task with value 7. What is printed?

```csharp
static Task<int> LoadAsync() => Task.FromResult(7);
int value = await LoadAsync();
Console.WriteLine(value + 1);
```

- `c3`: A Task object instead of an integer.
- `c1`: 7
- `c2`: 8

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: 8

Feedback: Await obtains the completed task's result 7, and the caller adds one.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: async, cancellation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select the supported statements.

- `c1`: An async method can run synchronously until an incomplete await.
- `c4`: Cancelling the local HTTP wait guarantees that the server rolled back.
- `c2`: A cancellation request requires the operation to cooperate.
- `c3`: Task.WhenAll makes one shared DbContext safe for overlapping operations.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: An async method can run synchronously until an incomplete await. | A cancellation request requires the operation to cooperate.

Feedback: Async scheduling, dependency safety and remote transactional state are separate concerns.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: async, cancellation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

For this one owned cancellable operation, first create its token source, pass its token, request cancellation, then observe the task's terminal outcome.

- `c2`: Start the operation with its token.
- `c3`: Request cancellation through the source.
- `c1`: Create a CancellationTokenSource.
- `c4`: Await and handle the operation's completion or cancellation.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Create a CancellationTokenSource. → Start the operation with its token. → Request cancellation through the source. → Await and handle the operation's completion or cancellation.

Feedback: A cancellation request is followed by observing the actual result; it does not substitute for it.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: async, cancellation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each API to its purpose.

- `c1`: await task
- `c3`: Task.WhenAll
- `c2`: CancellationToken
- `r3`: Observe completion of a group of tasks.
- `r1`: Observe an asynchronous operation's completion.
- `r2`: Carry a cooperative cancellation request.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: await task: Observe an asynchronous operation's completion. | CancellationToken: Carry a cooperative cancellation request. | Task.WhenAll: Observe completion of a group of tasks.

Feedback: These APIs coordinate work; they do not certify the safety of every shared dependency.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: async, cancellation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The HTTP response must be sent only after SaveAsync completes, and failures must reach the caller. Find the defect.

```csharp
Task PersistAsync(Store store)
{
    _ = store.SaveAsync();
    return Task.CompletedTask;
}
```

- `c2`: Returning Task is forbidden unless a new thread is created.
- `c1`: The returned task does not represent SaveAsync completion or failure.
- `c3`: Discarding a task automatically persists it in a durable queue.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The returned task does not represent SaveAsync completion or failure.

Feedback: Return or await SaveAsync so the caller observes the required work. Fire-and-forget is not a durable background handoff.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: async, cancellation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `async`: [Async and await](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/); .NET 10 / C# 14 learning target; checked 2026-11-16. Await observes task completion while asynchronous I/O avoids blocking waits.
- `cancellation`: [Task cancellation](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/task-cancellation); .NET 10 / C# 14 learning target; checked 2026-11-16. Cancellation requires cooperation by the operation receiving the token.
