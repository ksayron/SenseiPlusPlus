# Value copies, shared references and null

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-values-null` · revision 1 · en · Beginner

## Value copies, shared references and null

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Distinguish copying a value from copying a reference.
- Trace mutation versus reassignment.
- Treat nullable annotations as compile-time guidance.

Assignment copies the variable's value. For int that is the integer; for a List<int> variable it is a reference to a list object. Two variables can therefore refer to the same list. Mutating that list is visible through either reference, while assigning one variable to a different list does not change the other variable. These are semantic rules, not a universal claim that structs live on the stack and classes live on the heap.

A struct is a value type, but it may contain reference-typed fields. Copying the struct copies those references rather than recursively cloning every reachable object. string is a reference type with immutable contents: assigning a newly constructed string changes a variable, not the original string object. Ask both what was copied and what operation later changed.

A nullable reference annotation expresses an intention checked by compiler analysis. A null check can establish a safe path before dereferencing. The null-forgiving operator suppresses a warning; it does not allocate an object or insert a runtime guard. Inputs arriving from serialization or external code still need validation at the appropriate boundary.

## Work through an example

```csharp
var first = new List<int> { 1 };
var second = first;
second.Add(2); // first.Count is now 2
second = new List<int>(); // first still has two items
```

## Try it beyond the quiz

Create examples of int copying, list aliasing and list reassignment. Predict each result before running it. Add a nullable input and compare a real null check with the null-forgiving operator.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [C# value types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/value-types)

- [C# reference types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/reference-types)

- [Nullable reference types](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/null-safety/nullable-reference-types)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A teammate says changing a copied struct cannot affect any object reachable from the original. Explain a counterexample involving a List field.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: The struct itself is copied, but its List reference is copied too. Both struct values can still reference one mutable list; a deep copy needs an explicit policy.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: value-types, reference-types, nullable.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

What does the final line print? List<int> is available.

```csharp
var a = new List<int> { 4 };
var b = a;
b.Add(5);
b = new List<int> { 9 };
Console.WriteLine(a.Count);
```

- `c3`: 3
- `c1`: 1
- `c2`: 2

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: 2

Feedback: Add changes the shared original list to two items. Reassigning b does not replace the list referenced by a.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: value-types, reference-types, nullable.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c4`: Every struct copy recursively clones its referenced objects.
- `c1`: Assigning an int variable copies its integer value.
- `c2`: Two reference variables may point at the same object.
- `c3`: The ! suffix creates a missing object at runtime.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Assigning an int variable copies its integer value. | Two reference variables may point at the same object.

Feedback: Ordinary assignment is a value copy; a copied reference still addresses the same object. Warning suppression and deep cloning are different operations.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: value-types, reference-types, nullable.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

A string? arrives at an input boundary. Follow this specified policy: reject null, trim non-null input, reject empty trimmed input, then read its length.

- `c3`: Reject the trimmed string if it is empty.
- `c4`: Read the validated string's length.
- `c1`: Check the incoming value for null.
- `c2`: Trim the non-null string.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Check the incoming value for null. → Trim the non-null string. → Reject the trimmed string if it is empty. → Read the validated string's length.

Feedback: The check must protect the value being dereferenced, and empty validation follows normalization.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: value-types, reference-types, nullable.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each operation to its effect.

- `c3`: b = new List<int>()
- `c1`: b = a for two List<int> variables
- `c2`: b.Add(7)
- `r2`: Mutate the referenced list.
- `r3`: Rebind b to a different list.
- `r1`: Copy the reference to a list.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: b = a for two List<int> variables: Copy the reference to a list. | b.Add(7): Mutate the referenced list. | b = new List<int>(): Rebind b to a different list.

Feedback: Mutation targets an object; assignment targets a variable.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: value-types, reference-types, nullable.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

For this exact snippet, the requirement is only to avoid dereferencing a null name. Choose findings or No issue.

```csharp
static int LengthOrZero(string? name)
{
    if (name is null) return 0;
    return name.Length;
}
```

- `c1`: The null branch must dereference name.
- `c3`: Returning 0 changes the caller's reference.
- `c2`: The later name.Length is reachable with null.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": [], "noIssue": true}]`

Reference/checklist: No issue under the stated assumptions.

Feedback: The null path returns before dereferencing; the non-null path reads Length. No listed issue applies.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: value-types, reference-types, nullable.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `value-types`: [C# value types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/value-types); .NET 10 / C# 14 learning target; checked 2026-11-16. Value assignment copies a value, including reference fields inside a struct.
- `reference-types`: [C# reference types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/reference-types); .NET 10 / C# 14 learning target; checked 2026-11-16. Reference variables can point at the same mutable object.
- `nullable`: [Nullable reference types](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/null-safety/nullable-reference-types); .NET 10 / C# 14 learning target; checked 2026-11-16. Nullable analysis produces warnings; suppression is not runtime validation.
