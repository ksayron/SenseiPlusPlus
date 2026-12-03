# Async work, task lifetime and cancellation

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-async-cancellation` · revision 2 · en · Intermediate

## Async work, task lifetime and cancellation

## What you will be able to do

- Follow the result and failure represented by a Task.
- Pass and observe a cooperative cancellation request.
- Separate local cancellation from remote business outcome.

## 1. A task represents an outcome

A Task represents completion or failure; Task<T> also supplies a result. Calling an ordinary async Task method starts executing its body synchronously until an incomplete await is reached. await observes completion and resumes the caller with the result or exception. Awaiting an already completed task can continue immediately; async does not promise a new thread.

```csharp
static Task<int> LoadAsync() => Task.FromResult(7);
int value = await LoadAsync();
Console.WriteLine(value + 1); // 8
```

## 2. Keep ownership of required work

If a response promises that a save has finished, return or await the task that represents that save. Discarding it with _ = does not make it durable or propagate a later failure to the caller. Background processing needs an explicit lifetime and, when durability is required, a durable handoff.

## 3. Request cancellation, then observe

A CancellationToken carries a request. Participating APIs inspect it and can stop cooperatively; requesting cancellation is not the same as observing a cancelled outcome. Dispose the source after the operation's outcome has been observed. This complete console example deterministically cancels before calling Delay, so it does not rely on a race between a short timer and the operation.

```csharp
using var source = new CancellationTokenSource();
source.Cancel();
try
{
    await Task.Delay(1000, source.Token);
    Console.WriteLine("Finished");
}
catch (OperationCanceledException) when (source.IsCancellationRequested)
{
    Console.WriteLine("Cancelled");
}
```

## 4. Handle an uncertain remote outcome

If an HTTP payment request is cancelled after being sent, the server may already have committed it. Local cancellation is not evidence of rollback. Preserve the operation identity and use the remote status/idempotency contract to reconcile. Task.WhenAll observes a group of tasks; it does not make shared mutable dependencies safe for concurrent use.

## Try it beyond the quiz

Run the completed-task and pre-cancelled Delay examples. Remove source.Cancel and observe normal completion. In a separate design note, show a server commit followed by a lost response and state how you would reconcile the operation.

## Check your work

- The result example prints 8.
- With pre-cancellation the second example prints Cancelled and not Finished.
- Without cancellation it prints Finished after the delay.
- Your timeline allows a committed remote effect even when the local caller stops waiting.

Run this lab in your own environment. Sensei saves your practice answers; check the program against the expected results below.

## References

- [Async and await](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/)

- [Task cancellation](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/task-cancellation)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A client cancels an HTTP payment request after the server may have committed it. Explain why cancellation cannot be treated as evidence that no payment exists.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Could the server commit before it notices that the caller stopped waiting?

Accepted structured answers: `[]`

Reference/checklist: Cancellation controls the local wait/cooperating work, not a guaranteed remote rollback. Preserve the operation identity, query/reconcile status or retry idempotently according to the remote contract.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Describe the uncertain remote commit and reconciliation using operation identity and the remote contract. Sources: cancellation, async.

Accepted alternatives: 

Misconceptions: A cancelled local payment request proves that no remote payment exists.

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

Hint: Does await yield a Task<int> or its integer result here?

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: 8

Feedback: Await obtains the completed task's result 7, and the caller adds one.

Criterion `reasoning`: Obtain 7 from the task, then add 1 in the caller. Sources: async.

Accepted alternatives: 

Misconceptions: await prints or returns the task object instead of its result.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select the supported statements.

- `c1`: An async method can run synchronously until an incomplete await.
- `c4`: Cancelling the local HTTP wait guarantees that the server rolled back.
- `c2`: A cancellation request requires the operation to cooperate.
- `c3`: A discarded Task automatically propagates its later failure to the caller.

Hint: Who receives a late failure when the only task representing the work is discarded?

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: An async method can run synchronously until an incomplete await. | A cancellation request requires the operation to cooperate.

Feedback: An ordinary async Task method runs synchronously until it reaches an incomplete await. Cancellation is cooperative. Observe the task to receive its eventual outcome; cancelling a local HTTP operation does not prove a remote rollback.

Criterion `reasoning`: Separate synchronous progress before an incomplete await, cooperative cancellation and observed completion. Sources: async, cancellation.

Accepted alternatives: 

Misconceptions: Discarding a task propagates its later failure or makes it durable.

### order-protocol · Ordering

Independent family: `order-protocol`

For this one owned cancellable operation, first create its token source, pass its token, request cancellation, then observe the task's terminal outcome.

- `c2`: Start the operation with its token.
- `c3`: Request cancellation through the source.
- `c1`: Create a CancellationTokenSource.
- `c4`: Await and handle the operation's completion or cancellation.

Hint: Does Cancel tell you how the operation actually ended?

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Create a CancellationTokenSource. → Start the operation with its token. → Request cancellation through the source. → Await and handle the operation's completion or cancellation.

Feedback: A cancellation request is followed by observing the actual result; it does not substitute for it.

Criterion `reasoning`: Create the source before passing its token; observe the terminal result after requesting cancellation. Sources: cancellation.

Accepted alternatives: 

Misconceptions: Requesting cancellation is equivalent to waiting for cancelled completion.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each API to its purpose.

- `c1`: await task
- `c3`: Task.WhenAll
- `c2`: CancellationToken
- `r3`: Observe completion of a group of tasks.
- `r1`: Observe an asynchronous operation's completion.
- `r2`: Carry a cooperative cancellation request.

Hint: A token requests; an await observes.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: await task: Observe an asynchronous operation's completion. | CancellationToken: Carry a cooperative cancellation request. | Task.WhenAll: Observe completion of a group of tasks.

Feedback: These APIs coordinate work; they do not certify the safety of every shared dependency.

Criterion `reasoning`: Distinguish awaiting one operation, carrying cancellation and observing a task group. Sources: async, cancellation.

Accepted alternatives: 

Misconceptions: Task.WhenAll makes every shared dependency thread-safe.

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

Hint: Which task does the caller receive?

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The returned task does not represent SaveAsync completion or failure.

Feedback: Return or await SaveAsync so the caller observes the required work. Fire-and-forget is not a durable background handoff.

Criterion `reasoning`: Identify that CompletedTask is disconnected from the required SaveAsync outcome. Sources: async.

Accepted alternatives: 

Misconceptions: Assigning a Task to _ creates a durable background job.

## Reference record

- `async`: [Async and await](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/); .NET 10 / C# 14 learning target; checked 2026-11-17. Await observes task completion while asynchronous I/O avoids blocking waits.
- `cancellation`: [Task cancellation](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/task-cancellation); .NET 10 / C# 14 learning target; checked 2026-11-17. Cancellation requires cooperation by the operation receiving the token.
