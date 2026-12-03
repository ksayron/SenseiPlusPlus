# Caching, capacity and scaling trade-offs

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-caching-scale` · revision 1 · en · Advanced

## Caching, capacity and scaling trade-offs

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Trace a cache-aside read and write.
- Explain stale data and cache outage amplification.
- Choose scale and partitioning from workload evidence.

Cache-aside first checks a cache; on a miss the application loads from the authoritative store and populates the cache. This can reduce repeated read cost when the workload has useful reuse. The cache is another copy of data, so expiration and invalidation need a policy. A successful database update does not itself remove old cached values.

On a write, update the authoritative store and invalidate the cached entry according to the chosen policy. Races can still repopulate stale values, so this basic pattern is not a linearizability guarantee. State the tolerated staleness and choose stronger mechanisms if the business invariant requires them. Authorization and cache-key scope matter too: private records must not become shared responses across users.

A cache outage can shift traffic onto the database. If that store cannot absorb the full demand, fallback can amplify the incident. Use measured capacity, bounded admission and an explicit degradation plan. Horizontal replicas help only when work and state can actually be distributed. Sharding divides data ownership but adds routing, hot-key and cross-shard coordination concerns.

## Work through an example

```text
Read(key): cache hit → return cached value
           cache miss → load authoritative value → cache → return
Write(key): commit authoritative update → invalidate key
A stale-repopulation race still needs an explicit policy.
```

## Try it beyond the quiz

Build a tiny cache-aside read path with a fake clock or explicit expiry. Demonstrate a stale read and simulate complete cache failure. Measure the resulting database demand before claiming the fallback is safe.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Cache-Aside pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/cache-aside)

- [Sharding pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/sharding)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A cache handles 90% of reads. Explain why falling back to the database for every read during an outage can still break the service.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Database demand can rise from 10% to 100% of reads, about ten times its previous read load. Verify spare capacity, bound admission and define degradation; cache fallback alone is not a resilience guarantee.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: cache, shards.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

The cache stores price=10 without expiry. A writer updates only the database to price=12. No invalidation occurs. What does the next cache hit return?

- `c2`: 12
- `c3`: A guaranteed conflict response.
- `c1`: 10

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: 10

Feedback: The cached copy remains 10 under the stated policy. Updating the authoritative store does not automatically update a separate cache.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: cache, shards.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c1`: Caching creates another copy whose freshness needs a policy.
- `c2`: A hot shard can limit gains from adding other shards.
- `c3`: Cache-aside guarantees linearizable reads under every interleaving.
- `c4`: A cache outage cannot increase database load.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Caching creates another copy whose freshness needs a policy. | A hot shard can limit gains from adding other shards.

Feedback: Copies and partitions create consistency and load-distribution trade-offs.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: cache, shards.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

A request misses an initially empty cache. Order this stated cache-aside read path.

- `c3`: Populate the cache with the loaded value.
- `c4`: Return that value to the caller.
- `c1`: Look up the cache key and observe the miss.
- `c2`: Load the value from the authoritative store.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Look up the cache key and observe the miss. → Load the value from the authoritative store. → Populate the cache with the loaded value. → Return that value to the caller.

Feedback: Other policies exist; this question checks the declared miss path, not a universal caching protocol.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: cache, shards.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each problem to its meaning.

- `c2`: Hot shard
- `c1`: Stale cache entry
- `c3`: Cache stampede
- `r3`: Many misses trigger overlapping origin work.
- `r2`: One partition receives disproportionate load.
- `r1`: A cached copy lags behind the authoritative value.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Stale cache entry: A cached copy lags behind the authoritative value. | Hot shard: One partition receives disproportionate load. | Cache stampede: Many misses trigger overlapping origin work.

Feedback: Freshness, partition skew and concurrent misses require different mitigations.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: cache, shards.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

Requirement: after a price write, invalidate the corresponding cache entry. Find the omission in this exact policy.

```text
write price=12 to database;
commit;
return success; // cached price=10 is left untouched
```

- `c2`: Committing the database automatically deletes external cache keys.
- `c1`: The old cached value is not invalidated after the committed write.
- `c3`: All cache misses prove the database is unavailable.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The old cached value is not invalidated after the committed write.

Feedback: Invalidate the key under the stated policy; then separately analyze races and the tolerated stale-read window.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: cache, shards.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `cache`: [Cache-Aside pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/cache-aside); Azure Architecture Center; checked 2026-11-16. Cache-aside trades read reuse against invalidation and stale-copy behavior.
- `shards`: [Sharding pattern](https://learn.microsoft.com/en-us/azure/architecture/patterns/sharding); Azure Architecture Center; checked 2026-11-16. Partitioning adds routing, skew and cross-shard design concerns.
