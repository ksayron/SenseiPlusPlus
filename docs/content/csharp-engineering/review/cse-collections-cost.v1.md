# Collections and the cost of an operation

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-collections-cost` · revision 1 · en · Beginner

## Collections and the cost of an operation

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Choose a list, set, dictionary, stack or queue by required operations.
- Separate asymptotic cost from measured runtime.
- Recognize accidental nested scans.

Choose a collection by how it is used. A List<T> is useful for indexed sequences; a Dictionary<TKey,TValue> associates keys with values; a HashSet<T> represents membership and uniqueness. A queue supports first-in-first-out processing, while a stack supports last-in-first-out processing. These names describe data organization rather than a thread-safety or durability guarantee.

Cost grows with input size and the operations performed. Scanning a list once is linear in its length. Scanning the same length-n list once per element can be quadratic. A hash lookup has expected constant-time behavior under ordinary hashing assumptions, rather than an unconditional worst-case guarantee. Extra indexing can trade memory and construction cost for cheaper repeated queries.

A Big-O classification is not a stopwatch result. Allocation, data size, comparison costs and locality influence actual runtime. Before optimizing, identify the hot operation and use representative inputs. A shared Dictionary is not made safe for simultaneous mutation by the expected lookup complexity; concurrency is a separate requirement.

## Work through an example

```csharp
var seen = new HashSet<int>();
foreach (int id in new[] { 3, 3, 8 })
    if (seen.Add(id)) Console.WriteLine(id); // 3, then 8
```

## Try it beyond the quiz

Implement duplicate detection with a nested list scan and then a HashSet. Confirm equal results on empty input and duplicates, and compare operation growth as input size increases. State the extra-memory trade-off.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Selecting a .NET collection](https://learn.microsoft.com/en-us/dotnet/standard/collections/selecting-a-collection-class)

- [List<T>.Contains complexity](https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.list-1.contains?view=net-10.0)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

An import checks whether each of n incoming identifiers occurs in a list of n existing identifiers. Explain the likely cost and one alternative, including its trade-off.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The nested membership scans can make n squared comparisons. Build a hash-based membership index for expected cheaper lookups at the cost of memory and construction; measure the actual workload.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: collections, list-contains.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

How many lines are printed? HashSet<int>.Add returns true only for a new value.

```csharp
var seen = new HashSet<int>();
foreach (var id in new[] { 2, 2, 5, 2 })
    if (seen.Add(id)) Console.WriteLine(id);
```

- `c3`: 2
- `c1`: 4
- `c2`: 3

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c3"]}]`

Reference/checklist: 2

Feedback: Only the first 2 and first 5 are new members, so two lines are printed.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: collections, list-contains.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all justified statements.

- `c1`: A queue is appropriate when removal must follow arrival order.
- `c4`: Expected constant-time hashing is a guarantee of constant worst-case latency.
- `c3`: A dictionary makes all concurrent writes safe.
- `c2`: Repeated list membership scans can dominate a large import.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A queue is appropriate when removal must follow arrival order. | Repeated list membership scans can dominate a large import.

Feedback: Data structure choice, concurrency safety and latency guarantees are distinct concerns.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: collections, list-contains.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

To compare two duplicate-detection implementations fairly, first define equal behavior, then check correctness, then gather measurements, then evaluate the trade-off.

- `c3`: Measure representative input sizes and duplicate rates.
- `c1`: Specify what counts as the same identifier.
- `c4`: Compare time and additional memory against the requirement.
- `c2`: Check both implementations on shared correctness cases.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Specify what counts as the same identifier. → Check both implementations on shared correctness cases. → Measure representative input sizes and duplicate rates. → Compare time and additional memory against the requirement.

Feedback: A faster implementation is useful only if it preserves the required equality and behavior.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: collections, list-contains.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each requirement with a suitable structure.

- `c3`: Process oldest queued item first
- `c1`: Unique membership checks
- `c2`: Lookup a value by a unique key
- `r2`: Dictionary<TKey,TValue>.
- `r3`: Queue<T>.
- `r1`: HashSet<T>.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Unique membership checks: HashSet<T>. | Lookup a value by a unique key: Dictionary<TKey,TValue>. | Process oldest queued item first: Queue<T>.

Feedback: These are operation-driven defaults, not promises about synchronization or persistence.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: collections, list-contains.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The input contains one million IDs; existing is a List<int> of one million values. Find the stated scalability concern.

```csharp
foreach (int id in incoming)
{
    if (existing.Contains(id)) matched++;
}
```

- `c2`: foreach always copies every referenced object.
- `c1`: Each Contains can scan existing, producing nested linear work.
- `c3`: Contains sorts existing before each lookup.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: Each Contains can scan existing, producing nested linear work.

Feedback: List.Contains searches linearly. A suitable precomputed set can reduce repeated search work when its memory cost is acceptable.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: collections, list-contains.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `collections`: [Selecting a .NET collection](https://learn.microsoft.com/en-us/dotnet/standard/collections/selecting-a-collection-class); .NET 10 / C# 14 learning target; checked 2026-11-16. Select generic collections according to access and update requirements.
- `list-contains`: [List<T>.Contains complexity](https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.list-1.contains?view=net-10.0); .NET 10 / C# 14 learning target; checked 2026-11-16. List membership uses a linear search.
