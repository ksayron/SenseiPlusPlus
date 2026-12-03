# Performance evidence, traces and service objectives

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-performance-observability` · revision 1 · en · Advanced

## Performance evidence, traces and service objectives

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Measure a workload before optimizing.
- Distinguish logs, metrics and traces.
- Use latency distributions and saturation to investigate regressions.

Start with a user-visible objective and a defined workload. A latency number is meaningful only with its operation, input size, load and measurement window. Averages can hide a slow tail. Track suitable percentiles together with throughput, errors and resource saturation; a faster average is not an improvement if important requests now time out.

Metrics summarize behavior over time; logs describe selected events; traces connect spans along an operation across components. A request trace can show whether time was spent in a database call, a dependency wait or application code. Correlate signals without putting secrets or unbounded user identifiers into metric labels. Instrumentation adds cost and needs its own retention and privacy choices.

Form a hypothesis, collect evidence and change one relevant factor. An index, allocation reduction or concurrency limit addresses different bottlenecks. Use representative before/after runs and check correctness as well as speed. In a stable flow, average in-flight work is arrival/completion rate times average time in the system; specify units and avoid extrapolating this estimate into a guarantee under overload.

## Work through an example

```csharp
Given a stable flow of 200 requests/second
and mean time in the system of 0.25 seconds,
mean requests in flight ≈ 200 × 0.25 = 50.
This estimates concurrency, not a safe queue-size limit.
```

## Try it beyond the quiz

Record one slow request trace, identify a hypothesis, and run a controlled experiment. Report p50/p95, throughput, errors and saturation for the same workload; explain what the experiment cannot establish.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [.NET observability with OpenTelemetry](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/observability-with-otel)

- [Performance efficiency design checklist](https://learn.microsoft.com/en-us/azure/well-architected/performance-efficiency/checklist)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

Mean latency improves while p99 and timeout rate worsen. Explain why declaring a universal performance improvement would be misleading.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The distribution and user objective matter. Tail-sensitive users can be worse off despite a better mean; compare equivalent workloads, errors, saturation and the relevant latency objective.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: otel, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

Assume a stable flow with 100 requests per second and mean end-to-end time 0.2 seconds. What is the estimated mean number in flight?

- `c3`: 0.002
- `c2`: 500
- `c1`: 20

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: 20

Feedback: Rate times time gives 100 × 0.2 = 20 requests in flight; this is an average under the stated stable-flow assumption.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: otel, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all useful conclusions.

- `c4`: User IDs are always safe as unbounded metric labels.
- `c1`: A trace can connect a slow request to a downstream span.
- `c3`: A better mean proves every latency percentile improved.
- `c2`: Equivalent workloads are needed for a meaningful before/after comparison.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A trace can connect a slow request to a downstream span. | Equivalent workloads are needed for a meaningful before/after comparison.

Feedback: Different signals answer different questions, and instrumentation must also control cardinality and sensitive data.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: otel, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

Use the following experiment protocol without skipping its baseline.

- `c3`: Apply one relevant change.
- `c2`: Measure a baseline and form a bottleneck hypothesis.
- `c4`: Repeat the comparable run and check performance plus correctness.
- `c1`: Define the workload and user-visible performance objective.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Define the workload and user-visible performance objective. → Measure a baseline and form a bottleneck hypothesis. → Apply one relevant change. → Repeat the comparable run and check performance plus correctness.

Feedback: A controlled comparison makes the result interpretable; changing the workload at the same time weakens it.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: otel, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each signal to its most direct use.

- `c2`: Trace
- `c1`: Metric
- `c3`: Log event
- `r2`: Connect timed spans along one operation.
- `r1`: Summarize a measured behavior over a time window.
- `r3`: Record selected details of a particular occurrence.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Metric: Summarize a measured behavior over a time window. | Trace: Connect timed spans along one operation. | Log event: Record selected details of a particular occurrence.

Feedback: Use correlated signals instead of treating any single one as complete evidence.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: otel, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

Each request gets a new arbitrary request ID. The team adds it as a time-series metric label. Identify the risk.

```csharp
requestLatency.Record(elapsedMs,
    new KeyValuePair<string, object?>("request_id", requestId));
```

- `c3`: Metric labels automatically redact all private values.
- `c1`: Unbounded IDs create an excessive number of metric series.
- `c2`: A histogram cannot record elapsed time.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: Unbounded IDs create an excessive number of metric series.

Feedback: Keep bounded dimensions in metrics; use an appropriate trace/log correlation mechanism for individual requests.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: otel, performance.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `otel`: [.NET observability with OpenTelemetry](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/observability-with-otel); .NET 10 / C# 14 learning target; checked 2026-11-16. Logs, metrics and distributed traces provide complementary operational signals.
- `performance`: [Performance efficiency design checklist](https://learn.microsoft.com/en-us/azure/well-architected/performance-efficiency/checklist); Azure Well-Architected guidance; checked 2026-11-16. Define performance requirements and validate changes against representative workloads.
