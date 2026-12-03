# Variables, expressions and integer division

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-expressions-values` · revision 1 · en · Beginner

## Variables, expressions and integer division

## What you will be able to do

- Read a variable declaration and an assignment.
- Calculate a small expression step by step.
- Choose integer or fractional division deliberately.

## 1. Give a value a name

In the HelloSensei project, replace Program.cs with the example below. int count = 2 declares an integer variable named count and stores 2. An assignment such as count = count + 3 reads the old value, calculates a result, then stores it. = assigns; == compares for equality.

```csharp
int count = 2;
count = count + 3;
Console.WriteLine(count); // 5
```

## 2. Track the type as well as the value

int holds whole numbers within a finite range. double represents approximate floating-point numbers; bool represents true or false; string represents text. A quoted digit is text, so do not assume it behaves like an integer. This lesson uses small positive numbers; overflow and floating-point accuracy need separate attention.

```csharp
int quantity = 3;
double half = 0.5;
bool ready = true;
string label = "3";
```

## 3. Predict before running

When both operands of / are integers, division truncates toward zero. A double variable receives the already-computed result. Make at least one operand floating point when the fraction is required. Parentheses group the addition before division.

```csharp
Console.WriteLine(5 / 2);       // 2
Console.WriteLine(5 / 2.0);     // 2.5 (display separator depends on culture)
double result = (2 + 3) / 2;  // numeric value 2
Console.WriteLine(result);
```

## Try it beyond the quiz

Create a small quantity-and-price calculation using integers. Then compute the mean of 2 and 3 with a fractional result. Predict each numeric result before running.

## Check your work

- Changing quantity changes the calculated total.
- You can explain why assigning integer division to double does not restore a fraction.
- The mean has numeric value 2.5; a comma or dot in the console can depend on culture.

Run this lab in your own environment. Sensei saves your practice answers; check the program against the expected results below.

## References

- [Arithmetic operators](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/arithmetic-operators)

- [Built-in C# types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/built-in-types)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A teammate expects double average = 5 / 2; to store 2.5. Explain the result and how to get a fractional division.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Track each operand's type and compute the right-hand expression before assignment.

Accepted structured answers: `[]`

Reference/checklist: Both operands are int, so division produces 2 before conversion to double. Use a floating-point operand, for example 5 / 2.0. Merely changing the receiving variable's type does not change the earlier operation.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Both operands are int, so division produces 2 before conversion to double. Use a floating-point operand, for example 5 / 2.0. Merely changing the receiving variable's type does not change the earlier operation. Sources: operators, variables.

Accepted alternatives: 

Misconceptions: Compare your explanation with the checklist. A self-rating is not an objective assessment.

### trace-outcome · Prediction

Independent family: `trace-outcome`

What integer is printed?

```csharp
int count = 2;
count = count + 3;
Console.WriteLine(count * 2);
```

- `c1`: 10
- `c3`: 4
- `c2`: 7

Hint: Track each operand's type and compute the right-hand expression before assignment.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: 10

Feedback: Assignment stores 5 in count; the later multiplication prints 10. The old value 2 is replaced.

Criterion `reasoning`: 10 Sources: operators, variables.

Accepted alternatives: 

Misconceptions: Assignment stores 5 in count; the later multiplication prints 10. The old value 2 is replaced.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all true statements for these ordinary small values.

- `c1`: 5 / 2 evaluates to integer 2.
- `c2`: 5 / 2.0 evaluates to floating-point 2.5.
- `c3`: Assigning 5 / 2 to a double restores the discarded fraction.
- `c4`: The = operator tests whether two values are equal.

Hint: Track each operand's type and compute the right-hand expression before assignment.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: 5 / 2 evaluates to integer 2. | 5 / 2.0 evaluates to floating-point 2.5.

Feedback: Operand types determine division. Assignment stores the computed result; == is an equality comparison.

Criterion `reasoning`: 5 / 2 evaluates to integer 2. | 5 / 2.0 evaluates to floating-point 2.5. Sources: operators, variables.

Accepted alternatives: 

Misconceptions: Operand types determine division. Assignment stores the computed result; == is an equality comparison.

### order-protocol · Ordering

Independent family: `order-protocol`

Trace int count = 2; count = count + 3; Console.WriteLine(count); using this sequence.

- `c4`: Print the current value 5.
- `c3`: Store 5 back into count.
- `c1`: Initialize count with 2.
- `c2`: Read count and calculate 2 + 3.

Hint: Track each operand's type and compute the right-hand expression before assignment.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Initialize count with 2. → Read count and calculate 2 + 3. → Store 5 back into count. → Print the current value 5.

Feedback: The right-hand expression is evaluated before the assignment replaces the variable's value.

Criterion `reasoning`: Initialize count with 2. → Read count and calculate 2 + 3. → Store 5 back into count. → Print the current value 5. Sources: operators, variables.

Accepted alternatives: 

Misconceptions: The right-hand expression is evaluated before the assignment replaces the variable's value.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each expression to its value type.

- `c2`: 3.0
- `c1`: 3
- `c3`: "3"
- `r3`: string
- `r1`: int
- `r2`: double

Hint: Track each operand's type and compute the right-hand expression before assignment.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: 3: int | 3.0: double | "3": string

Feedback: A digit, floating-point literal and quoted text can look similar but have different types.

Criterion `reasoning`: 3: int | 3.0: double | "3": string Sources: operators, variables.

Accepted alternatives: 

Misconceptions: A digit, floating-point literal and quoted text can look similar but have different types.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

For inputs 2 and 3, the result must be 2.5. Find the listed defect.

```csharp
double mean = (2 + 3) / 2;
Console.WriteLine(mean);
```

- `c2`: double cannot hold a fractional number.
- `c1`: Both division operands are int, so the fraction is lost.
- `c3`: Parentheses cannot group addition.

Hint: Track each operand's type and compute the right-hand expression before assignment.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: Both division operands are int, so the fraction is lost.

Feedback: (2 + 3) / 2 is integer 2, then converted to double. Divide by 2.0 to preserve this fractional result.

Criterion `reasoning`: Both division operands are int, so the fraction is lost. Sources: operators, variables.

Accepted alternatives: 

Misconceptions: (2 + 3) / 2 is integer 2, then converted to double. Divide by 2.0 to preserve this fractional result.

## Reference record

- `operators`: [Arithmetic operators](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/arithmetic-operators); .NET 10 / C# 14; checked 2026-11-17. Integer division truncates toward zero; operand types determine the operation.
- `variables`: [Built-in C# types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/built-in-types); .NET 10 / C# 14; checked 2026-11-17. int, double, bool and string represent different kinds of values.
