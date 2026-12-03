# Security boundaries: identity, ownership and browser requests

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-authorization-security` · revision 1 · en · Intermediate

## Security boundaries: identity, ownership and browser requests

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Authorize access to the actual resource.
- Keep identity derived from verified authentication.
- Distinguish authentication, CSRF defense and secret handling.

Authentication establishes an identity; authorization checks what that identity may do. A signed-in user is not automatically entitled to every object whose ID they can guess. Load private data through an owner/permission boundary and verify the specific action before returning or changing it. Never let an untrusted request header choose the owner whose privileges the server assumes.

Browsers can attach cookies automatically. A cookie-authenticated state-changing endpoint therefore needs the application's request-forgery defense, such as validated antiforgery tokens and the chosen origin policy. CORS is not a replacement for resource authorization or a complete CSRF strategy. Choose session and token settings deliberately, and distinguish browser cookie flows from explicitly attached native bearer credentials.

Keep secrets out of source control, returned errors and routine logs. Use supported password-hashing and authentication components rather than a new hash scheme. Validation at the boundary does not replace authorization at the resource. Test with two different accounts: direct IDs, search and nested references can each accidentally expose another owner's data.

## Work through an example

```csharp
var document = await db.Documents.SingleOrDefaultAsync(
    x => x.Id == id && x.OwnerId == currentOwner.Id, ct);
return document is null ? Results.NotFound() : Results.Ok(document);
```

## Try it beyond the quiz

Create two local accounts and a private record for each. Verify that changing a record ID, owner header or search filter cannot cross the boundary. Inspect logs for accidental credentials without printing real secrets.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [ASP.NET Core resource-based authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based?view=aspnetcore-10.0)

- [ASP.NET Core antiforgery](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

An authenticated endpoint accepts X-Owner-Id and loads that owner's private records without a permission check. Explain the trust-boundary error and a two-account regression case.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The caller-controlled header is not verified identity. Derive the owner from authenticated claims and apply resource permissions; user A must not read user B's record even with its exact ID and an altered header.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: resources, csrf.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

A query requires both the requested ID and currentOwner.Id. User A requests the ID of B's private document. No sharing grants exist. What should this query return?

- `c1`: B's document because the ID is known.
- `c2`: No matching document in A's ownership scope.
- `c3`: A new login identity for B.

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: No matching document in A's ownership scope.

Feedback: Both predicates must hold; knowing another owner's ID does not grant access.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: resources, csrf.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported security statements.

- `c3`: CORS replaces every ownership check.
- `c4`: A caller-supplied owner ID proves ownership.
- `c2`: Sensitive tokens should be excluded from routine logs.
- `c1`: Resource permission checks are needed beyond identifying the caller.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Resource permission checks are needed beyond identifying the caller. | Sensitive tokens should be excluded from routine logs.

Feedback: Identity, authorization, browser request defenses and secret handling are distinct boundaries.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: resources, csrf.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

The mutation requires verified identity, valid browser-request protection and resource permission before commit. Use this explicitly chosen procedure.

- `c3`: Authorize the caller against the loaded resource.
- `c2`: Validate the configured antiforgery protection for this cookie mutation.
- `c1`: Authenticate the request.
- `c4`: Validate and commit the permitted update.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Authenticate the request. → Validate the configured antiforgery protection for this cookie mutation. → Authorize the caller against the loaded resource. → Validate and commit the permitted update.

Feedback: Several middleware arrangements can be correct; this question checks the stated dependency order before mutation.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: resources, csrf.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match the mechanism to the threat it addresses here.

- `c2`: Antiforgery validation
- `c1`: Resource authorization
- `c3`: Secret-safe logging
- `r1`: A signed-in caller accessing another person's private record.
- `r2`: A forged browser mutation using ambient cookies.
- `r3`: Credential disclosure through operational output.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Resource authorization: A signed-in caller accessing another person's private record. | Antiforgery validation: A forged browser mutation using ambient cookies. | Secret-safe logging: Credential disclosure through operational output.

Feedback: One security mechanism does not replace the others.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: resources, csrf.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The principal is already authenticated. There are no sharing grants. Find the authorization defect.

```csharp
app.MapGet("/documents/{id}", async (Guid id, Db db) =>
    await db.Documents.FindAsync(id)).RequireAuthorization();
```

- `c2`: RequireAuthorization automatically filters every database query by owner.
- `c3`: An unguessable ID is sufficient authorization.
- `c1`: The endpoint lacks a resource ownership/permission check.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The endpoint lacks a resource ownership/permission check.

Feedback: RequireAuthorization protects entry to the endpoint; the query still needs the private-resource boundary.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: resources, csrf.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `resources`: [ASP.NET Core resource-based authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based?view=aspnetcore-10.0); .NET 10 / C# 14 learning target; checked 2026-11-16. Authorization must consider the resource and requested action.
- `csrf`: [ASP.NET Core antiforgery](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0); .NET 10 / C# 14 learning target; checked 2026-11-16. Cookie-authenticated browser mutations need deliberate request-forgery defenses.
