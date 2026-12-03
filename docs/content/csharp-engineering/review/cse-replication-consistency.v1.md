# Replication, quorums and consensus boundaries

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-replication-consistency` · revision 1 · en · Advanced

## Replication, quorums and consensus boundaries

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Explain stale reads from asynchronous replicas.
- Calculate a majority and reason about partitions.
- Avoid treating quorum overlap as a complete consistency proof.

Replication keeps copies of state on multiple nodes, but the timing and read protocol define what clients observe. An asynchronous follower can lag a committed primary update. Routing a read to it may therefore violate an application's immediate read-your-write expectation. State which observations the product requires and choose a routing or consistency mechanism that supports them.

A majority of five voting nodes is three. Majority-based consensus uses intersecting voting sets together with protocol rules for terms, log state and durable votes. A node timeout is suspicion of failure, not proof that the old leader has disappeared. Network partitions can leave healthy nodes unable to communicate; fencing and protocol rules prevent conflicting authorities from being accepted.

In a partition, a system promising linearizable operations cannot also guarantee that every request reaching every isolated nonfailed node completes successfully. This is a specific availability/consistency tension, not a slogan to choose two features in every situation. Quorum arithmetic is only one part of a protocol; overlapping sets alone do not prove arbitrary reads and writes are linearizable. Failure models, version rules and read paths matter.

## Work through an example

```text
Five voters: A B C | D E (network partition)
A,B,C form a majority; D,E do not.
A follower can be healthy and still unable to form a majority.
A timeout alone does not prove an old leader is dead.
```

## Try it beyond the quiz

Draw a five-voter partition and identify which side can form a majority. Trace a write followed by a read from a lagging replica. Explain the observed staleness and the additional assumptions needed for a stronger read contract.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Raft consensus paper](https://raft.github.io/raft.pdf)

- [PostgreSQL warm standby and replication](https://www.postgresql.org/docs/18/warm-standby.html)

- [Consistency, availability and partition tolerance](https://users.ece.cmu.edu/~adrian/731-sp04/readings/GL-cap.pdf)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A user saves a setting through the primary, then reads an older value from an asynchronous follower. Explain why this does not by itself mean the write was lost.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The follower may lag a durable primary commit. Inspect the required read-your-write contract and routing; distinguish stale observation from actual data loss and account for failover durability separately.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: raft, replication, cap.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

A five-voter majority-based group splits into sides of three and two, with no communication across the split. Which side can form a majority?

- `c3`: Only the two-voter side.
- `c1`: Only the three-voter side.
- `c2`: Both sides because all nodes are alive.

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: Only the three-voter side.

Feedback: A majority requires at least three of five voters. Being healthy does not restore missing communication.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: raft, replication, cap.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c4`: A two-node minority of five can form a majority by waiting longer.
- `c2`: A timeout can be caused by delay rather than a dead peer.
- `c1`: An asynchronous replica may return a value older than the latest primary commit.
- `c3`: Any overlapping read/write quorums prove every protocol linearizable.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: An asynchronous replica may return a value older than the latest primary commit. | A timeout can be caused by delay rather than a dead peer.

Feedback: Replica lag, failure suspicion and quorum sizes must be analyzed with the actual protocol.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: raft, replication, cap.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

This simplified successful log-replication path begins with a leader that already satisfies the protocol's election rules. The new entry is from its current term. Order the stated steps.

- `c4`: Apply the committed entry to the state machine.
- `c2`: Replicate the entry to followers.
- `c3`: Establish that the protocol's majority commit condition is met.
- `c1`: Append the proposed entry to the leader's log.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Append the proposed entry to the leader's log. → Replicate the entry to followers. → Establish that the protocol's majority commit condition is met. → Apply the committed entry to the state machine.

Feedback: The simplification assumes valid election/log rules; it is not an implementation of the full consensus protocol.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: raft, replication, cap.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each observation to its meaning.

- `c3`: Majority quorum
- `c2`: Network partition
- `c1`: Replica lag
- `r3`: More than half of the voting members.
- `r1`: A copy has not yet applied some primary changes.
- `r2`: Some nodes cannot communicate across a split.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Replica lag: A copy has not yet applied some primary changes. | Network partition: Some nodes cannot communicate across a split. | Majority quorum: More than half of the voting members.

Feedback: These terms describe different state and communication conditions.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: raft, replication, cap.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The group has five fixed voters and requires a majority for writes. Find the invalid policy.

```text
if only two voters are reachable:
    declare a majority anyway;
    accept a new write as committed;
```

- `c1`: Two of five is not a majority, so the required commit condition is not met.
- `c2`: All network timeouts prove a node has permanently failed.
- `c3`: A minority becomes a majority simply by changing a local label.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: Two of five is not a majority, so the required commit condition is not met.

Feedback: Membership and quorum rules cannot be replaced by a local declaration without violating the stated protocol.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: raft, replication, cap.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `raft`: [Raft consensus paper](https://raft.github.io/raft.pdf); Ongaro and Ousterhout, extended Raft paper; checked 2026-11-16. Majorities work with election, log and safety rules; timeout is not proof of failure.
- `replication`: [PostgreSQL warm standby and replication](https://www.postgresql.org/docs/18/warm-standby.html); PostgreSQL 18; checked 2026-11-16. Asynchronous replication permits a lag between primary and standby state.
- `cap`: [Consistency, availability and partition tolerance](https://users.ece.cmu.edu/~adrian/731-sp04/readings/GL-cap.pdf); Gilbert and Lynch, 2002; checked 2026-11-16. Under the stated asynchronous partition model, atomic consistency and universal availability cannot both be guaranteed.
