# Your first C# program: values, decisions and methods

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-first-program` · revision 1 · en · Beginner

## Your first C# program: values, decisions and methods

Original Sensei++ lesson. Target: C# 14 / .NET 10 where applicable. This is one step in a foundation-to-systems survey; completing it does not certify a job level.

## What you will be able to do

- Build and run a console program.
- Trace expressions, branches and loops.
- Separate a method's inputs, return value and output.

Create a console project with dotnet new console, edit Program.cs, and run dotnet run from its directory. Compilation checks language rules; running executes the resulting program. A compiler error is different from a program that runs and produces an unintended result. Start with a small observable example rather than adding several features at once.

A variable holds a value of a particular type. int arithmetic with two int operands uses integer division; use an appropriate noninteger type when a fraction matters. bool values control if branches and loop conditions. In a for loop, initialization happens once, the condition is checked before each iteration, and the iterator runs after its body. Trace the changing value rather than guessing from the number of lines.

A method names a reusable operation. Parameters are its inputs; return supplies a result to its caller. Printing a value is a side effect and does not return that value. Keep calculation separate from console input so it can be checked with several examples. Parse untrusted input deliberately, including invalid input and boundary cases.

## Work through an example

```csharp
static int Total(int count, int price) => count * price;
int items = 3;
if (items > 0)
    Console.WriteLine(Total(items, 4)); // 12
```

## Try it beyond the quiz

Build a console price calculator. Extract a pure Total method, reject invalid quantities, and manually check zero, one and several items. Explain a compile error separately from an incorrect total.

The mini-lab is a manual exercise: run or investigate it in your own environment. Sensei saves quiz reasoning, but does not compile submitted code or validate a complete design.

## References

- [C# introductory tutorials](https://learn.microsoft.com/en-us/dotnet/csharp/tour-of-csharp/tutorials/hello-world)

- [C# language overview](https://learn.microsoft.com/en-us/dotnet/csharp/tour-of-csharp/overview)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

A calculator prints 12 correctly, but its Total method returns 0. Explain why a caller cannot use the printed 12 as the method's result.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Identify the state or responsibility that changes, and who owns it.

Accepted structured answers: `[]`

Reference/checklist: Identify parameters; compute the total; return that value; let the caller decide whether to print it. Check more than the one displayed example.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Explain the mechanism, assumptions and one counterexample in your own words. Sources: first-program, language-tour.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### trace-outcome · Prediction

Independent family: `trace-outcome`

What integer is printed? This is a normal C# console program.

```csharp
int total = 0;
for (int i = 0; i < 3; i++) total += i;
Console.WriteLine(total);
```

- `c2`: 6
- `c1`: 3
- `c3`: 2

Hint: Walk through each step in order; do not assume extra work or guarantees.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: 3

Feedback: The loop body sees i equal to 0, 1 and 2. Their sum is 3; i equal to 3 fails the condition.

Criterion `reasoning`: Trace the stated execution or failure timeline before predicting its result. Sources: first-program, language-tour.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all statements supported by ordinary C# semantics.

- `c4`: A for-loop body always runs at least once.
- `c2`: An if body executes only when its condition is true.
- `c3`: 5 / 2 evaluates to 2.5 when both operands are int.
- `c1`: A method can return a value without printing it.

Hint: Select every supported statement; distinguish mechanism from desired outcome.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A method can return a value without printing it. | An if body executes only when its condition is true.

Feedback: Return and console output are separate; integer division gives 2, and a for loop can execute zero times.

Criterion `reasoning`: Separate the guarantees in this case from plausible but unsupported claims. Sources: first-program, language-tour.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### order-protocol · Ordering

Independent family: `order-protocol`

You start in an empty directory with a working .NET SDK. Follow this procedure: create the project first, then change its source, then compile before executing the compiled output.

- `c4`: Run the built program with dotnet run --no-build.
- `c3`: Run dotnet build successfully.
- `c1`: Create the console project.
- `c2`: Edit Program.cs.

Hint: Find the step whose output is required by the next step.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Create the console project. → Edit Program.cs. → Run dotnet build successfully. → Run the built program with dotnet run --no-build.

Feedback: The project must exist before editing its source; --no-build relies on a successful build of that version.

Criterion `reasoning`: Respect the explicit dependencies of this procedure. Sources: first-program, language-tour.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each language element to its role.

- `c2`: bool
- `c3`: return
- `c1`: int
- `r3`: Pass a method result back to its caller.
- `r1`: A whole-number value type.
- `r2`: A true-or-false value.

Hint: Match by the exact responsibility, not by a familiar keyword.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: int: A whole-number value type. | bool: A true-or-false value. | return: Pass a method result back to its caller.

Feedback: Types describe values; return controls the result of a method invocation.

Criterion `reasoning`: Distinguish the related concepts by their responsibility or behavior. Sources: first-program, language-tour.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

The requirement is to return the arithmetic mean including a fractional part. Find every listed defect.

```csharp
static double Mean(int a, int b)
{
    return (a + b) / 2;
}
```

- `c3`: The return statement prints the mean.
- `c2`: A method returning double cannot accept int parameters.
- `c1`: Integer division can discard the fractional part before conversion to double.

Hint: Look for a concrete counterexample. No issue is a valid answer when the stated contract is respected.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: Integer division can discard the fractional part before conversion to double.

Feedback: For a=2 and b=3 the int expression is 2 before conversion. Use a deliberate floating-point calculation; consider overflow separately for large inputs.

Criterion `reasoning`: Locate an actual failure under the stated assumptions; accept correct code when no listed issue applies. Sources: first-program, language-tour.

Accepted alternatives: 

Misconceptions: Applying this answer after changing the stated assumptions without checking the consequences.

## Reference record

- `first-program`: [C# introductory tutorials](https://learn.microsoft.com/en-us/dotnet/csharp/tour-of-csharp/tutorials/hello-world); .NET 10 / C# 14 learning target; checked 2026-11-16. Console exercises introduce values, expressions and program execution.
- `language-tour`: [C# language overview](https://learn.microsoft.com/en-us/dotnet/csharp/tour-of-csharp/overview); .NET 10 / C# 14 learning target; checked 2026-11-16. C# provides typed expressions, statements and methods.
