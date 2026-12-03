# HTTP APIs, middleware and request contracts

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-http-api` · revision 1 · en · Intermediate

## HTTP APIs, middleware and request contracts

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Trace an ASP.NET Core request pipeline.
- Distinguish HTTP method semantics from application guarantees.
- Validate input and return explicit outcomes.

An HTTP request carries a method, target, headers and possibly a body. The server's contract describes accepted inputs, status outcomes and side effects. GET is intended to be safe; idempotence concerns the intended effect of repeating a request, not whether every response is byte-identical. A POST operation can support an application-level idempotency key, but POST alone does not provide that guarantee.

ASP.NET Core composes middleware around downstream work. A component can run before and after its next delegate or short-circuit without invoking it. Order therefore affects exception handling, authentication and authorization. Authentication identifies a caller; authorization decides whether that caller may perform the action. An endpoint still needs resource-level checks for a particular private object.

Validate external inputs before applying business changes and return distinguishable outcomes for malformed input, missing authentication, forbidden actions and conflicts. Do not use GET to perform a destructive state change. Cancellation tokens can stop cooperating request work, but clients losing a response still need a way to reconcile committed operations. Keep the operation identity across retries when the contract requires deduplication.

## Work through an example

```csharp
app.Use(async (context, next) =>
{
    Console.Write("A");
    await next(context);
    Console.Write("C");
});
app.Run(context => { Console.Write("B"); return Task.CompletedTask; });
```

## Try it beyond the quiz

Build a small API with validation and a not-found response. Log a harmless request correlation ID. Trace middleware before/after an endpoint, then verify a short-circuit prevents the endpoint from running.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [ASP.NET Core middleware](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/?view=aspnetcore-10.0)

- [HTTP semantics: safe and idempotent methods](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A client retries a POST after losing the response. Explain the evidence required before claiming only one order will exist.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The server needs an explicit deduplication contract using a stable operation key, matching request semantics and a durable result boundary. HTTP POST and local cancellation alone do not ensure it.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: middleware, http.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

For one request, middleware writes A, awaits the endpoint, then writes C. The endpoint writes B and completes successfully. What is the output order?

- `c3`: BAC
- `c2`: ACB
- `c1`: ABC

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: ABC

Feedback: The middleware runs before downstream work and resumes after it completes: A, B, then C.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: middleware, http.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c4`: Every retried POST is deduplicated by HTTP automatically.
- `c2`: Authentication and authorization answer different questions.
- `c3`: A GET endpoint is an appropriate default for deleting an order.
- `c1`: Middleware can finish a response without calling the next component.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Middleware can finish a response without calling the next component. | Authentication and authorization answer different questions.

Feedback: The pipeline can short-circuit; method semantics and application deduplication need deliberate contracts.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: middleware, http.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

This private update requires a known caller and an object-level permission decision before mutation. Order the stated steps.

- `c4`: Validate and commit the permitted change.
- `c2`: Load the resource through the intended ownership boundary.
- `c1`: Authenticate the caller.
- `c3`: Authorize the requested update on that resource.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Authenticate the caller. → Load the resource through the intended ownership boundary. → Authorize the requested update on that resource. → Validate and commit the permitted change.

Feedback: A mutation must not occur before the applicable permission decision.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: middleware, http.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each HTTP outcome to this API's stated contract.

- `c3`: 409
- `c2`: 401
- `c1`: 400
- `r1`: Malformed request input.
- `r2`: Authentication is required or invalid.
- `r3`: A conflict with the resource's current state.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: 400: Malformed request input. | 401: Authentication is required or invalid. | 409: A conflict with the resource's current state.

Feedback: These meanings help callers distinguish validation, authentication and domain-state conflicts.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: middleware, http.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The endpoint is a public link that crawlers or prefetchers can visit. Find the method-contract problem.

```csharp
app.MapGet("/orders/{id}/delete", async (int id, Store db) =>
{
    await db.DeleteOrder(id);
    return Results.Ok();
});
```

- `c2`: Returning Ok automatically rolls the delete back.
- `c3`: Route parameters cannot contain identifiers.
- `c1`: GET performs a destructive state change despite its safe-method semantics.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: GET performs a destructive state change despite its safe-method semantics.

Feedback: Use an explicit state-changing method and the appropriate authentication, authorization and request-forgery defenses.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: middleware, http.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `middleware`: [ASP.NET Core middleware](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/?view=aspnetcore-10.0); .NET 10 / C# 14 learning target; checked 2026-11-16. Middleware ordering and next control request execution and short-circuiting.
- `http`: [HTTP semantics: safe and idempotent methods](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.2); RFC 9110; checked 2026-11-16. Safety and idempotence describe intended method semantics, not a universal delivery guarantee.
