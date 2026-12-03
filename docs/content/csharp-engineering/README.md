# C# foundations to distributed systems

> Historical catalogue, retired from the application on 2 December 2026 by the
> owner's explicit reset. Materials, exercises and associated evidence were removed
> from the main database. The files below are historical authoring/review records,
> not the current published library. See [the bilingual developer reference catalogue](../reading-library.md).

**Draft authoring/review edition · English · 23 topics · 138 exercises in the latest path.**

The current revisions were reviewed and published locally on 26 November under the owner's delegated AI review: [release record](publication-2026-11-26.md). The review copies below retain their original authoring-state notices and immutable content.

Every topic contains one authored explanation/self-review and five distinct objective scenario families, plus a manual mini-lab. All six existing Sensei formats are used. This is a survey and practice spine, not a full beginner course or a certificate of senior engineering ability.

Source research and selection: [research](research.md). Implementation and maintainer workflow: [guide](../../30-csharp-engineering-curriculum.md).

| Step | Track | Lesson and complete review copy | Prerequisites |
|---|---|---|---|
| 01 | Foundations | [Your first C# program: run, change and repair](review/cse-first-program.v2.md) | None |
| 02 | Foundations | [Variables, expressions and integer division](review/cse-expressions-values.v1.md) | first-program |
| 03 | Foundations | [Conditions and loops: trace one step at a time](review/cse-decisions-loops.v1.md) | expressions-values |
| 04 | Foundations | [Methods: inputs, return values and validation](review/cse-methods-results.v1.md) | decisions-loops |
| 05 | Foundations | [Value copies, shared references and null](review/cse-values-null.v2.md) | methods-results |
| 06 | Foundations | [Objects, interfaces and generic contracts](review/cse-objects-contracts.v1.md) | values-null |
| 07 | Foundations | [Collections and the cost of an operation](review/cse-collections-cost.v1.md) | objects-contracts |
| 08 | Foundations | [LINQ: queries, enumeration and snapshots](review/cse-linq-execution.v1.md) | collections-cost |
| 09 | Foundations | [Exceptions, ownership and resource cleanup](review/cse-errors-resources.v1.md) | objects-contracts |
| 10 | Backend | [Async work, task lifetime and cancellation](review/cse-async-cancellation.v2.md) | errors-resources, linq-execution |
| 11 | Backend | [Concurrent state: atomicity, bounds and ownership](review/cse-concurrent-state.v1.md) | async-cancellation |
| 12 | Backend | [Tests that protect behavior and failure boundaries](review/cse-testing-contracts.v1.md) | errors-resources, objects-contracts |
| 13 | Backend | [HTTP APIs, middleware and request contracts](review/cse-http-api.v1.md) | testing-contracts, async-cancellation |
| 14 | Backend | [Dependency injection and per-unit scopes](review/cse-dependency-lifetimes.v1.md) | http-api, concurrent-state |
| 15 | Backend | [SQL, EF Core and transaction boundaries](review/cse-data-transactions.v1.md) | dependency-lifetimes, linq-execution |
| 16 | Engineering | [Security boundaries: identity, ownership and browser requests](review/cse-authorization-security.v1.md) | data-transactions, http-api |
| 17 | Engineering | [Performance evidence, traces and service objectives](review/cse-performance-observability.v1.md) | data-transactions, concurrent-state |
| 18 | Engineering | [Modular boundaries before distributed deployment](review/cse-architecture-boundaries.v1.md) | authorization-security, testing-contracts |
| 19 | Systems | [Caching, capacity and scaling trade-offs](review/cse-caching-scale.v1.md) | performance-observability, architecture-boundaries |
| 20 | Systems | [Message delivery, idempotency and the outbox](review/cse-messaging-idempotency.v2.md) | data-transactions, concurrent-state |
| 21 | Systems | [Replication, quorums and consensus boundaries](review/cse-replication-consistency.v1.md) | messaging-idempotency, caching-scale |
| 22 | Systems | [Retries, deadlines, circuit breakers and sagas](review/cse-resilience-workflows.v1.md) | replication-consistency, messaging-idempotency |
| 23 | Systems | [System design: a durable learning submission service](review/cse-system-design-capstone.v1.md) | resilience-workflows, authorization-security, performance-observability |

The original 20-topic v1 catalog and all installed v1 definitions remain unchanged. Four corrected packs use revision 2; three focused beginner bridge topics use revision 1. The first four steps now cover run/change/repair → expressions → conditions/loops → methods/validation.

Demo review and publication handoff: [17 November demo slice](demo-review-2026-11-17.md).

## Depth still to add

The survey deliberately does not claim exhaustive treatment of syntax, numerical behavior, SQL joins, networking, Git, algorithms, GC/Span/memory, API versioning, deployment, SLO/error budgets or formal distributed-systems proofs. Expand these into additional reviewed packs and practical projects; do not equate the quiz topics with a complete career curriculum.

Suggested demo slices: first-program → expressions-values → decisions-loops → methods-results → values-null; async-cancellation; messaging-idempotency. Start a three-item mixed session; a topic has five objective families, so a requested ten-item topic session correctly reports a shortage.
