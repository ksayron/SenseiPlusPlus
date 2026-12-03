# SQL, EF Core and transaction boundaries

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-data-transactions` · revision 1 · en · Intermediate

## SQL, EF Core and transaction boundaries

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Keep filtering and projection near the database.
- Distinguish one transaction from cross-request coordination.
- Use constraints and concurrency handling for durable invariants.

A database query should retrieve the rows and columns the caller needs. LINQ against EF Core can translate suitable filtering and projection into SQL; materializing first may fetch an entire table and filter locally. Indexes can accelerate matching access paths, but consume storage and maintenance work. Inspect actual plans and representative workloads instead of adding an index to every column.

A transaction groups changes into an atomic commit boundary. With a provider that supports transactions, one SaveChanges call is normally transactional. Several separate calls or a database write plus broker publish do not automatically share that boundary. A process failure between them can leave a partially completed workflow. Choose an explicit local transaction or a cross-system coordination pattern as appropriate.

Isolation and concurrency matter even with transactions. Under PostgreSQL Read Committed, separate statements can observe different committed snapshots. Application read-then-write checks can race; durable uniqueness belongs in a database constraint. Optimistic concurrency tokens detect stale updates but require an explicit conflict policy. A failed or uncertain response should be reconciled using stable operation identity rather than assuming nothing committed.

## Work through an example

```csharp
var summaries = await db.Orders
    .Where(x => x.OwnerId == owner)
    .OrderBy(x => x.Id)
    .Select(x => new { x.Id, x.Total })
    .Take(20).ToListAsync(ct);
```

## Try it beyond the quiz

Inspect the SQL for a bounded projected query. In disposable PostgreSQL, issue two conflicting updates and verify a constraint or concurrency token rejects the invalid outcome. Do not use an in-memory provider as evidence of PostgreSQL isolation.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [EF Core efficient querying](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying)

- [EF Core transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions)

- [PostgreSQL transaction isolation](https://www.postgresql.org/docs/18/transaction-iso.html)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

An application checks that an email is unused and then inserts it, all inside a request. Explain why concurrent requests still need a database uniqueness rule.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Both requests can pass an earlier read. A shared unique constraint protects the durable invariant at insertion/commit; the application must handle the rejected contender with a useful conflict outcome.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: querying, transactions, isolation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

Two SaveChanges calls commit separate transactions. The first inserts an order; the process stops before the second inserts its audit row. What can remain?

- `c3`: EF Core automatically replays the second call after reboot.
- `c2`: Both operations necessarily roll back together.
- `c1`: The order can exist without the audit row.

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: The order can exist without the audit row.

Feedback: Separate commits leave a failure window. Use an appropriate shared local transaction when these rows must commit together.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: querying, transactions, isolation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c1`: A database uniqueness constraint can reject competing duplicate keys.
- `c4`: A database transaction automatically includes an external broker publish.
- `c2`: Projection can avoid fetching unused columns.
- `c3`: Read Committed guarantees that all statements in a transaction see one fixed snapshot.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A database uniqueness constraint can reject competing duplicate keys. | Projection can avoid fetching unused columns.

Feedback: Local transactional and query guarantees have boundaries; snapshots and external effects need separate analysis.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: querying, transactions, isolation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

Inside one explicit local transaction, the procedure must load, validate, change and commit. Order these steps.

- `c2`: Validate the proposed transition and expected version.
- `c3`: Apply the changes and save them in that transaction.
- `c1`: Load the required state through the chosen transaction/isolation boundary.
- `c4`: Commit the transaction.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Load the required state through the chosen transaction/isolation boundary. → Validate the proposed transition and expected version. → Apply the changes and save them in that transaction. → Commit the transaction.

Feedback: Validation and saving precede commit, while durable constraints still arbitrate competing writers.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: querying, transactions, isolation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each mechanism to its job.

- `c3`: Projection
- `c2`: Optimistic concurrency token
- `c1`: Unique constraint
- `r2`: Detect an update based on an outdated version.
- `r3`: Retrieve the selected shape instead of whole entities.
- `r1`: Reject duplicate persisted keys.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Unique constraint: Reject duplicate persisted keys. | Optimistic concurrency token: Detect an update based on an outdated version. | Projection: Retrieve the selected shape instead of whole entities.

Feedback: Invariants, update conflicts and query cost are different concerns.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: querying, transactions, isolation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

This table has millions of rows. The requirement is to fetch only one owner's first 20 summaries. Find the listed inefficiency.

```csharp
var all = await db.Orders.ToListAsync(ct);
var mine = all.Where(x => x.OwnerId == owner)
    .Take(20).Select(x => new { x.Id, x.Total });
```

- `c2`: Select necessarily updates every selected entity.
- `c1`: Materialization fetches the full table before the owner filter and limit.
- `c3`: The owner predicate cannot be expressed in SQL.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: Materialization fetches the full table before the owner filter and limit.

Feedback: Apply an ordered, projected, bounded query before materializing, and verify the generated SQL and access plan.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: querying, transactions, isolation.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `querying`: [EF Core efficient querying](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying); .NET 10 / C# 14 learning target; checked 2026-11-16. Filter, project and limit database work deliberately.
- `transactions`: [EF Core transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions); .NET 10 / C# 14 learning target; checked 2026-11-16. A supported provider normally commits one SaveChanges atomically; larger boundaries need explicit coordination.
- `isolation`: [PostgreSQL transaction isolation](https://www.postgresql.org/docs/18/transaction-iso.html); PostgreSQL 18; checked 2026-11-16. Read Committed uses statement-level snapshots and does not eliminate application races.
