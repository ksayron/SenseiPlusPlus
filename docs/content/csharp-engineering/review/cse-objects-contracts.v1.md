# Objects, interfaces and generic contracts

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-objects-contracts` · revision 1 · en · Beginner

## Objects, interfaces and generic contracts

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Hide state behind operations that protect invariants.
- Use interfaces for behavior contracts.
- Read a generic type without erasing its type safety.

An object combines state and behavior. Encapsulation lets a type keep its representation private and expose operations that preserve its rules. A bank account that exposes a public writable balance cannot protect an overdraft invariant merely by offering a safe Withdraw method alongside it. Start by specifying which states are valid and ensure every public operation respects them.

An interface describes operations a caller can depend on. A caller typed as an interface can invoke an implementation's behavior without knowing its concrete storage details. This is useful for replacing an external dependency in a test, but creating an interface for every class is not a goal by itself. Inheritance is appropriate when derived instances can honor the base contract, not simply when two classes share some lines.

A generic type or method takes a type parameter. List<int> and List<string> keep element operations type checked without casting every item from object. Constraints state what operations the generic implementation may rely on. A generic repository is not automatically a good domain boundary; the abstraction must still describe the operations the application actually needs.

## Work through an example

```csharp
interface IPriceRule { decimal Apply(decimal amount); }
sealed class NoDiscount : IPriceRule
{
    public decimal Apply(decimal amount) => amount;
}
IPriceRule rule = new NoDiscount();
Console.WriteLine(rule.Apply(12m));
```

## Try it beyond the quiz

Implement a small quantity type whose public operations reject negative quantities. Add two implementations of a price-rule interface and test both through the interface. List the invariant each operation preserves.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [Object-oriented techniques in C#](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/object-oriented/)

- [Generic types and methods](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/types/generics)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A class exposes a public Balance setter and a Withdraw method that rejects overdrafts. Explain whether the method alone protects the invariant.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Any public setter can bypass Withdraw. Define the invariant, restrict state changes, and validate all allowed transitions; an interface alone does not enforce this.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: objects, generics.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

What is printed? All types shown are in the same console project.

```csharp
IPriceRule rule = new NoDiscount();
Console.WriteLine(rule.Apply(12m));
interface IPriceRule { decimal Apply(decimal value); }
class NoDiscount : IPriceRule
{ public decimal Apply(decimal value) => value; }
```

- `c3`: It cannot call an implementation through an interface.
- `c1`: 0
- `c2`: 12

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: 12

Feedback: The interface reference dispatches Apply to NoDiscount, which returns its decimal argument unchanged.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: objects, generics.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select the supported design statements.

- `c1`: A private field can help restrict invalid state transitions.
- `c4`: Inheritance is always preferable to composing two collaborators.
- `c3`: An interface proves that every implementation obeys business rules.
- `c2`: List<int> enforces an integer element type at compile time.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A private field can help restrict invalid state transitions. | List<int> enforces an integer element type at compile time.

Feedback: Language contracts constrain access and types; semantic correctness still requires implementation and validation.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: objects, generics.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

Design a quantity object using this process: state its rule, restrict direct writes, implement a checked update, then verify its boundaries.

- `c4`: Check zero, valid updates and rejected negative transitions.
- `c2`: Make the mutable representation private.
- `c3`: Implement updates that reject a negative result.
- `c1`: Define quantity >= 0 as the invariant.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Define quantity >= 0 as the invariant. → Make the mutable representation private. → Implement updates that reject a negative result. → Check zero, valid updates and rejected negative transitions.

Feedback: Tests check an explicitly chosen contract; hiding state without validating transitions is insufficient.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: objects, generics.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each construct to its primary purpose here.

- `c2`: private int quantity
- `c1`: interface IPriceRule
- `c3`: List<int>
- `r1`: A behavior contract for alternative implementations.
- `r2`: An implementation detail hidden from callers.
- `r3`: A collection with a checked element type.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: interface IPriceRule: A behavior contract for alternative implementations. | private int quantity: An implementation detail hidden from callers. | List<int>: A collection with a checked element type.

Feedback: Contracts, visibility and generics address different design concerns.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: objects, generics.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The invariant is Balance >= 0. Identify every listed hole in this design.

```csharp
class Account
{
    public decimal Balance { get; set; }
    public void Withdraw(decimal amount)
    {
        if (amount < 0 || amount > Balance) throw new ArgumentException();
        Balance -= amount;
    }
}
```

- `c1`: A caller can assign a negative Balance directly.
- `c2`: The decimal type prevents invalid balances automatically.
- `c3`: The Withdraw check cannot compile with decimal.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: A caller can assign a negative Balance directly.

Feedback: The public setter allows invalid states independently of Withdraw. Encapsulate updates and choose an explicit initialization policy.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: objects, generics.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `objects`: [Object-oriented techniques in C#](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/object-oriented/); .NET 10 / C# 14 learning target; checked 2026-11-16. Types expose behavior and can hide representation behind access boundaries.
- `generics`: [Generic types and methods](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/types/generics); .NET 10 / C# 14 learning target; checked 2026-11-16. Generic parameters preserve type information and can declare constraints.
