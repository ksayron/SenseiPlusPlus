# Concurrent state: atomicity, bounds and ownership

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-concurrent-state` · revision 1 · en · Intermediate

## Concurrent state: atomicity, bounds and ownership

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Recognize read-modify-write races.
- Choose synchronization for shared state.
- Bound parallel work instead of launching an unlimited fan-out.

When two workers read the same counter, both can compute the same next value and overwrite each other. A compound operation is not atomic merely because its individual reads and writes are simple. Protect a shared invariant with an appropriate lock, atomic operation or ownership model. Interlocked.Increment fits a single atomic counter; a multi-field invariant generally needs a larger protected transition.

Keep critical sections short and do not hold an ordinary monitor across await. Asynchronous coordination may use SemaphoreSlim with awaited acquisition and guaranteed release. A limit of ten admitted operations controls concurrency, not requests per second. Queue capacity, upstream arrival rate and downstream latency still determine overload behavior. Cancellation while waiting must not release a permit that was never acquired.

Prefer independent per-operation state when practical. A concurrent collection protects its documented operations, not arbitrary multi-step workflows around them. Likewise, per-process locking does not coordinate multiple server processes. A distributed invariant such as one unique order number needs an authority shared by those processes, for example an appropriate database constraint and transaction.

## Work through an example

```csharp
await gate.WaitAsync(ct);
try
{
    await ProcessAsync(item, ct);
}
finally
{
    gate.Release();
}
```

## Try it beyond the quiz

Compare an unsynchronized counter with Interlocked.Increment under parallel load. Then limit a fake slow operation with SemaphoreSlim and measure peak concurrency. Inject cancellation before and after permit acquisition.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Managed threading best practices](https://learn.microsoft.com/en-us/dotnet/standard/threading/managed-threading-best-practices)

- [SemaphoreSlim.WaitAsync](https://learn.microsoft.com/en-us/dotnet/api/system.threading.semaphoreslim.waitasync?view=net-10.0)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

Two application instances each lock their own in-memory object before creating a supposedly unique invoice number. Explain what remains unprotected.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The locks coordinate only threads sharing each object. The cross-instance uniqueness rule needs a shared authority such as a database unique constraint; handle collisions and retries explicitly.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: threading, semaphore.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

Two threads both read counter=0, compute read+1, then both write 1. What is the final counter in this specified interleaving?

- `c3`: 2
- `c2`: 1
- `c1`: 0

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: 1

Feedback: The second write overwrites the same value; one increment is lost in this particular read-modify-write interleaving.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: threading, semaphore.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all justified statements.

- `c4`: A concurrent dictionary makes every workflow using it transactional.
- `c2`: Bounded concurrency can limit simultaneous pressure on a dependency.
- `c3`: A per-process lock enforces uniqueness across all deployed processes.
- `c1`: Interlocked.Increment can protect one counter increment.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Interlocked.Increment can protect one counter increment. | Bounded concurrency can limit simultaneous pressure on a dependency.

Feedback: Synchronization guarantees have a scope: one operation, one invariant, one process, or a shared external authority.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: threading, semaphore.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

The semaphore wait succeeds. Order the protected operation and cleanup required by this exact pattern.

- `c1`: Acquire the permit with WaitAsync.
- `c3`: Await the protected operation.
- `c4`: Release the acquired permit in finally.
- `c2`: Enter the try block after acquisition.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Acquire the permit with WaitAsync. → Enter the try block after acquisition. → Await the protected operation. → Release the acquired permit in finally.

Feedback: Entering try after successful acquisition avoids releasing a permit when the wait itself was cancelled.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: threading, semaphore.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match the requirement with a suitable mechanism.

- `c1`: One atomic integer increment
- `c2`: At most N simultaneous asynchronous operations
- `c3`: Unique key across server instances
- `r3`: A shared database uniqueness constraint.
- `r1`: Interlocked.Increment.
- `r2`: SemaphoreSlim admission.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: One atomic integer increment: Interlocked.Increment. | At most N simultaneous asynchronous operations: SemaphoreSlim admission. | Unique key across server instances: A shared database uniqueness constraint.

Feedback: The mechanism must cover the actual participants and invariant.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: threading, semaphore.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

WaitAsync has already succeeded. The requirement is one release even if ProcessAsync throws. Find listed defects or choose No issue.

```csharp
await gate.WaitAsync(ct);
try { await ProcessAsync(ct); }
finally { gate.Release(); }
```

- `c1`: An exception bypasses finally during normal unwinding.
- `c3`: await automatically releases the semaphore before processing.
- `c2`: The successful wait can never be paired with Release.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": [], "noIssue": true}]`

Reference/checklist: No issue under the stated assumptions.

Feedback: The permit is acquired before try and released in finally after the awaited operation, including ordinary exception unwinding.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: threading, semaphore.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `threading`: [Managed threading best practices](https://learn.microsoft.com/en-us/dotnet/standard/threading/managed-threading-best-practices); .NET 10 / C# 14 learning target; checked 2026-11-16. Shared state requires deliberate synchronization and careful blocking behavior.
- `semaphore`: [SemaphoreSlim.WaitAsync](https://learn.microsoft.com/en-us/dotnet/api/system.threading.semaphoreslim.waitasync?view=net-10.0); .NET 10 / C# 14 learning target; checked 2026-11-16. Asynchronous permit acquisition can be cancelled and must be paired with appropriate release.
