# Exceptions, ownership and resource cleanup

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-errors-resources` · revision 1 · en · Intermediate

## Exceptions, ownership and resource cleanup

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Handle expected invalid input deliberately.
- Preserve exception context.
- Dispose resources at their owning boundary.

Invalid input is often an ordinary outcome, not an exceptional program state. TryParse lets a console command reject malformed numbers without using exceptions as its normal branching mechanism. An unexpected failure still needs a deliberate reporting policy: record useful context, avoid exposing private data, and do not silently pretend success.

Catch an exception only where you can recover, translate it into an appropriate result, or add useful boundary handling. Within a catch, throw; rethrows the current exception while preserving its existing stack information. Replacing it with a new unrelated exception can hide the original cause unless you retain it deliberately. A finally block runs on normal unwinding, not after every possible process or machine failure.

Managed memory reclamation is separate from timely cleanup of a file handle, stream or other owned resource. A using statement or declaration arranges disposal at the end of its scope, including exception unwinding. Await asynchronous work before disposing what it needs. The party that creates or explicitly takes ownership usually decides cleanup; a borrowed dependency should follow its documented ownership contract.

## Work through an example

```csharp
static string ReadFirstLine(string path)
{
    using var reader = File.OpenText(path);
    return reader.ReadLine() ?? "";
} // reader disposed on normal return or exception unwinding
```

## Try it beyond the quiz

Open a temporary text file using a scoped reader. Inject an exception while reading, then verify the handle can be reopened. Compare expected parse failure with an unexpected I/O error and document what the caller sees.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [The C# using statement](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/using)

- [Exception handling in C#](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/exceptions/)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A helper accepts a stream supplied by its caller and always disposes it. Explain what must be clarified before deciding whether that is correct.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Determine the ownership contract. Borrowed streams generally remain caller-owned; explicitly transferred ownership can justify disposal. Cleanup timing must also follow awaited work, not just method invocation.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: using, exceptions.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

Which events occur on an ordinary successful return from this method? Assume File.OpenText succeeds.

```csharp
static string Read(string path)
{
    using var reader = File.OpenText(path);
    return reader.ReadToEnd();
}
```

- `c3`: The reader must remain open forever because a string was returned.
- `c2`: The reader is disposed before ReadToEnd starts.
- `c1`: The returned string is computed, then reader is disposed before the caller receives the result.

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: The returned string is computed, then reader is disposed before the caller receives the result.

Feedback: The return value is evaluated inside the scope, and cleanup runs while exiting that scope.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: using, exceptions.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all justified statements.

- `c2`: A bare throw inside catch preserves the current exception's stack context.
- `c1`: TryParse can represent expected invalid numeric input without throwing.
- `c4`: Catching every exception and returning success preserves the operation's contract.
- `c3`: Garbage collection guarantees immediate file-handle cleanup.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: TryParse can represent expected invalid numeric input without throwing. | A bare throw inside catch preserves the current exception's stack context.

Feedback: Expected validation, resource disposal and meaningful failure propagation solve separate concerns.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: using, exceptions.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

A helper owns a disposable reader. The specified normal path is to create it, read all needed data, dispose it, and then let the caller use the independent result.

- `c4`: Use the returned independent result in the caller.
- `c3`: Dispose the reader while leaving its scope.
- `c2`: Read the independent result while the reader is alive.
- `c1`: Acquire the reader.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Acquire the reader. → Read the independent result while the reader is alive. → Dispose the reader while leaving its scope. → Use the returned independent result in the caller.

Feedback: A caller can use the returned string after the underlying file reader has been disposed.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: using, exceptions.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each mechanism to its responsibility.

- `c1`: TryParse
- `c3`: throw; inside catch
- `c2`: using
- `r2`: Arrange disposal of an owned disposable resource.
- `r3`: Rethrow the current exception without replacing its origin.
- `r1`: Represent an expected conversion success or failure.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: TryParse: Represent an expected conversion success or failure. | using: Arrange disposal of an owned disposable resource. | throw; inside catch: Rethrow the current exception without replacing its origin.

Feedback: Validation, ownership and exception propagation are separate decisions.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: using, exceptions.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The helper owns this reader and returns a fully materialized string. Find listed issues or choose No issue.

```csharp
static string Read(string path)
{
    using var reader = File.OpenText(path);
    return reader.ReadToEnd();
}
```

- `c2`: using leaks the reader on an ordinary exception.
- `c1`: The returned string requires the reader to remain open.
- `c3`: Returning from a using scope skips disposal.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": [], "noIssue": true}]`

Reference/checklist: No issue under the stated assumptions.

Feedback: The materialized string is independent of the reader, and using disposes during normal return and exception unwinding.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: using, exceptions.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `using`: [The C# using statement](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/using); .NET 10 / C# 14 learning target; checked 2026-11-16. Using disposes an owned resource at scope exit, including ordinary exception unwinding.
- `exceptions`: [Exception handling in C#](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/exceptions/); .NET 10 / C# 14 learning target; checked 2026-11-16. Catch and rethrow preserve meaningful failure handling.
