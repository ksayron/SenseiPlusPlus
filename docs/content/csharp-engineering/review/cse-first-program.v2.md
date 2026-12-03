# Your first C# program: run, change and repair

Status: **Draft — awaiting human review.** Authoring assistance: Codex.
No human review or publication is asserted by generation or automated validation.

Pack: `cse-first-program` · revision 2 · en · Beginner

## Your first C# program: run, change and repair

## What you will be able to do

- Check that a .NET SDK is available.
- Create, run and change one console program.
- Recognize and repair a compiler error.

## 1. Check your tools

You need a terminal, a text editor and the .NET 10 SDK. The SDK creates and builds programs; a runtime-only installation runs existing programs. On Windows, use Microsoft's SDK installer linked below and choose your computer's architecture. On macOS or Linux, follow the corresponding installation link from that page.

Open a new terminal after installation. Run the command below. At least one 10.x SDK should appear. If dotnet is not recognized, reopen the terminal and check the installation/PATH. If only runtimes are installed, install the SDK. Inside an existing repository, a global.json file can select a different SDK; use a separate practice directory for this exercise.

```text
dotnet --list-sdks
```

## 2. Create and run

Open a new empty practice directory, outside the Sensei repository. Run these commands one line at a time. The first creates a HelloSensei folder; the second enters it. The first run may restore project files and need network access. A restore/network error is different from an error in your C# statements.

```text
dotnet new console --framework net10.0 --output HelloSensei
cd HelloSensei
dotnet run
```

## What should happen?

The generated template prints Hello, World! as application output. Build or restore messages may appear before it. The directory contains Program.cs (your source) and HelloSensei.csproj (project settings). If the command cannot find a project, check that your terminal is inside HelloSensei.

## 3. Make a visible change

Open Program.cs. Replace its contents with the two lines below, save the file, then run dotnet run again. Console.WriteLine sends text to the terminal. Quotes delimit a string in source; they are not printed. The semicolon ends the statement. Statements here execute from top to bottom. This template uses top-level statements, so you can start without writing a Main method.

```csharp
Console.WriteLine("Hello, Sensei!");
Console.WriteLine("I changed the program.");
```

```text
Hello, Sensei!
I changed the program.
```

## 4. Make and repair one error

Remove the semicolon from the first statement and run again. Expect a compiler error, commonly CS1002. Your edited source cannot execute until it compiles. Read the file/line in the diagnostic, restore the semicolon and rerun. If the program runs but prints an unintended greeting, the source is valid and its behavior needs changing.

Use dotnet run while learning. --no-build skips compilation and can run stale output or fail when no build exists. It is useful only when you deliberately want the already-built version.

## Try it beyond the quiz

Change the first greeting to include your name. Save and run. Introduce the missing-semicolon error once, read its diagnostic, repair it, and rerun.

## Check your work

- The two chosen output lines appear in the expected order.
- The broken source fails to compile; the repaired source runs.
- You can identify the project directory and explain why --no-build can show stale output.

Run this lab in your own environment. Sensei saves your practice answers; check the program against the expected results below.

## References

- [Install the .NET SDK on Windows](https://learn.microsoft.com/en-us/dotnet/core/install/windows)

- [Create a project with dotnet new](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-new)

- [Top-level C# statements](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/program-structure/top-level-statements)

- [Build and run with dotnet run](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-run)

## Complete questions and answer keys

Review keys are maintainer material. Learner transports must continue to withhold them until the appropriate feedback/reveal boundary.

### explain-boundary · Flashcard

Independent family: `explain-boundary`

You changed Program.cs but your next run still prints the old greeting. You used dotnet run --no-build. Explain what to try and why.

Write your reasoning before revealing the checklist. Your note and self-review are saved; prose is not automatically technically graded.


Hint: Does --no-build compile the file you just edited?

Accepted structured answers: `[]`

Reference/checklist: Save Program.cs, run dotnet run without --no-build, and check that the terminal is in the intended project directory. --no-build can execute an earlier successful build; it does not compile the edit.

Feedback: Compare your explanation with the checklist. A self-rating is not an objective assessment.

Criterion `reasoning`: Name saving, rebuilding and checking the project directory as separate checks. Sources: run.

Accepted alternatives: 

Misconceptions: Saving a file automatically replaces every existing build.

### trace-outcome · Prediction

Independent family: `trace-outcome`

Program.cs contains exactly these two statements. What two lines does dotnet run print after a successful build?

```csharp
Console.WriteLine("Hello, Sensei!");
Console.WriteLine("I changed the program.");
```

- `c2`: Only I changed the program.
- `c1`: Hello, Sensei! followed by I changed the program.
- `c3`: The source code itself, including Console.WriteLine.

Hint: Read one WriteLine at a time; the quotes delimit the text.

Accepted structured answers: `[{"selected": ["c1"]}]`

Reference/checklist: Hello, Sensei! followed by I changed the program.

Feedback: The statements execute from top to bottom. Each WriteLine writes its string contents and then ends the line; quotes are source syntax.

Criterion `reasoning`: Give the two string contents in source order, without source-code punctuation. Sources: top-level.

Accepted alternatives: 

Misconceptions: WriteLine prints the source statement rather than its string value.

### select-guarantees · MultipleChoice

Independent family: `select-guarantees`

Select all supported statements about this new console project.

- `c4`: A runtime-only installation provides all SDK project-creation tools.
- `c2`: dotnet run normally builds before running.
- `c3`: Saving invalid C# source guarantees that it can execute.
- `c1`: The SDK provides tools to create and build the project.

Hint: Distinguish tools for building from tools for running.

Accepted structured answers: `[{"selected": ["c1", "c2"]}]`

Reference/checklist: The SDK provides tools to create and build the project. | dotnet run normally builds before running.

Feedback: The SDK includes development tools. A saved file still has to compile, and dotnet run can stop at a compiler error.

Criterion `reasoning`: Select SDK tooling and default build behavior; reject executable-invalid-source and runtime-only claims. Sources: install, run.

Accepted alternatives: 

Misconceptions: An installed runtime is the same as an installed SDK.

### order-protocol · Ordering

Independent family: `order-protocol`

Start in a new practice directory with a working SDK. Create the project first, enter its folder, replace and save Program.cs, then build and run it using dotnet run.

- `c4`: Run dotnet run from HelloSensei.
- `c3`: Replace and save Program.cs.
- `c1`: Run dotnet new console --framework net10.0 --output HelloSensei.
- `c2`: Change directory to HelloSensei.

Hint: Where will dotnet run look for this project?

Accepted structured answers: `[{"selected": ["c1", "c2", "c3", "c4"]}]`

Reference/checklist: Run dotnet new console --framework net10.0 --output HelloSensei. → Change directory to HelloSensei. → Replace and save Program.cs. → Run dotnet run from HelloSensei.

Feedback: The last command uses the project in the current folder and builds the saved source.

Criterion `reasoning`: Follow the explicitly requested project-directory workflow. Sources: new-project, run.

Accepted alternatives: 

Misconceptions: dotnet run searches arbitrary sibling folders for the edited file.

### match-responsibilities · Matching

Independent family: `match-responsibilities`

Match the item to its role in this exercise.

- `c2`: dotnet new console
- `c3`: dotnet run
- `c1`: Program.cs
- `r3`: Build and execute the project by default.
- `r1`: The C# source file you edit.
- `r2`: Create a console project from a template.

Hint: One item is a file; the others are commands.

Accepted structured answers: `[{"selected": [], "pairs": {"c1": "r1", "c2": "r2", "c3": "r3"}}]`

Reference/checklist: Program.cs: The C# source file you edit. | dotnet new console: Create a console project from a template. | dotnet run: Build and execute the project by default.

Feedback: A source file, project creation and program execution are separate parts of the workflow.

Criterion `reasoning`: Distinguish the edited source file from creating and executing a project. Sources: new-project, run.

Accepted alternatives: 

Misconceptions: Project creation and repeated execution are the same command.

### inspect-failure · BugSpotting

Independent family: `inspect-failure`

This is the entire Program.cs in a normal console project. Find the listed compiler error.

```csharp
Console.WriteLine("Hello, Sensei!")
```

- `c3`: WriteLine cannot print text.
- `c2`: Every console program must contain a loop.
- `c1`: The statement is missing its ending semicolon.

Hint: Compare the statement ending with the working lesson example.

Accepted structured answers: `[{"selected": ["c1"], "noIssue": false}]`

Reference/checklist: The statement is missing its ending semicolon.

Feedback: Add ; after the closing parenthesis, save, and run again: Console.WriteLine("Hello, Sensei!");. A compiler diagnostic prevents this edited source from running.

Criterion `reasoning`: Identify the missing statement terminator and give a compiling correction. Sources: top-level.

Accepted alternatives: 

Misconceptions: A new program needs a loop before WriteLine can compile.

## Reference record

- `install`: [Install the .NET SDK on Windows](https://learn.microsoft.com/en-us/dotnet/core/install/windows); .NET 10 / C# 14; checked 2026-11-17. The SDK includes development tools; a runtime-only installation is insufficient for creating projects.
- `new-project`: [Create a project with dotnet new](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-new); .NET 10 / C# 14; checked 2026-11-17. The console template creates a project in the chosen output directory.
- `top-level`: [Top-level C# statements](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/program-structure/top-level-statements); .NET 10 / C# 14; checked 2026-11-17. A new console template can execute statements in Program.cs without writing Main.
- `run`: [Build and run with dotnet run](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-run); .NET 10 / C# 14; checked 2026-11-17. dotnet run builds the project unless no-build is requested.
