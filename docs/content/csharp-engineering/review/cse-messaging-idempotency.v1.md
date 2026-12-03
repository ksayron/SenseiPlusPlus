# Message delivery, idempotency and the outbox

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-messaging-idempotency` · revision 1 · en · Advanced

## Message delivery, idempotency and the outbox

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Distinguish publisher confirmation from consumer acknowledgement.
- Place deduplication and a business effect in one durable boundary.
- Explain the outbox relay's remaining duplicate window.

A publisher confirmation and a consumer acknowledgement describe different parts of delivery. A broker can accept a message before a consumer has completed business processing. With manual acknowledgements, a consumer that commits its work and crashes before acknowledging can receive the message again. The business handler must have a duplicate policy; 'the broker is reliable' does not make every effect exactly once.

For a database-owned effect, store a stable message ID and apply the effect in the same local transaction, protected by an appropriate uniqueness rule. A duplicate can then observe the durable receipt instead of applying the effect again. A check in memory or a separate receipt commit leaves a race/crash window. External effects still need their own idempotency or reconciliation contract.

The transactional outbox stores business changes and an outgoing event in one local database transaction. A relay later publishes committed outbox records. If the relay publishes and crashes before marking the record delivered, it can publish again. The outbox prevents the local database/broker dual-write gap; it does not eliminate all downstream duplicates, ordering questions or schema-version compatibility work.

## Work through an example

```text
DB transaction: insert processed_message(id) + apply effect; commit
Then: acknowledge message
Outbox transaction: save order + outgoing event; commit
Relay: publish event → observe confirm → mark delivery
Crash before mark can cause republish.
```

## Try it beyond the quiz

In a disposable database, replay the same message twice and inject a crash after commit but before acknowledgement. Verify one durable effect. Separately show that an outbox relay can publish twice and document the consumer's duplicate policy.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [RabbitMQ acknowledgements and publisher confirms](https://www.rabbitmq.com/docs/confirms)

- [Transactional outbox pattern](https://docs.aws.amazon.com/prescriptive-guidance/latest/cloud-design-patterns/transactional-outbox.html)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A relay publishes an outbox event, receives confirmation, then crashes before saving its sent flag. Explain the next run and what the consumer must guarantee.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The event can be published again. Use stable event identity and a durable duplicate policy around the consumer effect; a publisher confirm does not prove exactly-once downstream business processing.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

A consumer commits its database change, then crashes before manual acknowledgement. The broker redelivers the unacknowledged message. Without deduplication, what can happen?

- `c2`: The committed database change must disappear.
- `c1`: The business effect can be applied twice.
- `c3`: The publisher confirmation automatically suppresses the second effect.

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: The business effect can be applied twice.

Feedback: Redelivery after a committed effect is a normal duplicate window. Deduplication must cover the effect's durable boundary.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c4`: An outbox relay cannot ever publish the same event twice.
- `c1`: A stable message ID can support durable duplicate handling.
- `c2`: An outbox can commit an outgoing event with a local business change.
- `c3`: A publisher confirm proves every consumer committed its business transaction.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A stable message ID can support durable duplicate handling. | An outbox can commit an outgoing event with a local business change.

Feedback: Local atomicity, broker acceptance and consumer effects are separate guarantees.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

A new message has an ID not yet processed. The handler uses one local transaction for its receipt and effect, then manual acknowledgement. Order this protocol.

- `c1`: Begin the local transaction and insert the unique message receipt.
- `c3`: Commit the receipt and effect together.
- `c4`: Acknowledge the message to the broker.
- `c2`: Apply the business effect inside that transaction.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Begin the local transaction and insert the unique message receipt. → Apply the business effect inside that transaction. → Commit the receipt and effect together. → Acknowledge the message to the broker.

Feedback: Acknowledging before the durable effect can lose work; committing a receipt separately can also misrepresent completion.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each mechanism to its boundary.

- `c1`: Publisher confirm
- `c2`: Consumer acknowledgement
- `c3`: Transactional outbox
- `r3`: Atomic local persistence of business state and outgoing intent.
- `r2`: Consumer tells the broker the delivery is handled.
- `r1`: Broker acceptance according to its publish-confirm contract.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Publisher confirm: Broker acceptance according to its publish-confirm contract. | Consumer acknowledgement: Consumer tells the broker the delivery is handled. | Transactional outbox: Atomic local persistence of business state and outgoing intent.

Feedback: A reliable workflow connects these boundaries without treating them as one transaction.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

Requirement: a crash must not lose an uncommitted order update. Find the defect.

```text
receive message;
acknowledge message;
update order in database;
commit;
```

- `c2`: Acknowledgement automatically commits the database.
- `c1`: The broker can consider delivery handled before the durable business effect exists.
- `c3`: Database commit must precede every possible message receipt.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The broker can consider delivery handled before the durable business effect exists.

Feedback: If the process stops after acknowledgement but before commit, the broker need not redeliver. Commit the intended effect before acknowledging under this protocol.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `acks`: [RabbitMQ acknowledgements and publisher confirms](https://www.rabbitmq.com/docs/confirms); RabbitMQ documentation checked 2026-11-16; checked 2026-11-16. Publisher confirms and consumer acknowledgements concern separate delivery boundaries.
- `outbox`: [Transactional outbox pattern](https://docs.aws.amazon.com/prescriptive-guidance/latest/cloud-design-patterns/transactional-outbox.html); AWS Prescriptive Guidance; checked 2026-11-16. Commit an event with local data changes; consumers must still handle relay duplicates.
