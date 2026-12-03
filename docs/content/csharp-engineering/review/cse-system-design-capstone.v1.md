# System design: a durable learning submission service

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-system-design-capstone` · revision 1 · en · Advanced

## System design: a durable learning submission service

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Turn requirements into explicit invariants and failure cases.
- Estimate load with units before choosing components.
- Defend a design using a failure matrix and trade-offs.

Design a service that accepts private learner answers, retains them across retry and exposes an acknowledged result. Begin with requirements: who can access an answer, when success is reported, what a repeated operation means, what latency/load is expected and what happens offline. Separate a user-visible guarantee from an implementation choice. A queue or microservice diagram is not itself a durability contract.

A useful local starting point stores the answer and operation receipt in one transaction keyed by owner and operation ID. Reuse of the same key with different semantics must fail. A lost response then lets a retry recover the same logical result. If feedback must be asynchronous, persist an outbox intent with the answer and make workers duplicate-tolerant. Optional enrichment must not erase a saved answer when unavailable.

Estimate rate, payload and storage using explicit units and assumptions. Check peak versus average load and retention, then validate rather than treating arithmetic as capacity proof. Analyze crash points before commit, after commit before response, after publish before marking sent, and during owner/account changes. Include authorization, bounded retries, observability, recovery/backup and a verification plan. Senior-level reasoning is demonstrated by justified trade-offs and implementation evidence, not by quiz completion.

## Work through an example

```text
Requirements: 1000 answer writes/second at peak; 2 KB/answer.
Payload ingress ≈ 2000 KB/s ≈ 2 MB/s (decimal units).
Exclude protocol, indexes, replicas and retention from this first estimate.
Atomic boundary: answer + owner-scoped operation receipt.
Separate boundary: optional feedback via durable outgoing intent.
```

## Try it beyond the quiz

Write an architecture decision record and a failure matrix for this service. Implement the answer/receipt transaction in a disposable environment, lose the first response, retry, and verify one answer. Add a two-account isolation case and describe backup recovery limits.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [HTTP method semantics](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2)

- [Transactional outbox pattern](https://docs.aws.amazon.com/prescriptive-guidance/latest/cloud-design-patterns/transactional-outbox.html)

- [Performance efficiency design checklist](https://learn.microsoft.com/en-us/azure/well-architected/performance-efficiency/checklist)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

Design the answer-write path when the database commit succeeds but the response is lost. Explain operation identity, owner isolation, replay behavior, changed payloads and how optional feedback remains independent.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Commit the answer and owner-scoped receipt atomically; retry the same operation ID and semantics to recover its result. Reject changed semantics, authorize every read and keep optional feedback behind a durable separate boundary. Validate with crash/replay and two-account cases.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: http, outbox, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

At a stated peak of 1000 writes/second and 2 KB of answer payload per write, what is the payload-only ingress estimate using decimal units?

- `c2`: 2 GB/s
- `c1`: 2 MB/s
- `c3`: 500 KB/s

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: 2 MB/s

Feedback: 1000 × 2 KB = 2000 KB/s = 2 MB/s. Protocol, indexes, replication and retention need separate estimates.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: http, outbox, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

The requirement is one logical saved answer per owner/operation ID despite lost responses. Select supported design decisions.

- `c2`: Reject reuse of an operation ID with changed request semantics.
- `c1`: Commit the answer and its operation receipt in the same local transaction.
- `c3`: Report saved before starting any persistence work.
- `c4`: Put the operation ID only in a process-local cache and assume reboot is harmless.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Commit the answer and its operation receipt in the same local transaction. | Reject reuse of an operation ID with changed request semantics.

Feedback: The durable invariant must survive process loss and ambiguous delivery; a response label or volatile cache is insufficient.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: http, outbox, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

Use this design-review procedure: define requirements, estimate the workload, place durable boundaries, then exercise failure cases.

- `c1`: State ownership, durability and retry requirements.
- `c3`: Choose data ownership and atomic commit boundaries.
- `c2`: Estimate peak rate, payload and retention with units.
- `c4`: Test crash, duplicate, conflict and cross-owner cases.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: State ownership, durability and retry requirements. → Estimate peak rate, payload and retention with units. → Choose data ownership and atomic commit boundaries. → Test crash, duplicate, conflict and cross-owner cases.

Feedback: Components should serve explicit requirements, and failure evidence must test the claimed guarantees.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: http, outbox, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match a failure point with its expected recovery under this design.

- `c2`: Response lost after commit
- `c1`: Crash before the transaction commits
- `c3`: Feedback provider unavailable
- `r3`: Keep the saved answer and expose feedback as unavailable/pending.
- `r1`: Retry may create the answer because no committed receipt exists.
- `r2`: Replay the same operation to recover the committed result.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Crash before the transaction commits: Retry may create the answer because no committed receipt exists. | Response lost after commit: Replay the same operation to recover the committed result. | Feedback provider unavailable: Keep the saved answer and expose feedback as unavailable/pending.

Feedback: The saved-answer contract and optional feedback have distinct authority and failure boundaries.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: http, outbox, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The service claims success means a durable answer and retry receipt exist together. Identify the boundary violation.

```text
send HTTP 200 Saved;
insert answer;
commit answer;
insert operation receipt;
commit receipt;
```

- `c1`: Success is sent before persistence, and answer/receipt can be split by a crash.
- `c3`: A process crash is unable to occur between two commits.
- `c2`: An HTTP response automatically joins future commits into one transaction.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: Success is sent before persistence, and answer/receipt can be split by a crash.

Feedback: Persist the answer and receipt atomically before acknowledging success; test both lost-response replay and a changed-payload conflict.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: http, outbox, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `http`: [HTTP method semantics](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2); RFC 9110; checked 2026-11-16. HTTP semantics do not replace a durable application-level operation contract.
- `outbox`: [Transactional outbox pattern](https://docs.aws.amazon.com/prescriptive-guidance/latest/cloud-design-patterns/transactional-outbox.html); AWS Prescriptive Guidance; checked 2026-11-16. Atomic local intent and duplicate-tolerant relay/consumer behavior address separate failure windows.
- `performance`: [Performance efficiency design checklist](https://learn.microsoft.com/en-us/azure/well-architected/performance-efficiency/checklist); Azure Well-Architected guidance; checked 2026-11-16. Design starts with explicit requirements and validation against workload evidence.
