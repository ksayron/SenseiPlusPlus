"""Original 17 November demo revisions; v1 authoring is retained unchanged."""
def improve_demo(modules, create, block, ref, learn):
    def add(*args, **kwargs):
        modules.append(create(*args, **kwargs))
    def source(key, title, path, summary, version=".NET 10 / C# 14"):
        result = ref(key, title, learn(path), summary, version)
        result["checkedOn"] = "2026-11-17"
        return result

    def section(title, *paragraphs):
        return [block("heading", title)] + [block("paragraph", p) for p in paragraphs]

    def code(text, language="csharp"):
        return block("code", text, language=language)

    def lesson(d, outcomes, steps, lab, checks):
        d["description"] = " ".join(outcomes)
        d["lesson"] = [block("heading", d["title"]), block("heading", "What you will be able to do"),
                       block("list", "", items=outcomes)] + steps
        d["lesson"] += section("Try it beyond the quiz", lab)
        d["lesson"] += [block("heading", "Check your work"), block("list", "", items=checks)]
        d["lesson"] += [block("paragraph", "Run this lab in your own environment. Sensei saves your practice answers; check the program against the expected results below."),
                        block("heading", "References")]
        d["lesson"] += [block("link", r["title"], url=r["url"]) for r in d["references"]]

    def polish(d, rows):
        """Each criterion/hint diagnoses the particular scenario, not a template."""
        assert len(rows) == len(d["scenarios"])
        for scenario, (title, expectation, hint, misconception, refs) in zip(d["scenarios"], rows):
            scenario["title"] = title
            scenario["hints"] = [hint]
            scenario["rubric"]["criteria"] = [dict(key="reasoning", expectation=expectation, referenceKeys=refs)]
            scenario["rubric"]["misconceptions"] = [misconception]
            if d["difficulty"] != "Advanced":
                scenario["rubric"]["acceptedAlternatives"] = []

    # Re-author the original first step using the same stable pack/concept keys.
    # add() supplies the existing transport; the old generated v1 remains intact.
    modules.pop(0)
    add("first-program", "Your first C# program: run, change and repair", "Beginner", "Foundations", [],
        ["Check that a .NET SDK is available.", "Create, run and change one console program.", "Recognize and repair a compiler error."], [], "", "",
        [source("install", "Install the .NET SDK on Windows", "dotnet/core/install/windows", "The SDK includes development tools; a runtime-only installation is insufficient for creating projects."),
         source("new-project", "Create a project with dotnet new", "dotnet/core/tools/dotnet-new", "The console template creates a project in the chosen output directory."),
         source("top-level", "Top-level C# statements", "dotnet/csharp/fundamentals/program-structure/top-level-statements", "A new console template can execute statements in Program.cs without writing Main."),
         source("run", "Build and run with dotnet run", "dotnet/core/tools/dotnet-run", "dotnet run builds the project unless no-build is requested.")],
        ("You changed Program.cs but your next run still prints the old greeting. You used dotnet run --no-build. Explain what to try and why.", "Save Program.cs, run dotnet run without --no-build, and check that the terminal is in the intended project directory. --no-build can execute an earlier successful build; it does not compile the edit."),
        ("Program.cs contains exactly these two statements. What two lines does dotnet run print after a successful build?", 'Console.WriteLine("Hello, Sensei!");\nConsole.WriteLine("I changed the program.");', ["Hello, Sensei! followed by I changed the program.", "Only I changed the program.", "The source code itself, including Console.WriteLine."], 0, "The statements execute from top to bottom. Each WriteLine writes its string contents and then ends the line; quotes are source syntax."),
        ("Select all supported statements about this new console project.", ["The SDK provides tools to create and build the project.", "dotnet run normally builds before running.", "Saving invalid C# source guarantees that it can execute.", "A runtime-only installation provides all SDK project-creation tools."], [0, 1], "The SDK includes development tools. A saved file still has to compile, and dotnet run can stop at a compiler error."),
        ("Start in a new practice directory with a working SDK. Create the project first, enter its folder, replace and save Program.cs, then build and run it using dotnet run.", ["Run dotnet new console --framework net10.0 --output HelloSensei.", "Change directory to HelloSensei.", "Replace and save Program.cs.", "Run dotnet run from HelloSensei."], "The last command uses the project in the current folder and builds the saved source."),
        ("Match the item to its role in this exercise.", [("Program.cs", "The C# source file you edit."), ("dotnet new console", "Create a console project from a template."), ("dotnet run", "Build and execute the project by default.")], "A source file, project creation and program execution are separate parts of the workflow."),
        ("This is the entire Program.cs in a normal console project. Find the listed compiler error.", 'Console.WriteLine("Hello, Sensei!")', ["The statement is missing its ending semicolon.", "Every console program must contain a loop.", "WriteLine cannot print text."], [0], 'Add ; after the closing parenthesis, save, and run again: Console.WriteLine("Hello, Sensei!");. A compiler diagnostic prevents this edited source from running.'))
    first = modules.pop()
    first["definition"]["revision"] = 2
    modules.insert(0, first)
    d = first["definition"]
    lesson(d, ["Check that a .NET SDK is available.", "Create, run and change one console program.", "Recognize and repair a compiler error."],
        section("1. Check your tools", "You need a terminal, a text editor and the .NET 10 SDK. The SDK creates and builds programs; a runtime-only installation runs existing programs. On Windows, use Microsoft's SDK installer linked below and choose your computer's architecture. On macOS or Linux, follow the corresponding installation link from that page.",
                "Open a new terminal after installation. Run the command below. At least one 10.x SDK should appear. If dotnet is not recognized, reopen the terminal and check the installation/PATH. If only runtimes are installed, install the SDK. Inside an existing repository, a global.json file can select a different SDK; use a separate practice directory for this exercise.")
        + [code("dotnet --list-sdks", "text")]
        + section("2. Create and run", "Open a new empty practice directory, outside the Sensei repository. Run these commands one line at a time. The first creates a HelloSensei folder; the second enters it. The first run may restore project files and need network access. A restore/network error is different from an error in your C# statements.")
        + [code("dotnet new console --framework net10.0 --output HelloSensei\ncd HelloSensei\ndotnet run", "text")]
        + section("What should happen?", 'The generated template prints Hello, World! as application output. Build or restore messages may appear before it. The directory contains Program.cs (your source) and HelloSensei.csproj (project settings). If the command cannot find a project, check that your terminal is inside HelloSensei.')
        + section("3. Make a visible change", "Open Program.cs. Replace its contents with the two lines below, save the file, then run dotnet run again. Console.WriteLine sends text to the terminal. Quotes delimit a string in source; they are not printed. The semicolon ends the statement. Statements here execute from top to bottom. This template uses top-level statements, so you can start without writing a Main method.")
        + [code('Console.WriteLine("Hello, Sensei!");\nConsole.WriteLine("I changed the program.");'), code("Hello, Sensei!\nI changed the program.", "text")]
        + section("4. Make and repair one error", "Remove the semicolon from the first statement and run again. Expect a compiler error, commonly CS1002. Your edited source cannot execute until it compiles. Read the file/line in the diagnostic, restore the semicolon and rerun. If the program runs but prints an unintended greeting, the source is valid and its behavior needs changing.",
                  "Use dotnet run while learning. --no-build skips compilation and can run stale output or fail when no build exists. It is useful only when you deliberately want the already-built version."),
        "Change the first greeting to include your name. Save and run. Introduce the missing-semicolon error once, read its diagnostic, repair it, and rerun.",
        ["The two chosen output lines appear in the expected order.", "The broken source fails to compile; the repaired source runs.", "You can identify the project directory and explain why --no-build can show stale output."])
    polish(d, [
        ("Saved source versus built output", "Name saving, rebuilding and checking the project directory as separate checks.", "Does --no-build compile the file you just edited?", "Saving a file automatically replaces every existing build.", ["run"]),
        ("Two statements, two output lines", "Give the two string contents in source order, without source-code punctuation.", "Read one WriteLine at a time; the quotes delimit the text.", "WriteLine prints the source statement rather than its string value.", ["top-level"]),
        ("SDK and run workflow", "Select SDK tooling and default build behavior; reject executable-invalid-source and runtime-only claims.", "Distinguish tools for building from tools for running.", "An installed runtime is the same as an installed SDK.", ["install", "run"]),
        ("Create, enter, edit, run", "Follow the explicitly requested project-directory workflow.", "Where will dotnet run look for this project?", "dotnet run searches arbitrary sibling folders for the edited file.", ["new-project", "run"]),
        ("Source and commands", "Distinguish the edited source file from creating and executing a project.", "One item is a file; the others are commands.", "Project creation and repeated execution are the same command.", ["new-project", "run"]),
        ("Repair a missing semicolon", "Identify the missing statement terminator and give a compiling correction.", "Compare the statement ending with the working lesson example.", "A new program needs a loop before WriteLine can compile.", ["top-level"]),
    ])

    # Three focused bridge topics before reference semantics.
    new_modules = []
    add("expressions-values", "Variables, expressions and integer division", "Beginner", "Foundations", ["first-program"], [], [], "", "",
        [source("operators", "Arithmetic operators", "dotnet/csharp/language-reference/operators/arithmetic-operators", "Integer division truncates toward zero; operand types determine the operation."),
         source("variables", "Built-in C# types", "dotnet/csharp/language-reference/builtin-types/built-in-types", "int, double, bool and string represent different kinds of values.")],
        ("A teammate expects double average = 5 / 2; to store 2.5. Explain the result and how to get a fractional division.", "Both operands are int, so division produces 2 before conversion to double. Use a floating-point operand, for example 5 / 2.0. Merely changing the receiving variable's type does not change the earlier operation."),
        ("What integer is printed?", "int count = 2;\ncount = count + 3;\nConsole.WriteLine(count * 2);", ["10", "7", "4"], 0, "Assignment stores 5 in count; the later multiplication prints 10. The old value 2 is replaced."),
        ("Select all true statements for these ordinary small values.", ["5 / 2 evaluates to integer 2.", "5 / 2.0 evaluates to floating-point 2.5.", "Assigning 5 / 2 to a double restores the discarded fraction.", "The = operator tests whether two values are equal."], [0, 1], "Operand types determine division. Assignment stores the computed result; == is an equality comparison."),
        ("Trace int count = 2; count = count + 3; Console.WriteLine(count); using this sequence.", ["Initialize count with 2.", "Read count and calculate 2 + 3.", "Store 5 back into count.", "Print the current value 5."], "The right-hand expression is evaluated before the assignment replaces the variable's value."),
        ("Match each expression to its value type.", [("3", "int"), ("3.0", "double"), ('"3"', "string")], "A digit, floating-point literal and quoted text can look similar but have different types."),
        ("For inputs 2 and 3, the result must be 2.5. Find the listed defect.", "double mean = (2 + 3) / 2;\nConsole.WriteLine(mean);", ["Both division operands are int, so the fraction is lost.", "double cannot hold a fractional number.", "Parentheses cannot group addition."], [0], "(2 + 3) / 2 is integer 2, then converted to double. Divide by 2.0 to preserve this fractional result."))
    new_modules.append(modules.pop())
    d = new_modules[-1]["definition"]
    lesson(d, ["Read a variable declaration and an assignment.", "Calculate a small expression step by step.", "Choose integer or fractional division deliberately."],
        section("1. Give a value a name", "In the HelloSensei project, replace Program.cs with the example below. int count = 2 declares an integer variable named count and stores 2. An assignment such as count = count + 3 reads the old value, calculates a result, then stores it. = assigns; == compares for equality.")
        + [code("int count = 2;\ncount = count + 3;\nConsole.WriteLine(count); // 5")]
        + section("2. Track the type as well as the value", "int holds whole numbers within a finite range. double represents approximate floating-point numbers; bool represents true or false; string represents text. A quoted digit is text, so do not assume it behaves like an integer. This lesson uses small positive numbers; overflow and floating-point accuracy need separate attention.")
        + [code('int quantity = 3;\ndouble half = 0.5;\nbool ready = true;\nstring label = "3";')]
        + section("3. Predict before running", "When both operands of / are integers, division truncates toward zero. A double variable receives the already-computed result. Make at least one operand floating point when the fraction is required. Parentheses group the addition before division.")
        + [code("Console.WriteLine(5 / 2);       // 2\nConsole.WriteLine(5 / 2.0);     // 2.5 (display separator depends on culture)\ndouble result = (2 + 3) / 2;  // numeric value 2\nConsole.WriteLine(result);")],
        "Create a small quantity-and-price calculation using integers. Then compute the mean of 2 and 3 with a fractional result. Predict each numeric result before running.",
        ["Changing quantity changes the calculated total.", "You can explain why assigning integer division to double does not restore a fraction.", "The mean has numeric value 2.5; a comma or dot in the console can depend on culture."])

    add("decisions-loops", "Conditions and loops: trace one step at a time", "Beginner", "Foundations", ["expressions-values"], [], [], "", "",
        [source("selection", "Selection statements", "dotnet/csharp/language-reference/statements/selection-statements", "if chooses a branch based on a Boolean expression."),
         source("iteration", "Iteration statements", "dotnet/csharp/language-reference/statements/iteration-statements", "A for loop initializes once, checks its condition and runs its iterator after each body.")],
        ("A for loop starts with i = 0 and condition i < 0. Explain whether its body executes and what makes this different from do/while.", "The for condition is false before the first iteration, so the body executes zero times. A do/while checks after its body, so it executes at least once."),
        ("What integer is printed?", "int total = 0;\nfor (int i = 0; i < 3; i++)\n{\n    total = total + i;\n}\nConsole.WriteLine(total);", ["3", "6", "2"], 0, "The body sees i = 0, 1 and 2, producing totals 0, 1 and 3. The check for i = 3 is false."),
        ("Select all supported statements.", ["An if condition must produce a Boolean value.", "A for body can execute zero times.", "i < 3 includes the iteration where i equals 3.", "The for initializer runs before every iteration."], [0, 1], "The initializer runs once. A false first condition skips the body, and < excludes the upper boundary."),
        ("For a loop whose first condition is true, order the first iteration through its next condition check.", ["Run the initializer once.", "Check the condition: true.", "Execute the body.", "Run the iterator.", "Check the condition again."], "The iterator runs after the body; the condition determines whether another body execution occurs."),
        ("Match the loop part to its role.", [("int i = 0", "Initialize the counter once."), ("i < 3", "Decide whether to enter the next iteration."), ("i++", "Increment after the body.")], "Separate initialization, admission and progress when tracing a loop."),
        ("The requirement is to print exactly 0, 1 and 2 on separate lines. Find the defect.", "for (int i = 0; i <= 3; i++)\n{\n    Console.WriteLine(i);\n}", ["The <= condition also admits i equal to 3.", "A counter cannot start at zero.", "WriteLine must run after the loop."], [0], "Use i < 3 for the required range. The current program prints four values, including 3."))
    new_modules.append(modules.pop())
    d = new_modules[-1]["definition"]
    lesson(d, ["Choose an if branch using a Boolean condition.", "Trace a for loop with a table.", "Check the first and last iteration of a range."],
        section("1. Choose a branch", "An if statement checks a bool expression. > compares values; == compares equality. Braces group statements into a block. With the input below only the else branch prints. Change quantity to 2 and predict the other branch before running.")
        + [code('int quantity = 0;\nif (quantity > 0)\n{\n    Console.WriteLine("Ready");\n}\nelse\n{\n    Console.WriteLine("Empty");\n}')]
        + section("2. Repeat with an explicit boundary", "The for initializer runs once. Before each body, check the condition; after the body, run the iterator. i++ increases i by one. With i < 3, the body receives 0, 1 and 2. A false condition on the first check means zero iterations.")
        + [code("int total = 0;\nfor (int i = 0; i < 3; i++)\n{\n    total = total + i;\n}\nConsole.WriteLine(total); // 3"), code("i before check | enter body? | total after body\n0              | yes         | 0\n1              | yes         | 1\n2              | yes         | 3\n3              | no          | unchanged", "text")]
        + section("3. Check the edge", "< excludes an equal upper boundary; <= includes it. Try limits 0, 1 and 3. A useful trace records the counter and accumulated state after each body. Predict the exact sequence, rather than assuming that a loop always runs once."),
        "Print the numbers from 0 up to an exclusive nonnegative limit. Add them into a total. Manually check limits 0, 1 and 3 and write the expected sequence before running.",
        ["Limit 0 prints no numbers and produces total 0.", "Limit 1 prints only 0 and produces total 0.", "Limit 3 prints 0, 1, 2 and produces total 3."])

    add("methods-results", "Methods: inputs, return values and validation", "Beginner", "Foundations", ["decisions-loops"], [], [], "", "",
        [source("methods", "Methods in C#", "dotnet/csharp/programming-guide/classes-and-structs/methods", "Parameters receive arguments; a return statement supplies a result to the caller."),
         source("parse", "Int32.TryParse", "dotnet/api/system.int32.tryparse?view=net-10.0", "TryParse reports conversion success separately from its output integer.")],
        ("Total prints 12 but returns 0. The caller stores its result in cost. Explain cost and how to separate calculation from display.", "cost is 0: printing does not provide the return value. Return the calculated value from Total, then let the caller print that result."),
        ("What integer is printed? The method is a local function in Program.cs.", "int Total(int quantity, int price) => quantity * price;\nint cost = Total(3, 4);\nConsole.WriteLine(cost + 1);", ["13", "12", "7"], 0, "Arguments 3 and 4 initialize the parameters. Total returns 12, and the caller prints 12 + 1."),
        ("Select the supported statements.", ["A method can return a value without printing it.", "TryParse can report invalid input without throwing a format exception.", "Console.WriteLine returns the number it displayed.", "A returned int is automatically displayed in the console."], [0, 1], "Returning supplies data to a caller; output is a separate operation. Check TryParse's success flag before accepting its output."),
        ("Follow this specified calculator workflow, rejecting invalid or negative quantity before calculation.", ["Read the quantity text.", "Use int.TryParse and reject conversion failure.", "Reject a negative quantity.", "Call Total with the validated quantity and unit price.", "Print the returned total."], "Parsing success and business validity are distinct checks; calculation consumes the accepted value."),
        ("Match each part to its role.", [("quantity parameter", "An input name inside the method."), ("return quantity * price", "Supply the computed result to the caller."), ("Console.WriteLine(cost)", "Display the caller's value.")], "Inputs, a result and output are separate responsibilities."),
        ("Total must return the product to its caller. Identify the defect.", "int Total(int quantity, int price)\n{\n    Console.WriteLine(quantity * price);\n    return 0;\n}", ["The return value is always 0, independently of the printed product.", "An int method cannot accept two parameters.", "Multiplication prints automatically without WriteLine."], [0], "Return quantity * price; the caller can print it. The current code can display 12 while returning 0."))
    new_modules.append(modules.pop())
    d = new_modules[-1]["definition"]
    lesson(d, ["Pass arguments to a small method.", "Use its return value separately from console output.", "Reject invalid quantity text before calculating."],
        section("1. Name a calculation", "A method names an operation with inputs and a result. In this small Program.cs, Total is a local function: it can be declared alongside the top-level statements. int before its name is its return type; quantity and price are parameters. Total(3, 4) supplies the arguments 3 and 4. The => form returns the expression's result.")
        + [code("int Total(int quantity, int price) => quantity * price;\nint cost = Total(3, 4);\nConsole.WriteLine(cost); // 12")]
        + section("2. Separate result and output", "return supplies a value to the caller. Console.WriteLine displays a value and returns no value (void). A method that prints 12 and returns 0 gives its caller 0. Keeping the calculation separate lets you check several inputs without reading console input every time.")
        + section("3. Validate text at the boundary", "Console.ReadLine may return null, and text such as cats is not an integer. int.TryParse returns a bool success flag and assigns the parsed integer through out. A successful conversion can still produce an invalid business value, such as a negative quantity. The return; statement below exits the top-level program on the rejected path. Use small test inputs here; a real calculator also needs an explicit maximum and overflow policy.")
        + [code('int Total(int quantity, int price) => quantity * price;\nConsole.WriteLine("Quantity?");\nstring? text = Console.ReadLine();\nif (!int.TryParse(text, out int quantity) || quantity < 0)\n{\n    Console.WriteLine("Enter a nonnegative whole number.");\n    return;\n}\nConsole.WriteLine(Total(quantity, 4));')],
        "Run the calculator with 0, 1, 3, cats and -1 in separate runs. Add one direct Total(2, 4) check without reading input. Explain how a parse failure differs from a successfully parsed negative quantity.",
        ["Quantities 0, 1 and 3 produce totals 0, 4 and 12.", "cats and -1 produce the validation message and no total.", "Calling Total(2, 4) returns 8 without printing from the function."])

    for module in new_modules:
        d = module["definition"]
        # The cases above have explanatory keys; keep their rubric equally concrete.
        for s in d["scenarios"]:
            s["title"] = {"Flashcard": "Explain the mechanism", "Prediction": "Trace the worked values", "MultipleChoice": "Check the language rules", "Ordering": "Follow the stated workflow", "Matching": "Distinguish the language elements", "BugSpotting": "Find the stated contract violation"}[s["type"]]
            s["rubric"]["criteria"][0]["expectation"] = s["evaluation"]["referenceAnswer"][:1900]
            s["rubric"]["misconceptions"] = [s["evaluation"]["explanation"]]
            s["hints"] = [{"expressions-values": "Track each operand's type and compute the right-hand expression before assignment.", "decisions-loops": "Write down the condition result before each possible body execution.", "methods-results": "Follow the returned value into the caller separately from anything printed."}[module["key"]]]
    modules[1:1] = new_modules

    values = next(m for m in modules if m["key"] == "values-null")
    values["prerequisites"] = ["methods-results"]
    d = values["definition"]
    d["revision"] = 2
    for r in d["references"]:
        r["checkedOn"] = "2026-11-17"
    # Keep the technically valid v1 questions; bridge the missing list/null vocabulary.
    lesson(d, ["Distinguish an integer copy from a copied list reference.", "Trace mutation separately from reassignment.", "Protect a nullable input with a real check."],
        section("1. Start with a plain value", "You already assigned integers in the previous lessons. Assignment copies the integer value into a second variable. Changing b later does not change a.")
        + [code("int a = 4;\nint b = a;\nb = 9;\nConsole.WriteLine(a); // 4")]
        + section("2. Name one shared object", "List<int> is a growable list of integers. new creates an object; braces supply its initial items. Add changes the existing list and Count reads its number of items. In a normal .NET console template the required namespace is imported implicitly. Copying a list variable copies its reference, so two names can address one list.")
        + [code("var a = new List<int> { 4 };\nvar b = a;\nb.Add(5);\nConsole.WriteLine(a.Count); // 2\nb = new List<int> { 9 };\nConsole.WriteLine(a.Count); // still 2")]
        + section("Pause and trace", "After b = a there is one list and two references. Add mutates that shared object. The later b = new List<int> { 9 } creates a second list and rebinds b; a still references the first list. Draw two variable boxes and the object each points to.")
        + section("3. Recognize a missing value", "null means a reference has no object. string? says that a string input may be null. The null check below returns before the dereference name.Length. A nullable annotation helps compiler analysis; ! only suppresses a warning and adds no runtime guard.")
        + [code("int LengthOrZero(string? name)\n{\n    if (name is null) return 0;\n    return name.Length;\n}\nConsole.WriteLine(LengthOrZero(null));   // 0\nConsole.WriteLine(LengthOrZero(\"Ada\")); // 3")]
        + section("4. Extend the model carefully", "A struct can contain a list reference too. Copying that struct copies the reference without recursively cloning the list. string is a reference type with immutable contents: rebinding a string variable does not mutate its former string. Value/reference semantics do not imply a universal stack/heap placement rule."),
        "Run the integer and list traces, predicting each result first. Draw the references after Add and after reassignment. Run LengthOrZero with null, an empty string and Ada.",
        ["The integer a remains 4 after rebinding b.", "The original list has two items both before and after b is rebound.", "The length results are 0, 0 and 3; explain which path protects the null dereference."])
    polish(d, [
        ("A struct copy can share a list", "Distinguish a copied struct from the object reached by its copied reference field.", "Does copying a reference create a second List object?", "A struct copy recursively clones every reachable reference-type object.", ["value-types", "reference-types"]),
        ("Mutation versus reassignment", "Trace the shared Add, then the rebind of b; a still points to its two-item list.", "Draw the list referenced by a after each statement.", "Reassigning b also replaces the object referenced by a.", ["reference-types"]),
        ("Copies and null suppression", "Accept value/reference copying; reject runtime creation by ! and automatic deep copies.", "What runtime operation does ! add?", "The null-forgiving operator creates a missing object.", ["value-types", "reference-types", "nullable"]),
        ("Validate the value being dereferenced", "Check null before Trim, then validate the trimmed result before reading its length.", "Which operation first dereferences the incoming string?", "Trimming null is safe because the variable was annotated nullable.", ["nullable"]),
        ("Reference operations", "Separate copying a reference, mutating its object and rebinding a variable.", "Does the operation target the variable or its current list?", "Assignment and Add both replace every reference to the list.", ["reference-types"]),
        ("Accept a real null guard", "Choose No issue: null returns before the later Length access.", "Can the null branch reach name.Length?", "Any nullable parameter necessarily makes the later guarded dereference unsafe.", ["nullable"]),
    ])

    for key in ("async-cancellation", "messaging-idempotency"):
        d = next(m["definition"] for m in modules if m["key"] == key)
        d["revision"] = 2
        for r in d["references"]:
            r["checkedOn"] = "2026-11-17"
        if key == "async-cancellation":
            d["scenarios"][2]["interaction"]["choices"] = [
                {**c, "text": "A discarded Task automatically propagates its later failure to the caller."} if c["id"] == "c3" else c
                for c in d["scenarios"][2]["interaction"]["choices"]]
            d["scenarios"][2]["evaluation"]["explanation"] = "An ordinary async Task method runs synchronously until it reaches an incomplete await. Cancellation is cooperative. Observe the task to receive its eventual outcome; cancelling a local HTTP operation does not prove a remote rollback."
            lesson(d, ["Follow the result and failure represented by a Task.", "Pass and observe a cooperative cancellation request.", "Separate local cancellation from remote business outcome."],
                section("1. A task represents an outcome", "A Task represents completion or failure; Task<T> also supplies a result. Calling an ordinary async Task method starts executing its body synchronously until an incomplete await is reached. await observes completion and resumes the caller with the result or exception. Awaiting an already completed task can continue immediately; async does not promise a new thread.")
                + [code("static Task<int> LoadAsync() => Task.FromResult(7);\nint value = await LoadAsync();\nConsole.WriteLine(value + 1); // 8")]
                + section("2. Keep ownership of required work", "If a response promises that a save has finished, return or await the task that represents that save. Discarding it with _ = does not make it durable or propagate a later failure to the caller. Background processing needs an explicit lifetime and, when durability is required, a durable handoff.")
                + section("3. Request cancellation, then observe", "A CancellationToken carries a request. Participating APIs inspect it and can stop cooperatively; requesting cancellation is not the same as observing a cancelled outcome. Dispose the source after the operation's outcome has been observed. This complete console example deterministically cancels before calling Delay, so it does not rely on a race between a short timer and the operation.")
                + [code('using var source = new CancellationTokenSource();\nsource.Cancel();\ntry\n{\n    await Task.Delay(1000, source.Token);\n    Console.WriteLine("Finished");\n}\ncatch (OperationCanceledException) when (source.IsCancellationRequested)\n{\n    Console.WriteLine("Cancelled");\n}')]
                + section("4. Handle an uncertain remote outcome", "If an HTTP payment request is cancelled after being sent, the server may already have committed it. Local cancellation is not evidence of rollback. Preserve the operation identity and use the remote status/idempotency contract to reconcile. Task.WhenAll observes a group of tasks; it does not make shared mutable dependencies safe for concurrent use."),
                "Run the completed-task and pre-cancelled Delay examples. Remove source.Cancel and observe normal completion. In a separate design note, show a server commit followed by a lost response and state how you would reconcile the operation.",
                ["The result example prints 8.", "With pre-cancellation the second example prints Cancelled and not Finished.", "Without cancellation it prints Finished after the delay.", "Your timeline allows a committed remote effect even when the local caller stops waiting."])
            polish(d, [
                ("Cancellation is not remote rollback", "Describe the uncertain remote commit and reconciliation using operation identity and the remote contract.", "Could the server commit before it notices that the caller stopped waiting?", "A cancelled local payment request proves that no remote payment exists.", ["cancellation", "async"]),
                ("Await a completed result", "Obtain 7 from the task, then add 1 in the caller.", "Does await yield a Task<int> or its integer result here?", "await prints or returns the task object instead of its result.", ["async"]),
                ("Task and cancellation guarantees", "Separate synchronous progress before an incomplete await, cooperative cancellation and observed completion.", "Who receives a late failure when the only task representing the work is discarded?", "Discarding a task propagates its later failure or makes it durable.", ["async", "cancellation"]),
                ("Own the cancellation lifecycle", "Create the source before passing its token; observe the terminal result after requesting cancellation.", "Does Cancel tell you how the operation actually ended?", "Requesting cancellation is equivalent to waiting for cancelled completion.", ["cancellation"]),
                ("Task APIs have different roles", "Distinguish awaiting one operation, carrying cancellation and observing a task group.", "A token requests; an await observes.", "Task.WhenAll makes every shared dependency thread-safe.", ["async", "cancellation"]),
                ("Return the required save task", "Identify that CompletedTask is disconnected from the required SaveAsync outcome.", "Which task does the caller receive?", "Assigning a Task to _ creates a durable background job.", ["async"]),
            ])
        else:
            d["references"][0]["sourceVersion"] = "RabbitMQ 4.4 documentation, AMQP 0-9-1 manual acknowledgements"
            d["scenarios"][3]["prompt"][0]["text"] = "Assume one database owns the receipt and business effect, with a unique (consumer, message ID) key. A new message has not been processed. Use one transaction for its receipt and effect, then acknowledge after commit. Order this specified protocol."
            d["scenarios"][5]["prompt"][0]["text"] = "Requirement: when processing is interrupted before the order update commits, the delivery must remain eligible for retry. Assume manual acknowledgement, a retry-capable queue, and the only consumer below. Find the defect."
            lesson(d, ["Distinguish broker acceptance from consumer completion.", "Commit a database receipt and effect atomically.", "Explain duplicate delivery and the outbox relay crash window."],
                section("1. Name the two acknowledgements", "Publisher confirms describe the broker's acceptance according to its queue/publish contract. Consumer acknowledgements tell the broker that a delivery is handled. They are independent: a publisher confirm says nothing about a consumer's committed business effect. This lesson assumes manual acknowledgements and a retry-capable queue; it does not claim all broker configurations retain messages forever.")
                + section("2. Trace a duplicate", "A consumer can commit its database effect and crash before acknowledging. The unacknowledged delivery can then be redelivered. The database has already changed; blindly repeating a debit or counter increment can apply the effect twice.")
                + [code("1. Receive message M.\n2. Commit the database effect for M.\n3. Crash before acknowledgement.\n4. Receive M again; the earlier effect is still committed.", "text")]
                + section("3. Put receipt and effect in one boundary", "For an effect entirely owned by one database, use a unique key such as (consumer, message ID). In one transaction, insert the receipt and apply the effect; commit before acknowledging. Concurrent deliveries must contend on the durable unique constraint, not an in-memory check. On a duplicate conflict, roll back that attempt, verify the existing committed receipt and acknowledge without repeating the effect. A rollback must leave neither a completed receipt nor the effect.",
                          "Use stable message identity and validate conflicting reuse of an ID when your protocol requires it. Choose a receipt-retention policy that covers the supported replay window. An HTTP call, email or other external effect is outside this local transaction and needs its own idempotency or reconciliation contract.")
                + section("4. Close the local outgoing-event gap", "An outbox stores the business update and outgoing event intent in the same local database transaction. A relay publishes committed intents and records delivery only after an appropriate confirmation. If it crashes after publishing but before saving that mark, it can publish again. Consumers still need duplicate handling; ordering, unroutable-message handling and schema compatibility remain explicit design choices.")
                + [code("Local transaction: save order + outgoing event M; commit.\nRelay: publish M -> observe confirmation -> record delivery.\nCrash after confirmation, before delivery mark: M may be published again.", "text")],
                "In a disposable database, store a receipt and counter increment in one transaction. Replay one ID twice, then simulate a rollback and retry. Write separate relay timelines for a crash before publish and after confirmation but before marking delivery.",
                ["Replaying the committed ID leaves the counter incremented once.", "A rolled-back attempt leaves no completed receipt and can be retried.", "Two concurrent deliveries cannot both commit the same unique receipt.", "Your relay timeline permits republishing, and your consumer handles it."])
            polish(d, [
                ("The relay's duplicate window", "Explain republishing after a missing sent mark and connect stable event identity to the consumer's durable effect.", "What evidence of the publish survived in the relay's database?", "A publisher confirm proves exactly-once consumer business processing.", ["acks", "outbox"]),
                ("Commit followed by redelivery", "Allow a second business effect when a committed message is retried without deduplication.", "Which state survives the crash: the database commit or the unobserved acknowledgement?", "Redelivery rolls back the consumer's earlier committed database change.", ["acks"]),
                ("Local atomicity and duplicate policy", "Accept stable identity and a transactional outgoing intent; reject no-duplicates and consumer-completion claims.", "Which part of the path does the publisher confirmation actually cover?", "An outbox removes every downstream duplicate.", ["acks", "outbox"]),
                ("Receipt and effect before acknowledgement", "Follow the stated single-database protocol: unique receipt and effect commit together before ack.", "Could a crash leave a completed receipt without the effect?", "A separately committed receipt is sufficient even if the effect later rolls back.", ["acks", "outbox"]),
                ("Three persistence boundaries", "Map publisher confirms, consumer acknowledgements and the local outbox transaction to their separate guarantees.", "Which mechanism owns the local database update plus outgoing intent?", "The broker acknowledgement commits an application's database transaction.", ["acks", "outbox"]),
                ("An early ack can lose the retry", "Identify the crash window after ack but before the required order commit.", "What would the broker still owe the consumer after receiving ack?", "A manual acknowledgement can safely precede the required durable effect.", ["acks"]),
            ])

    return modules
