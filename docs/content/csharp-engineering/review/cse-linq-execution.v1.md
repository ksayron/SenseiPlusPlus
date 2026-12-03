# LINQ: queries, enumeration and snapshots

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-linq-execution` · revision 1 · en · Intermediate

## LINQ: queries, enumeration and snapshots

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Recognize deferred enumeration.
- Choose when to materialize a snapshot.
- Distinguish LINQ to Objects from a database provider.

A LINQ query describes a transformation over a source. Many sequence-returning operators defer work until enumeration. Creating a Where query over a mutable list does not normally copy the list at that moment. Later enumeration can see later source contents. Terminal operations such as Count execute an operation; ToList materializes the values observed during that enumeration.

A materialized list is a snapshot of the sequence's items, not a deep clone of every referenced object. Repeating enumeration can repeat expensive work or observable side effects. Keep query selectors and predicates free of avoidable side effects. If a caller needs stable repeated results, choose an explicit materialization boundary and account for memory consumption.

IQueryable can represent operations for a provider, such as EF Core translating supported expressions into SQL. A method that works for in-memory objects may not translate. Moving to local enumeration too early can fetch more rows than intended. Inspect generated SQL and apply deliberate filtering, projection and limits near the database; do not infer database behavior from a small in-memory list alone.

## Work through an example

```csharp
var values = new List<int> { 1, 2 };
var query = values.Where(x => x > 1);
values.Add(3);
var snapshot = query.ToList(); // 2, 3
values.Add(4); // snapshot still contains 2, 3
```

## Try it beyond the quiz

Write one deferred query and one ToList snapshot, mutate the source, and predict both results. With EF Core, inspect SQL for a projected, filtered query rather than assuming it matches LINQ to Objects execution.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Deferred execution and lazy evaluation](https://learn.microsoft.com/en-us/dotnet/standard/linq/deferred-execution-lazy-evaluation)

- [EF Core efficient querying](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A report enumerates a query twice while its list source changes between enumerations. Explain why the outputs can differ and what ToList does and does not freeze.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Deferred work observes the source at enumeration time. Materialize once for stable sequence membership; referenced item objects can still be mutable. Consider memory and database translation separately.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: deferred, querying.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

What is printed using LINQ to Objects?

```csharp
var values = new List<int> { 1, 2 };
var q = values.Where(x => x > 1);
values.Add(3);
Console.WriteLine(q.Count());
```

- `c2`: 2
- `c1`: 1
- `c3`: 3

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: 2

Feedback: Count enumerates after 3 was added. Both 2 and 3 satisfy the predicate.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: deferred, querying.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all justified statements.

- `c3`: Every LINQ operator is deferred.
- `c4`: An in-memory predicate is guaranteed to translate into SQL.
- `c2`: ToList materializes the sequence observed during that call.
- `c1`: Enumerating a deferred query twice can repeat its work.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Enumerating a deferred query twice can repeat its work. | ToList materializes the sequence observed during that call.

Feedback: Execution timing depends on the operator and provider. Materialization is deliberate, not universal.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: deferred, querying.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

The requirement is to snapshot the current matching values before any source mutation. Order this exact sequence.

- `c2`: Materialize it with ToList.
- `c1`: Create the filtering query over the current source.
- `c4`: Read the materialized list.
- `c3`: Mutate the original source.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Create the filtering query over the current source. → Materialize it with ToList. → Mutate the original source. → Read the materialized list.

Feedback: Enumerating only after mutation would snapshot a different sequence.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: deferred, querying.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match the expression to its role.

- `c1`: Where(predicate)
- `c3`: IQueryable<T>
- `c2`: ToList()
- `r1`: Describe a filtering operation.
- `r2`: Materialize the current enumeration.
- `r3`: Represent a query a provider may translate.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Where(predicate): Describe a filtering operation. | ToList(): Materialize the current enumeration. | IQueryable<T>: Represent a query a provider may translate.

Feedback: A query description, its materialized results and its provider contract are separate concepts.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: deferred, querying.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

Requirement: saved must contain only the values present before Add(4). Identify the defect.

```csharp
var values = new List<int> { 1, 2 };
var saved = values.Where(x => x > 1);
values.Add(4);
Console.WriteLine(string.Join(",", saved));
```

- `c1`: saved is deferred, so later enumeration also observes 4.
- `c3`: string.Join can never enumerate integers.
- `c2`: Where must modify values in place.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: saved is deferred, so later enumeration also observes 4.

Feedback: The name saved does not create a snapshot. Materialize before the mutation if snapshot membership is the required contract.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: deferred, querying.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `deferred`: [Deferred execution and lazy evaluation](https://learn.microsoft.com/en-us/dotnet/standard/linq/deferred-execution-lazy-evaluation); .NET 10 / C# 14 learning target; checked 2026-11-16. Deferred queries execute when their values are requested.
- `querying`: [EF Core efficient querying](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying); .NET 10 / C# 14 learning target; checked 2026-11-16. Projection, limits and query translation affect database work.
