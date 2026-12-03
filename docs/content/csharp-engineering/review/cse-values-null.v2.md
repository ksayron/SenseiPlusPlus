# Value copies, shared references and null

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-values-null` · revision 2 · en · Beginner

## Value copies, shared references and null

## What you will be able to do

- Distinguish an integer copy from a copied list reference.
- Trace mutation separately from reassignment.
- Protect a nullable input with a real check.

## 1. Start with a plain value

You already assigned integers in the previous lessons. Assignment copies the integer value into a second variable. Changing b later does not change a.

```csharp
int a = 4;
int b = a;
b = 9;
Console.WriteLine(a); // 4
```

## 2. Name one shared object

List<int> is a growable list of integers. new creates an object; braces supply its initial items. Add changes the existing list and Count reads its number of items. In a normal .NET console template the required namespace is imported implicitly. Copying a list variable copies its reference, so two names can address one list.

```csharp
var a = new List<int> { 4 };
var b = a;
b.Add(5);
Console.WriteLine(a.Count); // 2
b = new List<int> { 9 };
Console.WriteLine(a.Count); // still 2
```

## Pause and trace

After b = a there is one list and two references. Add mutates that shared object. The later b = new List<int> { 9 } creates a second list and rebinds b; a still references the first list. Draw two variable boxes and the object each points to.

## 3. Recognize a missing value

null means a reference has no object. string? says that a string input may be null. The null check below returns before the dereference name.Length. A nullable annotation helps compiler analysis; ! only suppresses a warning and adds no runtime guard.

```csharp
int LengthOrZero(string? name)
{
    if (name is null) return 0;
    return name.Length;
}
Console.WriteLine(LengthOrZero(null));   // 0
Console.WriteLine(LengthOrZero("Ada")); // 3
```

## 4. Extend the model carefully

A struct can contain a list reference too. Copying that struct copies the reference without recursively cloning the list. string is a reference type with immutable contents: rebinding a string variable does not mutate its former string. Value/reference semantics do not imply a universal stack/heap placement rule.

## Try it beyond the quiz

Run the integer and list traces, predicting each result first. Draw the references after Add and after reassignment. Run LengthOrZero with null, an empty string and Ada.

## Check your work

- The integer a remains 4 after rebinding b.
- The original list has two items both before and after b is rebound.
- The length results are 0, 0 and 3; explain which path protects the null dereference.

Run this lab in your own environment. Sensei saves your practice answers; check the program against the expected results below.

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


Hint: Does copying a reference create a second List object?

Accepted structured answers: `[]`

Reference/checklist: The struct itself is copied, but its List reference is copied too. Both struct values can still reference one mutable list; a deep copy needs an explicit policy.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Distinguish a copied struct from the object reached by its copied reference field. Sources: value-types, reference-types.

Accepted alternatives: 

Misconceptions: A struct copy recursively clones every reachable reference-type object.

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

Hint: Draw the list referenced by a after each statement.

Accepted structured answers: `[{"selected": ["c2"]}]`

Reference/checklist: 2

Feedback: Add changes the shared original list to two items. Reassigning b does not replace the list referenced by a.

Criterion `reasoning`: Trace the shared Add, then the rebind of b; a still points to its two-item list. Sources: reference-types.

Accepted alternatives: 

Misconceptions: Reassigning b also replaces the object referenced by a.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c4`: Every struct copy recursively clones its referenced objects.
- `c1`: Assigning an int variable copies its integer value.
- `c2`: Two reference variables may point at the same object.
- `c3`: The ! suffix creates a missing object at runtime.

Hint: What runtime operation does ! add?

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: Assigning an int variable copies its integer value. | Two reference variables may point at the same object.

Feedback: Ordinary assignment is a value copy; a copied reference still addresses the same object. Warning suppression and deep cloning are different operations.

Criterion `reasoning`: Accept value/reference copying; reject runtime creation by ! and automatic deep copies. Sources: value-types, reference-types, nullable.

Accepted alternatives: 

Misconceptions: The null-forgiving operator creates a missing object.

### order-protocol · Ordering

Independent family: `order-protocol`

A string? arrives at an input boundary. Follow this specified policy: reject null, trim non-null input, reject empty trimmed input, then read its length.

- `c3`: Reject the trimmed string if it is empty.
- `c4`: Read the validated string's length.
- `c1`: Check the incoming value for null.
- `c2`: Trim the non-null string.

Hint: Which operation first dereferences the incoming string?

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Check the incoming value for null. → Trim the non-null string. → Reject the trimmed string if it is empty. → Read the validated string's length.

Feedback: The check must protect the value being dereferenced, and empty validation follows normalization.

Criterion `reasoning`: Check null before Trim, then validate the trimmed result before reading its length. Sources: nullable.

Accepted alternatives: 

Misconceptions: Trimming null is safe because the variable was annotated nullable.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each operation to its effect.

- `c3`: b = new List<int>()
- `c1`: b = a for two List<int> variables
- `c2`: b.Add(7)
- `r2`: Mutate the referenced list.
- `r3`: Rebind b to a different list.
- `r1`: Copy the reference to a list.

Hint: Does the operation target the variable or its current list?

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: b = a for two List<int> variables: Copy the reference to a list. | b.Add(7): Mutate the referenced list. | b = new List<int>(): Rebind b to a different list.

Feedback: Mutation targets an object; assignment targets a variable.

Criterion `reasoning`: Separate copying a reference, mutating its object and rebinding a variable. Sources: reference-types.

Accepted alternatives: 

Misconceptions: Assignment and Add both replace every reference to the list.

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

Hint: Can the null branch reach name.Length?

Accepted structured answers: `[{"selected": [], "noIssue": true}]`

Reference/checklist: No issue under the stated assumptions.

Feedback: The null path returns before dereferencing; the non-null path reads Length. No listed issue applies.

Criterion `reasoning`: Choose No issue: null returns before the later Length access. Sources: nullable.

Accepted alternatives: 

Misconceptions: Any nullable parameter necessarily makes the later guarded dereference unsafe.

## Reference record

- `value-types`: [C# value types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/value-types); .NET 10 / C# 14 learning target; checked 2026-11-17. Value assignment copies a value, including reference fields inside a struct.
- `reference-types`: [C# reference types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/reference-types); .NET 10 / C# 14 learning target; checked 2026-11-17. Reference variables can point at the same mutable object.
- `nullable`: [Nullable reference types](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/null-safety/nullable-reference-types); .NET 10 / C# 14 learning target; checked 2026-11-17. Nullable analysis produces warnings; suppression is not runtime validation.
