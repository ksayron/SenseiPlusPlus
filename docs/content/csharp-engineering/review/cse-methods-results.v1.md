# Methods: inputs, return values and validation

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-methods-results` · revision 1 · en · Beginner

## Methods: inputs, return values and validation

## What you will be able to do

- Pass arguments to a small method.
- Use its return value separately from console output.
- Reject invalid quantity text before calculating.

## 1. Name a calculation

A method names an operation with inputs and a result. In this small Program.cs, Total is a local function: it can be declared alongside the top-level statements. int before its name is its return type; quantity and price are parameters. Total(3, 4) supplies the arguments 3 and 4. The => form returns the expression's result.

```csharp
int Total(int quantity, int price) => quantity * price;
int cost = Total(3, 4);
Console.WriteLine(cost); // 12
```

## 2. Separate result and output

return supplies a value to the caller. Console.WriteLine displays a value and returns no value (void). A method that prints 12 and returns 0 gives its caller 0. Keeping the calculation separate lets you check several inputs without reading console input every time.

## 3. Validate text at the boundary

Console.ReadLine may return null, and text such as cats is not an integer. int.TryParse returns a bool success flag and assigns the parsed integer through out. A successful conversion can still produce an invalid business value, such as a negative quantity. The return; statement below exits the top-level program on the rejected path. Use small test inputs here; a real calculator also needs an explicit maximum and overflow policy.

```csharp
int Total(int quantity, int price) => quantity * price;
Console.WriteLine("Quantity?");
string? text = Console.ReadLine();
if (!int.TryParse(text, out int quantity) || quantity < 0)
{
    Console.WriteLine("Enter a nonnegative whole number.");
    return;
}
Console.WriteLine(Total(quantity, 4));
```

## Try it beyond the quiz

Run the calculator with 0, 1, 3, cats and -1 in separate runs. Add one direct Total(2, 4) check without reading input. Explain how a parse failure differs from a successfully parsed negative quantity.

## Check your work

- Quantities 0, 1 and 3 produce totals 0, 4 and 12.
- cats and -1 produce the validation message and no total.
- Calling Total(2, 4) returns 8 without printing from the function.

Run this lab in your own environment. Sensei saves your practice answers; check the program against the expected results below.

## References

- [Methods in C#](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/classes-and-structs/methods)

- [Int32.TryParse](https://learn.microsoft.com/en-us/dotnet/api/system.int32.tryparse?view=net-10.0)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

Total prints 12 but returns 0. The caller stores its result in cost. Explain cost and how to separate calculation from display.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Follow the returned value into the caller separately from anything printed.

Accepted structured answers: `[]`

Reference/checklist: cost is 0: printing does not provide the return value. Return the calculated value from Total, then let the caller print that result.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: cost is 0: printing does not provide the return value. Return the calculated value from Total, then let the caller print that result. Sources: methods, parse.

Accepted alternatives: 

Misconceptions: Compare your explanation with the checklist. A self-rating is not an objective assessment.

### trace-outcome · Prediction

Independent family: `trace-outcome`

What integer is printed? The method is a local function in Program.cs.

```csharp
int Total(int quantity, int price) => quantity * price;
int cost = Total(3, 4);
Console.WriteLine(cost + 1);
```

- `c2`: 12
- `c3`: 7
- `c1`: 13

Hint: Follow the returned value into the caller separately from anything printed.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: 13

Feedback: Arguments 3 and 4 initialize the parameters. Total returns 12, and the caller prints 12 + 1.

Criterion `reasoning`: 13 Sources: methods, parse.

Accepted alternatives: 

Misconceptions: Arguments 3 and 4 initialize the parameters. Total returns 12, and the caller prints 12 + 1.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select the supported statements.

- `c4`: A returned int is automatically displayed in the console.
- `c3`: Console.WriteLine returns the number it displayed.
- `c1`: A method can return a value without printing it.
- `c2`: TryParse can report invalid input without throwing a format exception.

Hint: Follow the returned value into the caller separately from anything printed.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: A method can return a value without printing it. | TryParse can report invalid input without throwing a format exception.

Feedback: Returning supplies data to a caller; output is a separate operation. Check TryParse's success flag before accepting its output.

Criterion `reasoning`: A method can return a value without printing it. | TryParse can report invalid input without throwing a format exception. Sources: methods, parse.

Accepted alternatives: 

Misconceptions: Returning supplies data to a caller; output is a separate operation. Check TryParse's success flag before accepting its output.

### order-protocol · Ordering

Independent family: `order-protocol`

Follow this specified calculator workflow, rejecting invalid or negative quantity before calculation.

- `c5`: Print the returned total.
- `c4`: Call Total with the validated quantity and unit price.
- `c3`: Reject a negative quantity.
- `c2`: Use int.TryParse and reject conversion failure.
- `c1`: Read the quantity text.

Hint: Follow the returned value into the caller separately from anything printed.

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4", "c5"]}]`

Reference/checklist: Read the quantity text. → Use int.TryParse and reject conversion failure. → Reject a negative quantity. → Call Total with the validated quantity and unit price. → Print the returned total.

Feedback: Parsing success and business validity are distinct checks; calculation consumes the accepted value.

Criterion `reasoning`: Read the quantity text. → Use int.TryParse and reject conversion failure. → Reject a negative quantity. → Call Total with the validated quantity and unit price. → Print the returned total. Sources: methods, parse.

Accepted alternatives: 

Misconceptions: Parsing success and business validity are distinct checks; calculation consumes the accepted value.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match each part to its role.

- `c1`: quantity parameter
- `c2`: return quantity * price
- `c3`: Console.WriteLine(cost)
- `r2`: Supply the computed result to the caller.
- `r1`: An input name inside the method.
- `r3`: Display the caller's value.

Hint: Follow the returned value into the caller separately from anything printed.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: quantity parameter: An input name inside the method. | return quantity * price: Supply the computed result to the caller. | Console.WriteLine(cost): Display the caller's value.

Feedback: Inputs, a result and output are separate responsibilities.

Criterion `reasoning`: quantity parameter: An input name inside the method. | return quantity * price: Supply the computed result to the caller. | Console.WriteLine(cost): Display the caller's value. Sources: methods, parse.

Accepted alternatives: 

Misconceptions: Inputs, a result and output are separate responsibilities.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

Total must return the product to its caller. Identify the defect.

```csharp
int Total(int quantity, int price)
{
    Console.WriteLine(quantity * price);
    return 0;
}
```

- `c2`: An int method cannot accept two parameters.
- `c3`: Multiplication prints automatically without WriteLine.
- `c1`: The return value is always 0, independently of the printed product.

Hint: Follow the returned value into the caller separately from anything printed.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The return value is always 0, independently of the printed product.

Feedback: Return quantity * price; the caller can print it. The current code can display 12 while returning 0.

Criterion `reasoning`: The return value is always 0, independently of the printed product. Sources: methods, parse.

Accepted alternatives: 

Misconceptions: Return quantity * price; the caller can print it. The current code can display 12 while returning 0.

## Reference record

- `methods`: [Methods in C#](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/classes-and-structs/methods); .NET 10 / C# 14; checked 2026-11-17. Parameters receive arguments; a return statement supplies a result to the caller.
- `parse`: [Int32.TryParse](https://learn.microsoft.com/en-us/dotnet/api/system.int32.tryparse?view=net-10.0); .NET 10 / C# 14; checked 2026-11-17. TryParse reports conversion success separately from its output integer.
