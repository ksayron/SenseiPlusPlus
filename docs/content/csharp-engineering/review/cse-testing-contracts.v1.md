# Tests that protect behavior and failure boundaries

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-testing-contracts` · revision 1 · en · Intermediate

## Tests that protect behavior and failure boundaries

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Choose unit, database integration and browser tests by risk.
- Check observable outcomes instead of implementation trivia.
- Make a failed test reproducible and informative.

A test should state an observable contract and fail when that contract is broken. Arrange the starting state, perform the action, and assert the result that matters. A test that only repeats the implementation's formula can agree with the same mistake. Include boundaries and a realistic failure: an empty input, duplicate submission, rejected state transition or dependency error.

A unit test isolates a small deterministic behavior. Integration tests exercise a real boundary such as PostgreSQL transactions, constraints or serialization. Replacing PostgreSQL with an in-memory collection cannot establish its locking or transaction semantics. A few browser journeys verify the user can complete a task across rendering, input, requests and persistence; they need not cover every domain branch.

Control time and external dependencies where possible. Fixed delays can make a test slow and flaky; prefer waiting for the observable condition with a bounded timeout. Preserve meaningful diagnostics and use isolated accounts/databases. A test that passes only when run alone still needs investigation: shared state, ordering, resource pressure or cleanup may be the cause.

## Work through an example

```csharp
[Fact]
public void Rejects_negative_quantity()
{
    Assert.Throws<ArgumentOutOfRangeException>(
        () => new Quantity(-1));
}
```

## Try it beyond the quiz

Choose one failure that would harm a learner, such as submitting an answer twice. Write a pure rule test where appropriate, then a PostgreSQL integration check for the persisted duplicate boundary. Explain why a UI snapshot alone cannot prove it.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [.NET unit testing best practices](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices)

- [EF Core testing strategy](https://learn.microsoft.com/en-us/ef/core/testing/choosing-a-testing-strategy)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

An in-memory test passes for a duplicate order insert. Explain why that does not prove the PostgreSQL uniqueness and concurrent-retry behavior.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The test double may not implement the real unique constraint, transactions or races. Exercise the actual provider and inspect final durable rows under repeated/concurrent requests.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: tests, database-tests.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

A test asserts that a method returned 200 but never checks the database. A regression returns 200 without saving. What happens to this test?

- `c2`: It can still pass while persistence is broken.
- `c1`: It necessarily fails.
- `c3`: The assertion automatically inspects all database rows.

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: It can still pass while persistence is broken.

Feedback: The checked response can remain unchanged; durable state is outside the test's existing assertions.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: tests, database-tests.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all useful testing choices.

- `c4`: Treat a solitary passing rerun as proof that shared-state flakiness is solved.
- `c3`: Replace every condition wait with a longer fixed sleep.
- `c1`: Use real PostgreSQL to verify its concurrency behavior.
- `c2`: Assert the saved operation's observable outcome.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Use real PostgreSQL to verify its concurrency behavior. | Assert the saved operation's observable outcome.

Feedback: Meaningful boundary coverage and condition-based waiting provide stronger evidence than timing guesses or isolated luck.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: tests, database-tests.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

Use the Arrange–Act–Assert procedure, then check that the test detects the targeted regression.

- `c4`: Verify the test fails when the targeted behavior is deliberately broken.
- `c1`: Arrange the relevant starting state.
- `c2`: Act through the behavior being tested.
- `c3`: Assert the required observable result.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Arrange the relevant starting state. → Act through the behavior being tested. → Assert the required observable result. → Verify the test fails when the targeted behavior is deliberately broken.

Feedback: A test's sensitivity matters: a passing test that cannot detect the regression provides weak protection.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: tests, database-tests.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each risk to the most direct test boundary.

- `c3`: Typing, saving and reopening an answer
- `c1`: Pure input validation rule
- `c2`: PostgreSQL unique constraint under competing writes
- `r3`: A browser journey.
- `r1`: A focused unit test.
- `r2`: A real database integration test.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Pure input validation rule: A focused unit test. | PostgreSQL unique constraint under competing writes: A real database integration test. | Typing, saving and reopening an answer: A browser journey.

Feedback: Choose the smallest boundary that can actually demonstrate the requirement.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: tests, database-tests.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The contract is that an answer is durable after success. Identify the missing evidence.

```csharp
var response = await client.PostAsJsonAsync("/answers", answer);
Assert.Equal(HttpStatusCode.OK, response.StatusCode);
```

- `c1`: The test never verifies the saved answer or its later retrieval.
- `c3`: A successful HTTP status proves durable commit on its own.
- `c2`: HTTP status assertions are illegal in integration tests.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The test never verifies the saved answer or its later retrieval.

Feedback: Check durable state through a subsequent read or the appropriate database boundary; the response status alone is insufficient.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: tests, database-tests.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `tests`: [.NET unit testing best practices](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices); .NET 10 / C# 14 learning target; checked 2026-11-16. Tests should be readable, isolated and focused on meaningful behavior.
- `database-tests`: [EF Core testing strategy](https://learn.microsoft.com/en-us/ef/core/testing/choosing-a-testing-strategy); .NET 10 / C# 14 learning target; checked 2026-11-16. Database test doubles have important differences from the production provider.
