# Conditions and loops: trace one step at a time

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-decisions-loops` · revision 1 · en · Beginner

## Conditions and loops: trace one step at a time

## What you will be able to do

- Choose an if branch using a Boolean condition.
- Trace a for loop with a table.
- Check the first and last iteration of a range.

## 1. Choose a branch

An if statement checks a bool expression. > compares values; == compares equality. Braces group statements into a block. With the input below only the else branch prints. Change quantity to 2 and predict the other branch before running.

```csharp
int quantity = 0;
if (quantity > 0)
{
    Console.WriteLine("Ready");
}
else
{
    Console.WriteLine("Empty");
}
```

## 2. Repeat with an explicit boundary

The for initializer runs once. Before each body, check the condition; after the body, run the iterator. i++ increases i by one. With i < 3, the body receives 0, 1 and 2. A false condition on the first check means zero iterations.

```csharp
int total = 0;
for (int i = 0; i < 3; i++)
{
    total = total + i;
}
Console.WriteLine(total); // 3
```

```text
i before check | enter body? | total after body
0              | yes         | 0
1              | yes         | 1
2              | yes         | 3
3              | no          | unchanged
```

## 3. Check the edge

< excludes an equal upper boundary; <= includes it. Try limits 0, 1 and 3. A useful trace records the counter and accumulated state after each body. Predict the exact sequence, rather than assuming that a loop always runs once.

## Try it beyond the quiz

Print the numbers from 0 up to an exclusive nonnegative limit. Add them into a total. Manually check limits 0, 1 and 3 and write the expected sequence before running.

## Check your work

- Limit 0 prints no numbers and produces total 0.
- Limit 1 prints only 0 and produces total 0.
- Limit 3 prints 0, 1, 2 and produces total 3.

Run this lab in your own environment. Sensei saves your practice answers; check the program against the expected results below.

## References

- [Selection statements](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/selection-statements)

- [Iteration statements](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/iteration-statements)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A for loop starts with i = 0 and condition i < 0. Explain whether its body executes and what makes this different from do/while.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Write down the condition result before each possible body execution.

Accepted structured answers: `[]`

Reference/checklist: The for condition is false before the first iteration, so the body executes zero times. A do/while checks after its body, so it executes at least once.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: The for condition is false before the first iteration, so the body executes zero times. A do/while checks after its body, so it executes at least once. Sources: selection, iteration.

Accepted alternatives: 

Misconceptions: Compare your explanation with the checklist. A self-rating is not an objective assessment.

### trace-outcome · Prediction

Independent family: `trace-outcome`

What integer is printed?

```csharp
int total = 0;
for (int i = 0; i < 3; i++)
{
    total = total + i;
}
Console.WriteLine(total);
```

- `c1`: 3
- `c2`: 6
- `c3`: 2

Hint: Write down the condition result before each possible body execution.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: 3

Feedback: The body sees i = 0, 1 and 2, producing totals 0, 1 and 3. The check for i = 3 is false.

Criterion `reasoning`: 3 Sources: selection, iteration.

Accepted alternatives: 

Misconceptions: The body sees i = 0, 1 and 2, producing totals 0, 1 and 3. The check for i = 3 is false.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements.

- `c1`: An if condition must produce a Boolean value.
- `c4`: The for initializer runs before every iteration.
- `c2`: A for body can execute zero times.
- `c3`: i < 3 includes the iteration where i equals 3.

Hint: Write down the condition result before each possible body execution.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: An if condition must produce a Boolean value. | A for body can execute zero times.

Feedback: The initializer runs once. A false first condition skips the body, and < excludes the upper boundary.

Criterion `reasoning`: An if condition must produce a Boolean value. | A for body can execute zero times. Sources: selection, iteration.

Accepted alternatives: 

Misconceptions: The initializer runs once. A false first condition skips the body, and < excludes the upper boundary.

### order-protocol · Ordering

Independent family: `order-protocol`

For a loop whose first condition is true, order the first iteration through its next condition check.

- `c3`: Execute the body.
- `c1`: Run the initializer once.
- `c5`: Check the condition again.
- `c4`: Run the iterator.
- `c2`: Check the condition: true.

Hint: Write down the condition result before each possible body execution.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4", "c5"]}]`

Reference/checklist: Run the initializer once. → Check the condition: true. → Execute the body. → Run the iterator. → Check the condition again.

Feedback: The iterator runs after the body; the condition determines whether another body execution occurs.

Criterion `reasoning`: Run the initializer once. → Check the condition: true. → Execute the body. → Run the iterator. → Check the condition again. Sources: selection, iteration.

Accepted alternatives: 

Misconceptions: The iterator runs after the body; the condition determines whether another body execution occurs.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match the loop part to its role.

- `c3`: i++
- `c2`: i < 3
- `c1`: int i = 0
- `r3`: Increment after the body.
- `r2`: Decide whether to enter the next iteration.
- `r1`: Initialize the counter once.

Hint: Write down the condition result before each possible body execution.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: int i = 0: Initialize the counter once. | i < 3: Decide whether to enter the next iteration. | i++: Increment after the body.

Feedback: Separate initialization, admission and progress when tracing a loop.

Criterion `reasoning`: int i = 0: Initialize the counter once. | i < 3: Decide whether to enter the next iteration. | i++: Increment after the body. Sources: selection, iteration.

Accepted alternatives: 

Misconceptions: Separate initialization, admission and progress when tracing a loop.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The requirement is to print exactly 0, 1 and 2 on separate lines. Find the defect.

```csharp
for (int i = 0; i <= 3; i++)
{
    Console.WriteLine(i);
}
```

- `c2`: A counter cannot start at zero.
- `c3`: WriteLine must run after the loop.
- `c1`: The <= condition also admits i equal to 3.

Hint: Write down the condition result before each possible body execution.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The <= condition also admits i equal to 3.

Feedback: Use i < 3 for the required range. The current program prints four values, including 3.

Criterion `reasoning`: The <= condition also admits i equal to 3. Sources: selection, iteration.

Accepted alternatives: 

Misconceptions: Use i < 3 for the required range. The current program prints four values, including 3.

## Reference record

- `selection`: [Selection statements](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/selection-statements); .NET 10 / C# 14; checked 2026-11-17. if chooses a branch based on a Boolean expression.
- `iteration`: [Iteration statements](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/iteration-statements); .NET 10 / C# 14; checked 2026-11-17. A for loop initializes once, checks its condition and runs its iterator after each body.
