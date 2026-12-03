# Retries, deadlines, circuit breakers and sagas

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-resilience-workflows` · revision 1 · en · Advanced

## Retries, deadlines, circuit breakers and sagas

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Bound retries by a deadline and operation semantics.
- Distinguish circuit breaking from retry.
- Model compensation without claiming global rollback.

A transient fault may justify a bounded retry, but the operation must be safe to repeat or have an idempotency/reconciliation contract. A timeout can occur after the remote side committed. Use stable operation identity where required, limit attempts and total time, and add backoff/jitter to avoid synchronized retry storms. Retrying independently at several layers can multiply load.

A circuit breaker temporarily stops calls to a dependency after a failure policy trips, then permits controlled probes. It protects resources and gives recovery space; it does not make operations idempotent or ensure their success. A concurrency bulkhead and bounded queue limit how much one failing dependency can consume. Measure failure and saturation rather than hiding an outage behind endless waits.

A saga coordinates a workflow through local transactions and explicit next/compensation actions. A compensation is a business action such as releasing a reservation; it is not a database rollback of the entire distributed history. It can fail and require retries or manual resolution. An email already read or a dispatched parcel may be irreversible, so model the actual states and recovery choices instead of pretending every step can be undone.

## Work through an example

```text
Reserve inventory → authorize payment → confirm order
If payment is declined: request release of the reservation.
If release fails: persist a pending compensation and retry/alert.
Do not erase the workflow history or claim a global rollback.
```

## Try it beyond the quiz

Model a three-step order workflow with one injected failure after each boundary. Record durable state, the recovery action and an irreversible case. Draw retry budgets for both caller and downstream layers to expose multiplication.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Retry pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/retry)

- [Circuit Breaker pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/circuit-breaker)

- [Saga pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/saga)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

An outer layer makes three total attempts; each invokes an inner client that makes three total attempts. Explain the worst-case downstream call count and why a shared budget matters.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The nested policies can make nine downstream calls for one operation. Coordinate retry/deadline ownership, preserve idempotency identity and avoid multiplying pressure during an outage.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: retry, breaker, saga.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

Each of three outer attempts triggers three inner attempts, and all fail. How many downstream attempts occur in this exact case?

- `c1`: 3
- `c3`: 9
- `c2`: 6

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c3"]}]`

Reference/checklist: 9

Feedback: Three groups of three attempts produce nine downstream calls; the terminology specifies total attempts, not retries plus an initial attempt.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: retry, breaker, saga.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c4`: Every distributed side effect can be undone by database rollback.
- `c3`: A circuit breaker provides idempotent business effects.
- `c2`: A saga compensation can itself fail and need recovery.
- `c1`: A timed-out request may already have committed a remote effect.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A timed-out request may already have committed a remote effect. | A saga compensation can itself fail and need recovery.

Feedback: Fault handling must retain uncertainty and durable recovery state rather than invent stronger guarantees.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: retry, breaker, saga.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

Payment is declined after inventory reservation. This workflow must record the failure, durably request release, execute it, then confirm compensation. Order that recovery.

- `c4`: Record successful compensation after confirmation.
- `c1`: Record the payment failure and current workflow state.
- `c2`: Persist the inventory-release compensation intent.
- `c3`: Execute the release using its stable operation identity.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Record the payment failure and current workflow state. → Persist the inventory-release compensation intent. → Execute the release using its stable operation identity. → Record successful compensation after confirmation.

Feedback: Durable intent permits recovery if the process stops before or during compensation.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: retry, breaker, saga.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each mechanism to its role.

- `c3`: Saga compensation
- `c1`: Retry with backoff
- `c2`: Circuit breaker
- `r2`: Temporarily suppress calls to a failing dependency.
- `r3`: Perform a business recovery action for completed local steps.
- `r1`: Repeat an eligible operation with bounded spaced attempts.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Retry with backoff: Repeat an eligible operation with bounded spaced attempts. | Circuit breaker: Temporarily suppress calls to a failing dependency. | Saga compensation: Perform a business recovery action for completed local steps.

Feedback: These mechanisms complement one another but provide different guarantees.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: retry, breaker, saga.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The remote payment might commit before a timeout. Identify all listed problems in this caller policy.

```text
while not successful:
    send a new payment request with a new operation ID;
    on timeout: retry immediately forever;
```

- `c3`: A timeout proves the payment was never applied.
- `c1`: New operation IDs can bypass deduplication and repeat a committed payment.
- `c2`: Immediate unlimited retries have no load or deadline bound.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1", "c2"], "noIssue": false}]`

Reference/checklist: New operation IDs can bypass deduplication and repeat a committed payment. | Immediate unlimited retries have no load or deadline bound.

Feedback: Preserve the intended operation identity and use a bounded retry/reconciliation policy; timeout leaves remote completion uncertain.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: retry, breaker, saga.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `retry`: [Retry pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/retry); Azure Architecture Center; checked 2026-11-16. Retry policy must consider transient faults, idempotency and bounded attempts.
- `breaker`: [Circuit Breaker pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/circuit-breaker); Azure Architecture Center; checked 2026-11-16. Circuit breaking suppresses calls to an unhealthy dependency and supports recovery probes.
- `saga`: [Saga pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/saga); Azure Architecture Center; checked 2026-11-16. Distributed workflows use local transactions and compensations rather than one global rollback.
