# Message delivery, idempotency and the outbox

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-messaging-idempotency` · revision 2 · en · Advanced

## Message delivery, idempotency and the outbox

## What you will be able to do

- Distinguish broker acceptance from consumer completion.
- Commit a database receipt and effect atomically.
- Explain duplicate delivery and the outbox relay crash window.

## 1. Name the two acknowledgements

Publisher confirms describe the broker's acceptance according to its queue/publish contract. Consumer acknowledgements tell the broker that a delivery is handled. They are independent: a publisher confirm says nothing about a consumer's committed business effect. This lesson assumes manual acknowledgements and a retry-capable queue; it does not claim all broker configurations retain messages forever.

## 2. Trace a duplicate

A consumer can commit its database effect and crash before acknowledging. The unacknowledged delivery can then be redelivered. The database has already changed; blindly repeating a debit or counter increment can apply the effect twice.

```text
1. Receive message M.
2. Commit the database effect for M.
3. Crash before acknowledgement.
4. Receive M again; the earlier effect is still committed.
```

## 3. Put receipt and effect in one boundary

For an effect entirely owned by one database, use a unique key such as (consumer, message ID). In one transaction, insert the receipt and apply the effect; commit before acknowledging. Concurrent deliveries must contend on the durable unique constraint, not an in-memory check. On a duplicate conflict, roll back that attempt, verify the existing committed receipt and acknowledge without repeating the effect. A rollback must leave neither a completed receipt nor the effect.

Use stable message identity and validate conflicting reuse of an ID when your protocol requires it. Choose a receipt-retention policy that covers the supported replay window. An HTTP call, email or other external effect is outside this local transaction and needs its own idempotency or reconciliation contract.

## 4. Close the local outgoing-event gap

An outbox stores the business update and outgoing event intent in the same local database transaction. A relay publishes committed intents and records delivery only after an appropriate confirmation. If it crashes after publishing but before saving that mark, it can publish again. Consumers still need duplicate handling; ordering, unroutable-message handling and schema compatibility remain explicit design choices.

```text
Local transaction: save order + outgoing event M; commit.
Relay: publish M -> observe confirmation -> record delivery.
Crash after confirmation, before delivery mark: M may be published again.
```

## Try it beyond the quiz

In a disposable database, store a receipt and counter increment in one transaction. Replay one ID twice, then simulate a rollback and retry. Write separate relay timelines for a crash before publish and after confirmation but before marking delivery.

## Check your work

- Replaying the committed ID leaves the counter incremented once.
- A rolled-back attempt leaves no completed receipt and can be retried.
- Two concurrent deliveries cannot both commit the same unique receipt.
- Your relay timeline permits republishing, and your consumer handles it.

Run this lab in your own environment. Sensei saves your practice answers; check the program against the expected results below.

## References

- [RabbitMQ acknowledgements and publisher confirms](https://www.rabbitmq.com/docs/confirms)

- [Transactional outbox pattern](https://docs.aws.amazon.com/prescriptive-guidance/latest/cloud-design-patterns/transactional-outbox.html)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A relay publishes an outbox event, receives confirmation, then crashes before saving its sent flag. Explain the next run and what the consumer must guarantee.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: What evidence of the publish survived in the relay's database?

Accepted structured answers: `[]`

Reference/checklist: The event can be published again. Use stable event identity and a durable duplicate policy around the consumer effect; a publisher confirm does not prove exactly-once downstream business processing.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain republishing after a missing sent mark and connect stable event identity to the consumer's durable effect. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: A publisher confirm proves exactly-once consumer business processing.

### trace-outcome · Prediction

Independent family: `trace-outcome`

A consumer commits its database change, then crashes before manual acknowledgement. The broker redelivers the unacknowledged message. Without deduplication, what can happen?

- `c2`: The committed database change must disappear.
- `c1`: The business effect can be applied twice.
- `c3`: The publisher confirmation automatically suppresses the second effect.

Hint: Which state survives the crash: the database commit or the unobserved acknowledgement?

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: The business effect can be applied twice.

Feedback: Redelivery after a committed effect is a normal duplicate window. Deduplication must cover the effect's durable boundary.

Criterion `reasoning`: Allow a second business effect when a committed message is retried without deduplication. Sources: acks.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Redelivery rolls back the consumer's earlier committed database change.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c4`: An outbox relay cannot ever publish the same event twice.
- `c1`: A stable message ID can support durable duplicate handling.
- `c2`: An outbox can commit an outgoing event with a local business change.
- `c3`: A publisher confirm proves every consumer committed its business transaction.

Hint: Which part of the path does the publisher confirmation actually cover?

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A stable message ID can support durable duplicate handling. | An outbox can commit an outgoing event with a local business change.

Feedback: Local atomicity, broker acceptance and consumer effects are separate guarantees.

Criterion `reasoning`: Accept stable identity and a transactional outgoing intent; reject no-duplicates and consumer-completion claims. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: An outbox removes every downstream duplicate.

### order-protocol · Ordering

Independent family: `order-protocol`

Assume one database owns the receipt and business effect, with a unique (consumer, message ID) key. A new message has not been processed. Use one transaction for its receipt and effect, then acknowledge after commit. Order this specified protocol.

- `c1`: Begin the local transaction and insert the unique message receipt.
- `c3`: Commit the receipt and effect together.
- `c4`: Acknowledge the message to the broker.
- `c2`: Apply the business effect inside that transaction.

Hint: Could a crash leave a completed receipt without the effect?

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Begin the local transaction and insert the unique message receipt. → Apply the business effect inside that transaction. → Commit the receipt and effect together. → Acknowledge the message to the broker.

Feedback: Acknowledging before the durable effect can lose work; committing a receipt separately can also misrepresent completion.

Criterion `reasoning`: Follow the stated single-database protocol: unique receipt and effect commit together before ack. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: A separately committed receipt is sufficient even if the effect later rolls back.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each mechanism to its boundary.

- `c1`: Publisher confirm
- `c2`: Consumer acknowledgement
- `c3`: Transactional outbox
- `r3`: Atomic local persistence of business state and outgoing intent.
- `r2`: Consumer tells the broker the delivery is handled.
- `r1`: Broker acceptance according to its publish-confirm contract.

Hint: Which mechanism owns the local database update plus outgoing intent?

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Publisher confirm: Broker acceptance according to its publish-confirm contract. | Consumer acknowledgement: Consumer tells the broker the delivery is handled. | Transactional outbox: Atomic local persistence of business state and outgoing intent.

Feedback: A reliable workflow connects these boundaries without treating them as one transaction.

Criterion `reasoning`: Map publisher confirms, consumer acknowledgements and the local outbox transaction to their separate guarantees. Sources: acks, outbox.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: The broker acknowledgement commits an application's database transaction.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

Requirement: when processing is interrupted before the order update commits, the delivery must remain eligible for retry. Assume manual acknowledgement, a retry-capable queue, and the only consumer below. Find the defect.

```text
receive message;
acknowledge message;
update order in database;
commit;
```

- `c2`: Acknowledgement automatically commits the database.
- `c1`: The broker can consider delivery handled before the durable business effect exists.
- `c3`: Database commit must precede every possible message receipt.

Hint: What would the broker still owe the consumer after receiving ack?

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The broker can consider delivery handled before the durable business effect exists.

Feedback: If the process stops after acknowledgement but before commit, the broker need not redeliver. Commit the intended effect before acknowledging under this protocol.

Criterion `reasoning`: Identify the crash window after ack but before the required order commit. Sources: acks.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: A manual acknowledgement can safely precede the required durable effect.

## Reference record

- `acks`: [RabbitMQ acknowledgements and publisher confirms](https://www.rabbitmq.com/docs/confirms); RabbitMQ 4.4 documentation, AMQP 0-9-1 manual acknowledgements; checked 2026-11-17. Publisher confirms and consumer acknowledgements concern separate delivery boundaries.
- `outbox`: [Transactional outbox pattern](https://docs.aws.amazon.com/prescriptive-guidance/latest/cloud-design-patterns/transactional-outbox.html); AWS Prescriptive Guidance; checked 2026-11-17. Commit an event with local data changes; consumers must still handle relay duplicates.
