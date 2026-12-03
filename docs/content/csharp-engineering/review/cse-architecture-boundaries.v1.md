# Modular boundaries before distributed deployment

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-architecture-boundaries` · revision 1 · en · Advanced

## Modular boundaries before distributed deployment

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Identify domain and data ownership boundaries.
- Weigh modular monolith and service extraction costs.
- Record an architectural decision with a reversal trigger.

A module boundary makes responsibilities and dependencies explicit. Its value comes from rules that keep callers from reaching into another module's internals, not just from separate folders. Own data changes through the responsible module's contract. A shared deployment can still have well-defined boundaries and local transactions.

Independent services add deployment autonomy but introduce network failure, version compatibility, tracing and cross-service consistency work. A small team with a strongly transactional workflow may benefit from a modular monolith first. A measured need for independent scaling or release ownership can justify extraction later. The decision depends on constraints; neither 'microservices everywhere' nor 'one process forever' is a universal answer.

Write a short architecture decision record: the problem, constraints, considered options, chosen trade-off and the evidence that would trigger reconsideration. Before extraction, identify the owner of each durable fact, the contract version, timeouts and the failure/retry semantics. Shared database writes across supposedly independent services can preserve tight coupling while adding network complexity.

## Work through an example

```csharp
Decision: keep Orders and Inventory as modules initially.
Constraint: one small team; local stock/order invariant.
Trade-off: shared deployment, simpler local coordination.
Revisit: measured independent scaling or ownership need.
```

## Try it beyond the quiz

Draw boundaries for a small order application. Name the owner of order and inventory facts. Write a one-page decision comparing one deployment with service extraction, including failure costs and a specific revisit signal.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Microservices architecture style](https://learn.microsoft.com/en-us/azure/architecture/guide/architecture-styles/microservices)

- [Official .NET eShop reference application](https://github.com/dotnet/eShop)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A team proposes six services because six folders already exist. Explain the missing evidence before paying for distributed boundaries.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Folders are not an ownership/scaling requirement. Identify domain contracts, data authority, release ownership and measurable needs; assess network failures and consistency costs against a modular single deployment.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: microservices, eshop.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

Orders calls a separately deployed Inventory service. Inventory is unavailable during a request. Which new concern must Orders handle?

- `c3`: Removal of all contract-versioning work.
- `c1`: Partial failure across the network boundary.
- `c2`: Guaranteed atomic rollback of every service.

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: Partial failure across the network boundary.

Feedback: A remote dependency can fail independently. Define timeout, failure and consistency behavior rather than assuming an in-process call.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: microservices, eshop.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported architectural statements.

- `c4`: Sharing every service's tables guarantees deployment independence.
- `c1`: A modular monolith can enforce explicit module contracts.
- `c2`: Service extraction needs a plan for remote failures and data ownership.
- `c3`: More deployment units automatically increase maintainability.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A modular monolith can enforce explicit module contracts. | Service extraction needs a plan for remote failures and data ownership.

Feedback: Boundaries and operational autonomy need concrete enforcement and suitable constraints.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: microservices, eshop.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

Use this decision procedure: establish the problem, compare alternatives, record the choice, then validate its consequences.

- `c4`: Validate the decision against observed behavior.
- `c2`: Compare a modular deployment with the proposed extraction.
- `c3`: Record the chosen trade-off and revisit trigger.
- `c1`: State the constraints and ownership problem.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: State the constraints and ownership problem. → Compare a modular deployment with the proposed extraction. → Record the chosen trade-off and revisit trigger. → Validate the decision against observed behavior.

Feedback: The choice should follow the constraints and remain reviewable when evidence changes.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: microservices, eshop.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each concept to its role.

- `c3`: Extraction trigger
- `c2`: Decision record
- `c1`: Module contract
- `r3`: Evidence that warrants reconsidering a deployment boundary.
- `r1`: Define the supported interaction across a responsibility boundary.
- `r2`: Preserve the reasoning and trade-offs behind a choice.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Module contract: Define the supported interaction across a responsibility boundary. | Decision record: Preserve the reasoning and trade-offs behind a choice. | Extraction trigger: Evidence that warrants reconsidering a deployment boundary.

Feedback: A decision is stronger when its contract, reasoning and reconsideration criteria are explicit.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: microservices, eshop.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

Services claim to own their data independently. Identify the coupling in this cross-service workflow.

```csharp
OrdersService:
  UPDATE inventory_service.stock SET remaining = remaining - 1;
  INSERT INTO orders_service.orders ...;
```

- `c3`: Different schema names automatically provide independent contracts.
- `c2`: A network boundary prevents SQL from changing state.
- `c1`: Orders writes another service's private storage directly.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: Orders writes another service's private storage directly.

Feedback: Direct cross-owner table writes couple schema and invariants; use an intentional contract or retain an honestly shared module boundary.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: microservices, eshop.

Accepted alternatives: Other justified designs may be valid when assumptions change; the objective key applies only to this stated case.

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `microservices`: [Microservices architecture style](https://learn.microsoft.com/en-us/azure/architecture/guide/architecture-styles/microservices); Azure Architecture Center; checked 2026-11-16. Independent services introduce operational and consistency trade-offs.
- `eshop`: [Official .NET eShop reference application](https://github.com/dotnet/eShop); .NET eShop, repository checked 2026-11-16; checked 2026-11-16. A reference application provides implementation examples to inspect, not a mandatory architecture.
