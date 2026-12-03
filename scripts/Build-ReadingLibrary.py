"""Bilingual reference readings, organized after the selected Metanit chapters.

Run after an intentional content edit; --check checks generated resources only.
Sources explain mechanisms; none of these materials is an assignment.
"""
from pathlib import Path
import json
import sys
from copy import deepcopy
from ReadingLibraryRussian import GROUPS, READINGS

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading'
CHECKED = '2026-12-02'
NODES = []
PACKS = []
EXAMPLES = []

def group(key, name, description, parent='csharp'):
    NODES.append(dict(key=key, name=name, description=description, parent=parent, prerequisites=[]))

def lesson(key, parent, title, explanation, code, behavior, limits, sources, prerequisites=(), related=(), language='csharp', expected=None):
    description = explanation.split('. ')[0].rstrip('.') + '.'
    NODES.append(dict(key=key, name=title, description=description, parent=parent, prerequisites=list(prerequisites)))
    refs = [dict(key=f'source-{i+1}', title=name, url=url, section=name, sourceVersion='C#/.NET 10 compatible summary; source checked '+CHECKED,
                 checkedOn=CHECKED, summary='Reference for '+title.lower()+'. The explanation and example here are independently authored.') for i,(name,url) in enumerate(sources)]
    blocks = [dict(kind='heading', text=title), dict(kind='paragraph', text=explanation)]
    if code:
        blocks += [dict(kind='heading', text='Example'), dict(kind='code', text=code.strip(), language=language), dict(kind='paragraph', text=behavior)]
    blocks += [dict(kind='heading', text='Limits and common mistakes'), dict(kind='paragraph', text=limits)]
    if prerequisites:
        blocks += [dict(kind='paragraph', text='Prerequisites: '+', '.join(next(n['name'] for n in NODES if n['key']==p) for p in prerequisites)+'. Topic links appear below the reading.')]
    blocks += [dict(kind='heading', text='Sources')]+[dict(kind='link', text=r['title']+' — Metanit' if 'metanit.com' in r['url'] else r['title']+' — Microsoft', url=r['url']) for r in refs]
    PACKS.append(dict(key='reading-'+key, revision=1, title=title, locale='en', conceptKey=key, conceptName=title, description=description,
                      lesson=blocks, references=refs, scenarios=[], difficulty='Beginner' if parent.startswith(('csharp-01','csharp-02','csharp-03')) else 'Intermediate'))
    if code and language=='csharp': EXAMPLES.append(dict(key=key, code=code.strip(), expected=expected))
    for other in related:
        # Related links are resolved by the installer manifest, separately from prerequisites.
        NODES[-1].setdefault('related',[]).append(other)

group('csharp','C#','C# language fundamentals and practical .NET reading materials.',None)
group('csharp-01-introduction','Introduction to C#','The language, .NET SDK, projects and program execution.')
group('csharp-02-basics','Programming basics','Types, expressions, control flow, arrays and methods.')
group('csharp-03-types','Classes, structures and namespaces','Objects, member access, value/reference semantics and nullability.')
group('csharp-04-oop','Object-oriented programming','Inheritance, virtual dispatch and generic types.')
group('csharp-05-exceptions','Exception handling','Catch, throw, finally and failure boundaries.')
group('csharp-06-delegates','Delegates, events and lambdas','Callable values and captured variables.')
group('csharp-07-interfaces','Interfaces','Contracts and interchangeable implementations.')
group('csharp-10-collections','Collections','Lists, dictionaries and enumeration.')
group('csharp-14-concurrency','Multithreading and TPL','Shared state, synchronization and task cancellation.')
group('csharp-16-async','Asynchronous programming','Tasks, await, completion, errors and cancellation.')
group('csharp-17-linq','LINQ','Query composition, enumeration and materialization.')
group('csharp-21-resources','Memory and resource management','Managed references and deterministic disposal.')
group('csharp-30-aspnet','ASP.NET Core','HTTP applications and service composition.')
group('csharp-30-aspnet-01-basics','ASP.NET Core fundamentals','Requests, responses, middleware and endpoints.','csharp-30-aspnet')
group('csharp-30-aspnet-03-di','Dependency injection','Registration, resolution and lifetimes.','csharp-30-aspnet')
group('csharp-40-efcore','Entity Framework Core','Data operations, queries and durable database rules.')
group('csharp-40-efcore-01-introduction','Introduction to EF Core','DbContext and saving changes.','csharp-40-efcore')
group('csharp-40-efcore-06-queries','Queries and LINQ to Entities','Server-side queries, projection and tracking.','csharp-40-efcore')
group('csharp-50-data','Data and transaction fundamentals','Constraints and transaction boundaries supplement the EF Core readings.')
group('csharp-60-testing','Behavioral testing','Observable contracts and failure cases; supplemental reading.')

lesson('csharp-01-01-program','csharp-01-introduction','Program structure and execution',
       'C# source is compiled into an application. A project file selects its target framework and dependencies; the installed .NET SDK provides build tools. Top-level statements are a concise entry point for a console project. Compilation checks syntax and types before execution, but cannot establish that the program meets its intended behavior.',
       'string name = "Ada";\nConsole.WriteLine($"Hello, {name}!");',
       'The variable holds a string. Interpolation inserts its value into the output, which is Hello, Ada! followed by a newline. In a console project, dotnet run builds when needed and then executes the application.',
       'A source file is not a project. Create a console project with dotnet new console, place the statements in Program.cs, and run from that project directory. Keep the project on its existing .NET 10 target; a newer tutorial version does not require an SDK upgrade. A successful build does not prove the output is correct.',
       [('First program with .NET CLI','https://metanit.com/sharp/tutorial/1.3.php'),('Program structure','https://metanit.com/sharp/tutorial/1.5.php')],expected='Hello, Ada!')

lesson('csharp-03-03-values','csharp-03-types','Value copies and shared references',
       'Assignment copies the value stored in a variable. For a value type, that value contains the data of the value itself. For a reference type, the copied value is a reference to an object, so two variables can refer to the same object. This distinction describes observable copying and identity; it is not a universal rule about stack and heap locations.',
       'int first = 4;\nint second = first;\nsecond = 9;\nvar original = new Counter { Value = 4 };\nvar alias = original;\nalias.Value = 9;\nConsole.WriteLine($"{first}, {original.Value}");\nclass Counter { public int Value { get; set; } }',
       'The output is 4, 9. Changing second does not modify first. Changing the Counter through alias updates the same object seen through original. Assigning alias to a different Counter would instead change only that variable.',
       'A struct can contain references: copying the struct does not recursively clone those objects. Strings are reference types but immutable, so an operation that produces a changed string does not mutate a shared string object. Avoid explaining this behavior through a fixed allocation-location guarantee.',
       [('Value and reference types','https://metanit.com/sharp/tutorial/2.16.php'),('Value types: copy semantics','https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/value-types')],expected='4, 9')

lesson('csharp-16-01-await','csharp-16-async','Async, await and task completion',
       'A Task represents completion of an operation; Task<T> also supplies a result. An async method runs until an await needs an incomplete operation, then returns control to its caller. Await resumes the method when that operation completes and obtains the result or propagates its failure. Awaiting asynchronous I/O does not itself require a dedicated worker thread.',
       'Console.WriteLine(await DoubleLaterAsync(3));\nstatic async Task<int> DoubleLaterAsync(int value)\n{\n    await Task.Delay(10);\n    return value * 2;\n}',
       'The console entry point awaits the returned task. After the delay completes, the method returns 6 and the caller prints it. The delay models an asynchronously completed operation; it is not a measurement of a guaranteed scheduling interval.',
       'Async does not make CPU work parallel. Avoid blocking on .Result or .Wait() in an asynchronous request path. Prefer Task over async void except for required event-handler signatures, so callers can await completion and observe failures.',
       [('Async methods, async and await','https://metanit.com/sharp/tutorial/13.3.php'),('Asynchronous programming','https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/')],expected='6')

lesson('csharp-30-aspnet-03-02-lifetimes','csharp-30-aspnet-03-di','Service lifetimes and scopes',
       'A DI registration defines how a service is created and reused. Transient services are created on resolution, scoped services are reused inside a scope, and singleton services are reused by the container. In ASP.NET Core, a request normally has its own scope. A scope defines ownership as well as reuse for disposable services created by the container.',
       'using Microsoft.Extensions.DependencyInjection;\nvar services = new ServiceCollection();\nservices.AddScoped<RequestState>();\nusing var provider = services.BuildServiceProvider(validateScopes: true);\nusing var scope = provider.CreateScope();\nvar a = scope.ServiceProvider.GetRequiredService<RequestState>();\nvar b = scope.ServiceProvider.GetRequiredService<RequestState>();\nConsole.WriteLine(ReferenceEquals(a, b));\nclass RequestState { }',
       'Both resolutions occur in the same scope, so the output is True. Resolving from a second scope would produce another RequestState. Disposing a scope releases the disposable service instances it owns.',
       'This example needs the ASP.NET Core shared framework or the Microsoft.Extensions.DependencyInjection package. Do not capture a scoped service in a singleton. For background work, create and dispose an explicit scope for a unit of work; do not carry an HTTP request scope into detached work.',
       [('Dependency lifetimes','https://metanit.com/sharp/aspnet6/4.4.php'),('Scoped services in singleton objects','https://metanit.com/sharp/aspnet6/4.6.php')],expected='True')

lesson('csharp-02-01-variables','csharp-02-basics','Variables, constants and types',
       'A variable has a declared type and a current value. Its type controls permitted operations and assignments. The var keyword asks the compiler to infer a local variable type from its initializer; it does not make the variable dynamically typed. A const names a compile-time constant that cannot later be assigned another value.',
       'const int limit = 10;\nvar count = 3;\ncount += 2;\nstring label = "items";\nConsole.WriteLine($"{count} {label}; limit {limit}");',
       'The compiler infers count as int. The compound assignment changes it to 5. The string contains text rather than a number. The output is 5 items; limit 10.',
       'Initialize a local variable before reading it. var still requires a usable initializer and does not allow a later assignment of an unrelated type. For money, decimal is often appropriate, but rounding and currency rules remain application decisions.',
       [('Variables and constants','https://metanit.com/sharp/tutorial/2.25.php'),('Data types','https://metanit.com/sharp/tutorial/2.1.php')],expected='5 items; limit 10')

lesson('csharp-02-02-expressions','csharp-02-basics','Expressions and numeric conversions',
       'An expression produces a value with a type. Operand types determine numeric operations: dividing two integers performs integer division before any later conversion. Some conversions are implicit; a cast requests an explicit conversion and may lose information. Use checked when an integral conversion or arithmetic overflow must be reported rather than silently wrapped.',
       'int total = 7;\nint groups = 2;\nConsole.WriteLine(total / groups);\nConsole.WriteLine((double)total / groups);\nConsole.WriteLine((int)3.9);',
       'The output is 3, then 3.5, then 3 on separate lines. Converting one operand before division changes that operation to floating-point division. Casting the quotient after integer division would be too late to recover its fractional part.',
       'An integral division truncates toward zero; it does not round to the nearest integer. Floating-point arithmetic also has representation limits. A cast does not validate arbitrary user input; use parsing APIs and handle failure separately.',
       [('Numeric conversions','https://metanit.com/sharp/tutorial/2.2.php')],expected='3\n3.5\n3')

lesson('csharp-02-03-conditions','csharp-02-basics','Conditions and branching',
       'An if statement chooses a branch using a Boolean expression. An else belongs to its corresponding if and runs when that condition is false. The conditional operator selects a value from two expressions. A switch is useful when several named cases describe the same input.',
       'int stock = 2;\nbool reserved = false;\nif (stock > 0 && !reserved)\n    Console.WriteLine("Available");\nelse\n    Console.WriteLine("Unavailable");',
       'Both parts of the conjunction are true, so Available is printed. The && operator evaluates its right operand only when the left operand is true.',
       'Use comparison == rather than assignment = when testing equality. Add braces when a branch contains several statements. Handle boundary values explicitly; a successful example at a positive value does not establish behavior at zero or below.',
       [('if, else and the conditional operator','https://metanit.com/sharp/tutorial/2.5.php')],expected='Available')

lesson('csharp-02-04-loops','csharp-02-basics','Loops and iteration boundaries',
       'A for loop exposes initialization, a continuation condition and an update. A while loop checks its condition before each iteration; do/while checks afterward. A foreach enumerates elements without requiring the caller to maintain an index. The continuation condition determines whether the next body execution is allowed.',
       'int sum = 0;\nfor (int n = 1; n <= 3; n++)\n{\n    sum += n;\n}\nConsole.WriteLine(sum);',
       'The body runs for 1, 2 and 3, producing 6. After the update to 4, the condition becomes false and the loop ends.',
       'Check whether the upper bound is inclusive. An array index normally uses index < array.Length, not <=. A loop must eventually change its continuation condition or have an intentional exit. Modifying many collections during foreach invalidates their enumerator.',
       [('Loops','https://metanit.com/sharp/tutorial/2.6.php')],expected='6')

lesson('csharp-02-05-arrays','csharp-02-basics','Arrays and indexed access',
       'An array stores a fixed number of elements of one element type. Its indices start at zero and end at Length minus one. The array object is a reference type; assigning its variable to another variable shares the same array. Fixed length does not make the elements immutable.',
       'int[] scores = [4, 7, 9];\nscores[1] = 8;\nConsole.WriteLine($"{scores.Length}: {scores[1]}");\nConsole.WriteLine(string.Join(", ", scores));',
       'The array still has three elements. Replacing its second element produces 3: 8 and then 4, 8, 9.',
       'An index equal to Length is outside the array. Reference-type elements may initially be null. Use a collection such as List<T> when the element count must change; resizing an array creates another array and copies elements.',
       [('Arrays','https://metanit.com/sharp/tutorial/2.4.php')],expected='3: 8\n4, 8, 9')

lesson('csharp-02-06-methods','csharp-02-basics','Methods, results and validation',
       'A method gives a name and contract to a block of behavior. Parameters describe inputs, and a return type describes the result. A return exits the current method. Validate assumptions at the boundary where invalid input can be explained rather than allowing a later operation to fail ambiguously.',
       'Console.WriteLine(Half(8));\nstatic int Half(int value)\n{\n    if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));\n    return value / 2;\n}',
       'The argument 8 becomes the parameter value. Validation succeeds, and integer division returns 4 to the caller. A negative argument would throw instead of returning a result.',
       'Give a method a defined policy for invalid values. Exceptions are useful for violated contracts; TryParse-style results can be more suitable for expected input mistakes. Returning a value does not print it unless the caller explicitly does so.',
       [('Methods','https://metanit.com/sharp/tutorial/2.8.php')],expected='4')

lesson('csharp-02-07-parameters','csharp-02-basics','Parameters and passing by value',
       'Parameters are passed by value unless a reference-passing modifier is used. Passing an object normally copies its reference, so the method may mutate that object but cannot replace the caller variable by assigning its own parameter. A ref parameter aliases the caller variable; out requires the method to assign an output value.',
       'int value = 3;\nAddOne(value);\nConsole.WriteLine(value);\nstatic void AddOne(int number) { number++; }',
       'The parameter number receives a copy. Incrementing it leaves value unchanged, so the program prints 3.',
       'Do not confuse passing an object reference by value with passing a variable by reference. Prefer a returned result when that makes the contract clearer. Optional parameters and params change how arguments are supplied, not the fundamental copying behavior.',
       [('Method parameters','https://metanit.com/sharp/tutorial/2.9.php')],expected='3')

lesson('csharp-03-01-classes','csharp-03-types','Classes, objects and constructors',
       'A class defines the members of a reference type; an object is one instance. A constructor establishes an initial state. Instance members belong to a particular object, while static members belong to the type. Several variables may refer to the same object, and several objects may have equal data without sharing identity.',
       'var book = new Book("C# notes");\nConsole.WriteLine(book.Title);\nclass Book\n{\n    public string Title { get; }\n    public Book(string title) { Title = title; }\n}',
       'new creates a Book and invokes its constructor. The constructor sets the read-only-from-outside property. Reading Title prints C# notes.',
       'Default field values are not always valid application state. Validate constructor arguments when required. Avoid putting shared mutable state in static fields merely to make it easier to access.',
       [('Classes and objects','https://metanit.com/sharp/tutorial/3.1.php'),('Constructors','https://metanit.com/sharp/tutorial/3.35.php')],expected='C# notes')

lesson('csharp-03-02-properties','csharp-03-types','Properties and access modifiers',
       'Properties expose controlled read and write operations. Access modifiers define which code may use a member. A public property with a private setter lets callers read a value while reserving mutation for the class. The compiler can generate a backing field for an auto-property.',
       'var counter = new Counter();\ncounter.Increment();\nConsole.WriteLine(counter.Value);\nclass Counter\n{\n    public int Value { get; private set; }\n    public void Increment() { Value++; }\n}',
       'Value starts at its default integer value, zero. The method updates it to 1. External code can read it, but cannot directly assign counter.Value.',
       'A private setter alone does not make the whole object immutable. A property returning a mutable collection may still expose changes to that collection. Keep expensive operations and surprising side effects out of ordinary property getters.',
       [('Properties','https://metanit.com/sharp/tutorial/3.4.php'),('Access modifiers','https://metanit.com/sharp/tutorial/3.2.php')],expected='1')

lesson('csharp-03-04-null','csharp-03-types','Nullability and null operators',
       'A nullable reference annotation such as string? expresses that null is permitted and enables compiler flow analysis. It does not add a runtime wrapper or prevent all nulls. A nullable value type such as int? represents an optional value. The ?. operator accesses a member only for a non-null receiver; ?? supplies a fallback for null.',
       'string? name = null;\nint length = name?.Length ?? 0;\nConsole.WriteLine(length);\nname = "Ada";\nConsole.WriteLine(name.Length);',
       'The null-conditional result has no length value, so the fallback produces 0. After assigning Ada, flow analysis knows name is non-null and its length is 3.',
       'The null-forgiving ! operator only suppresses a compiler warning; it performs no runtime check. Treat warnings as contract feedback rather than suppressing them reflexively. A fallback should have a meaningful application interpretation.',
       [('Null and reference types','https://metanit.com/sharp/tutorial/3.50.php')],expected='0\n3')

lesson('csharp-03-05-namespaces','csharp-03-types','Namespaces and project dependencies',
       'A namespace organizes type names and helps avoid collisions. A using directive lets source code refer to a type by a shorter name. It does not install a package, add a project reference or load a dependency. The project must reference the assembly that supplies an external type.',
       'using System.Text;\nvar text = new StringBuilder();\ntext.Append("C#");\ntext.Append(" notes");\nConsole.WriteLine(text.ToString());',
       'The directive allows StringBuilder instead of System.Text.StringBuilder. Appending changes the builder, and ToString creates the resulting string C# notes.',
       'A folder name does not itself establish a C# namespace. A using statement for resource disposal is a different language construct. Keep namespace organization separate from deciding the deployment or assembly boundary.',
       [('Program structure','https://metanit.com/sharp/tutorial/1.5.php')],expected='C# notes')

lesson('csharp-04-01-inheritance','csharp-04-oop','Inheritance and virtual dispatch',
       'Inheritance lets a derived class extend an accessible base contract. A virtual member permits an override in a derived class. When called through a base reference, a virtual member dispatches to the implementation associated with the actual object. Hiding a member with new is different from overriding it.',
       'Animal animal = new Cat();\nConsole.WriteLine(animal.Sound());\nclass Animal { public virtual string Sound() => "unknown"; }\nclass Cat : Animal { public override string Sound() => "meow"; }',
       'The variable has declared type Animal, but refers to a Cat. The virtual call selects Cat.Sound and prints meow.',
       'A derived type should respect the observable promises of its base contract. Inheritance is not a general solution for sharing any code; composition can avoid an inappropriate type relationship. A non-virtual or hidden member does not follow the same dispatch rule.',
       [('Inheritance','https://metanit.com/sharp/tutorial/3.7.php'),('Virtual methods','https://metanit.com/sharp/tutorial/3.19.php')],expected='meow')

lesson('csharp-04-02-generics','csharp-04-oop','Generic types and constraints',
       'A generic type or method accepts type parameters so its operations can remain type-safe across several concrete types. A constraint states capabilities required from a type argument. It is checked at compile time and allows the generic body to use those capabilities without untyped object casts.',
       'Console.WriteLine(First(new[] { "Ada", "Lin" }));\nstatic T First<T>(IReadOnlyList<T> values)\n{\n    if (values.Count == 0) throw new ArgumentException("Empty list");\n    return values[0];\n}',
       'The compiler infers T as string. The return type is consequently string, and Ada is printed without a cast.',
       'A generic method must define its empty-input behavior just like an ordinary method. Add constraints only when needed; for example where T : IDisposable permits disposal but does not create instances or transfer ownership automatically.',
       [('Generic types','https://metanit.com/sharp/tutorial/3.12.php'),('Generic constraints','https://metanit.com/sharp/tutorial/3.38.php')],expected='Ada')

lesson('csharp-05-01-exceptions','csharp-05-exceptions','Exceptions, catch and finally',
       'An exception transfers control to a compatible handler, unwinding the intervening calls. Catch handles a stated failure; finally normally runs as control leaves the try, whether it succeeds or fails. A useful boundary either recovers meaningfully or lets the caller observe the failure.',
       'try\n{\n    int value = int.Parse("not a number");\n    Console.WriteLine(value);\n}\ncatch (FormatException) { Console.WriteLine("Invalid format"); }\nfinally { Console.WriteLine("Finished"); }',
       'Parsing throws before the value is printed. The matching handler prints Invalid format; finally then prints Finished.',
       'Do not catch Exception and silently continue with an invalid result. Use throw; to rethrow an exception while preserving its original stack trace. Finally is not a guarantee against process termination, and it is not a substitute for defining resource ownership.',
       [('Exception handling','https://metanit.com/sharp/tutorial/2.14.php')],expected='Invalid format\nFinished')

lesson('csharp-06-01-lambdas','csharp-06-delegates','Delegates and lambda expressions',
       'A delegate is a typed reference to callable behavior. Func describes a function with a result and Action describes one without a result. A lambda is an expression syntax for defining a compatible callable value. Passing behavior lets an algorithm operate without hard-coding one transformation.',
       'Func<int, int> twice = number => number * 2;\nConsole.WriteLine(twice(4));\nAction<string> report = message => Console.WriteLine(message);\nreport("Saved");',
       'The first delegate accepts and returns an int, producing 8. The Action accepts a string and writes Saved without returning a value.',
       'Declaring a lambda does not immediately execute its body. A lambda can capture surrounding variables, so its later behavior may depend on mutable state. Keep the delegate signature compatible with the operation receiving it.',
       [('Delegates','https://metanit.com/sharp/tutorial/3.13.php'),('Lambda expressions','https://metanit.com/sharp/tutorial/3.16.php')],expected='8\nSaved')

lesson('csharp-06-02-captures','csharp-06-delegates','Captured variables and events',
       'A lambda may capture a local variable from its surrounding scope. It observes the variable, rather than an automatic frozen copy of its original value. An event restricts invocation to its declaring type while allowing subscribers to attach and detach compatible delegates.',
       'int offset = 1;\nFunc<int, int> addOffset = value => value + offset;\noffset = 5;\nConsole.WriteLine(addOffset(2));',
       'The delegate reads offset when invoked, after it has changed. The result is 7, not 3.',
       'Capturing variables can extend the lifetime of objects they reference. Event publishers may retain subscribers through their delegate list; detach when the ownership/lifetime requires it. Captures used by concurrent work still require a synchronization policy.',
       [('Closures','https://metanit.com/sharp/tutorial/3.54.php')],expected='7')

lesson('csharp-07-01-contracts','csharp-07-interfaces','Interfaces and implementation contracts',
       'An interface describes members that an implementation provides. A caller can depend on that contract rather than one concrete class. The compiler checks member signatures, while application documentation and tests establish behavioral promises such as units, failure handling and ordering.',
       'IFormatter formatter = new UpperFormatter();\nConsole.WriteLine(formatter.Format("notes"));\ninterface IFormatter { string Format(string value); }\nclass UpperFormatter : IFormatter\n{\n    public string Format(string value) => value.ToUpperInvariant();\n}',
       'The caller uses IFormatter while the object is an UpperFormatter. The implementation prints NOTES using culture-invariant uppercasing.',
       'Matching a signature does not prove that two implementations are behaviorally interchangeable. Avoid interfaces that merely expose every internal detail of one class. Null handling and culture rules should be deliberate parts of a text-processing contract.',
       [('Defining interfaces','https://metanit.com/sharp/tutorial/3.9.php')],expected='NOTES')

lesson('csharp-10-01-list','csharp-10-collections','List and changing collection size',
       'List<T> is a resizable indexed collection. Count reports the number of elements, while Capacity concerns its internal storage. Indexed access is constant-time; appending is amortized constant-time, but an individual growth operation can allocate and copy. Inserting or removing near the beginning shifts later elements.',
       'var names = new List<string> { "Ada", "Lin" };\nnames.Add("Sam");\nnames.RemoveAt(1);\nConsole.WriteLine($"{names.Count}: {names[1]}");',
       'Adding makes three elements; removing index 1 shifts Sam into that index. The result is 2: Sam.',
       'Capacity is not the number of usable indexed elements. Validate indices against Count. Do not modify a List during ordinary foreach enumeration. A List is not inherently safe for concurrent mutation.',
       [('List<T>','https://metanit.com/sharp/tutorial/4.5.php')],expected='2: Sam')

lesson('csharp-10-02-dictionary','csharp-10-collections','Dictionary and key-based lookup',
       'Dictionary<TKey,TValue> maps unique keys to values using a hash-based lookup. A comparer determines key equality and hashing. Typical lookup is close to constant-time, but this is not a universal worst-case bound. Use TryGetValue when a missing key is an expected case.',
       'var stock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)\n{\n    ["book"] = 3\n};\nif (stock.TryGetValue("BOOK", out int count))\n    Console.WriteLine(count);',
       'The chosen comparer treats BOOK and book as the same key, so lookup succeeds and prints 3.',
       'The indexer throws when reading a missing key; assigning through it adds or replaces a value. Do not rely on dictionary enumeration as a sorted-order contract. A mutable key whose equality/hash behavior changes breaks lookup assumptions.',
       [('Dictionary','https://metanit.com/sharp/tutorial/4.9.php')],expected='3')

lesson('csharp-10-03-enumeration','csharp-10-collections','IEnumerable and enumeration',
       'IEnumerable<T> describes a source that can supply an enumerator. Each MoveNext advances to another element, and Current exposes that element. Foreach uses this protocol and disposes an enumerator when required. An enumerable is not necessarily an in-memory collection or a reusable stored result.',
       'IEnumerable<int> values = new[] { 2, 4, 6 };\nint sum = 0;\nforeach (int value in values) sum += value;\nConsole.WriteLine(sum);',
       'Foreach visits the three array elements in order, and the accumulator becomes 12.',
       'Enumeration can execute code, perform work or throw. Enumerating a query twice may repeat its work or see changed data. IEnumerable does not promise indexed access, constant-time Count or thread safety.',
       [('IEnumerable and IEnumerator','https://metanit.com/sharp/tutorial/4.11.php')],expected='12')

lesson('csharp-17-01-queries','csharp-17-linq','Filtering, projection and ordering',
       'LINQ composes operations over a sequence. Where keeps elements that satisfy a predicate, Select transforms them, and OrderBy establishes an ordering. Each operation has a defined input and output element type. Query syntax and method syntax express many of the same operations.',
       'int[] values = [4, 1, 3, 2];\nvar labels = values.Where(n => n >= 3)\n    .OrderBy(n => n)\n    .Select(n => $"N{n}");\nConsole.WriteLine(string.Join(", ", labels));',
       'Filtering retains 4 and 3, ordering puts 3 first, and projection produces strings. Enumeration by string.Join prints N3, N4.',
       'Select transforms elements; it does not by itself filter them. Ordering has a cost and should only be requested when needed. A provider such as EF Core translates a subset of operations, so behavior and supported expressions differ from LINQ to Objects.',
       [('LINQ fundamentals','https://metanit.com/sharp/tutorial/15.1.php'),('Filtering','https://metanit.com/sharp/tutorial/15.2.php')],expected='N3, N4')

lesson('csharp-17-02-execution','csharp-17-linq','Deferred execution and materialization',
       'Many LINQ sequence operators defer work until enumeration. Defining a query does not necessarily run it or copy its input. ToArray and ToList enumerate immediately and store the resulting elements. That snapshot fixes the selected element values or references at that moment, not the state of referenced mutable objects forever.',
       'var values = new List<int> { 1, 2 };\nvar query = values.Where(n => n > 1);\nvar snapshot = query.ToArray();\nvalues.Add(3);\nConsole.WriteLine(string.Join(", ", query));\nConsole.WriteLine(string.Join(", ", snapshot));',
       'The later enumeration sees 2 and 3. The previously materialized array still contains only 2.',
       'Repeated enumeration can repeat expensive work and observe changes. Materialization consumes memory and may be unsuitable for an unbounded source. A list of object references is not a deep copy of the objects.',
       [('Deferred and immediate LINQ execution','https://metanit.com/sharp/tutorial/15.8.php')],expected='2, 3\n2')

lesson('csharp-16-02-errors','csharp-16-async','Task failures and multiple operations',
       'Await observes task completion and propagates an operation failure to the surrounding async method. Task.WhenAll represents completion of all supplied tasks; it does not start an unstarted Task constructor instance or automatically make arbitrary synchronous work parallel. It lets already-started asynchronous operations be awaited together.',
       'try\n{\n    int[] values = await Task.WhenAll(Task.FromResult(2), Task.FromResult(3));\n    Console.WriteLine(values.Sum());\n    await Task.FromException(new InvalidOperationException("Unavailable"));\n}\ncatch (InvalidOperationException) { Console.WriteLine("Operation failed"); }',
       'WhenAll returns both results, whose sum is 5. Awaiting the faulted task then throws into the matching catch, which prints Operation failed.',
       'Observe every task whose success matters. When several tasks fail, inspect the combined task exception when all failure details are needed; a single caught exception is not the complete failure inventory. Avoid unbounded concurrency over a large input.',
       [('Errors in asynchronous methods','https://metanit.com/sharp/tutorial/13.4.php')],expected='5\nOperation failed')

lesson('csharp-16-03-cancellation','csharp-16-async','Cooperative cancellation',
       'CancellationToken communicates a request to stop. Cancellation is cooperative: an operation must accept or inspect the token and decide where it can stop safely. Disposing a CancellationTokenSource releases its resources but does not replace cancellation. Cancellation does not forcibly terminate a thread or roll back effects already committed.',
       'using var source = new CancellationTokenSource();\nsource.Cancel();\ntry { await Task.Delay(1000, source.Token); }\ncatch (OperationCanceledException) when (source.IsCancellationRequested)\n{\n    Console.WriteLine("Canceled");\n}',
       'The token is already canceled before the delay is requested. Await observes cancellation and the filtered handler prints Canceled.',
       'Pass the token through the entire call chain. Do not label every OperationCanceledException as the user canceling this operation when another token may be involved. Define which completed side effects remain valid after cancellation.',
       [('CancellationToken and task cancellation','https://metanit.com/sharp/tutorial/12.5.php')],expected='Canceled')

lesson('csharp-14-01-shared-state','csharp-14-concurrency','Shared state and synchronization',
       'Concurrent operations can interleave accesses to shared mutable state. An expression such as count++ performs a read-modify-write operation and is not generally atomic. A lock protects a critical section when every participant uses the same lock. Interlocked provides atomic operations for supported simple values.',
       'int count = 0;\nParallel.For(0, 1000, _ => Interlocked.Increment(ref count));\nConsole.WriteLine(count);',
       'Each increment is atomic, so no increment is lost. Parallel.For waits for its iterations before returning, and the program prints 1000.',
       'Making one field increment atomic does not protect a multi-field invariant or make a collection safe. Do not await inside a lock statement. Keep lock ownership consistent and avoid holding a lock across slow external calls.',
       [('Thread synchronization','https://metanit.com/sharp/tutorial/11.4.php'),('Tasks and TPL','https://metanit.com/sharp/tutorial/12.1.php')],expected='1000')

lesson('csharp-21-01-disposal','csharp-21-resources','Resource ownership and using',
       'Garbage collection reclaims unreachable managed objects, but it does not provide a timely release contract for resources such as file handles. IDisposable supplies deterministic cleanup. A using declaration calls Dispose when control leaves its scope; using a resource does not automatically mean owning a resource created elsewhere.',
       'using (var stream = new MemoryStream())\n{\n    stream.WriteByte(65);\n    Console.WriteLine(stream.Length);\n}\nConsole.WriteLine("Scope ended");',
       'The stream contains one byte. Its using scope disposes it before the final message is printed, including when control leaves the block through an exception.',
       'Do not access an object after disposing the resource it needs. A method returning a stream must not dispose that stream before its caller uses it. Use await using for IAsyncDisposable when asynchronous cleanup is required. Cleanup does not imply a database transaction committed.',
       [('Dispose','https://metanit.com/sharp/tutorial/8.2.php'),('The using statement','https://metanit.com/sharp/tutorial/8.5.php')],expected='1\nScope ended')

lesson('csharp-30-aspnet-01-01-http','csharp-30-aspnet-01-basics','HTTP requests and responses',
       'An HTTP request has a method, target, headers and optionally a body. The response has a status code, headers and optionally a representation. In ASP.NET Core, HttpContext exposes both sides of the current exchange. The body content type is part of the contract, not a guarantee that arbitrary input is valid.',
       'using Microsoft.AspNetCore.Http;\nvar context = new DefaultHttpContext();\ncontext.Request.Method = "GET";\ncontext.Request.Path = "/books";\ncontext.Response.StatusCode = StatusCodes.Status200OK;\nConsole.WriteLine($"{context.Request.Method} {context.Request.Path}: {context.Response.StatusCode}");',
       'This in-memory context prints GET /books: 200. It demonstrates request/response properties without sending a network request.',
       'The example needs the ASP.NET Core shared framework. A status code set in memory does not prove that a client received a response. Validate path/query/body input, apply authorization separately, and avoid logging sensitive request data.',
       [('HttpRequest','https://metanit.com/sharp/aspnet6/2.5.php'),('HttpResponse','https://metanit.com/sharp/aspnet6/2.4.php')],expected='GET /books: 200')

lesson('csharp-30-aspnet-01-02-middleware','csharp-30-aspnet-01-basics','The middleware pipeline',
       'Middleware forms an ordered request pipeline. A component can act before and after invoking the next delegate, or end the pipeline without invoking it. Response behavior therefore depends on registration order and whether control continues. RequestDelegate models one asynchronous pipeline step.',
       'using Microsoft.AspNetCore.Http;\nvar trace = new List<string>();\nRequestDelegate endpoint = context => { trace.Add("endpoint"); return Task.CompletedTask; };\nRequestDelegate middleware = async context =>\n{\n    trace.Add("before");\n    await endpoint(context);\n    trace.Add("after");\n};\nawait middleware(new DefaultHttpContext());\nConsole.WriteLine(string.Join(", ", trace));',
       'The trace is before, endpoint, after. Awaiting the next delegate preserves the surrounding completion and failure flow.',
       'This is a simplified in-memory pipeline, requiring ASP.NET Core. A component that does not call next prevents later components from running. Do not attempt to change headers after a response has started, and keep error handling at an appropriate outer boundary.',
       [('Request pipeline and middleware','https://metanit.com/sharp/aspnet6/2.2.php')],expected='before, endpoint, after')

lesson('csharp-30-aspnet-01-03-endpoints','csharp-30-aspnet-01-basics','Endpoint contracts and results',
       'Routing associates a request with an endpoint. Minimal API handlers can return typed result objects that specify response status and representation. A contract should state successful and expected failure responses, accepted inputs and side-effect rules. Returning a result object is separate from writing it to an actual response.',
       'using Microsoft.AspNetCore.Http;\nusing Microsoft.AspNetCore.Http.HttpResults;\nResults<Ok<Book>, NotFound> result = Find(1);\nConsole.WriteLine(result.Result.GetType().Name);\nstatic Results<Ok<Book>, NotFound> Find(int id) =>\n    id == 1 ? TypedResults.Ok(new Book(1, "Notes")) : TypedResults.NotFound();\nrecord Book(int Id, string Title);',
       'The handler-style function selects the Ok<Book> branch for ID 1. It could be registered with app.MapGet("/books/{id:int}", Find) in an ASP.NET Core application. The example inspects the result without hosting a server.',
       'Route matching is not input validation or authorization. The :int route constraint controls matching rather than providing a complete domain validation policy. A successful response must reflect the actual persistence outcome.',
       [('A simple API','https://metanit.com/sharp/aspnet6/2.11.php'),('Endpoints','https://metanit.com/sharp/aspnet6/3.1.php')],expected='Ok`1')

lesson('csharp-30-aspnet-03-01-registration','csharp-30-aspnet-03-di','Registering and resolving dependencies',
       'Dependency injection supplies a class with the collaborators it needs, commonly through constructor parameters. A service collection records how service types map to implementations or factories. Resolving a service creates its dependency graph according to those registrations and their lifetimes.',
       'using Microsoft.Extensions.DependencyInjection;\nvar services = new ServiceCollection();\nservices.AddTransient<IMessage, Message>();\nusing var provider = services.BuildServiceProvider();\nConsole.WriteLine(provider.GetRequiredService<IMessage>().Text);\ninterface IMessage { string Text { get; } }\nclass Message : IMessage { public string Text => "Ready"; }',
       'Resolution uses the IMessage registration to construct Message. Reading its property prints Ready.',
       'The example requires ASP.NET Core or the DI package. GetRequiredService throws when the requested service cannot be built. In application code, prefer constructor injection over repeatedly resolving services from a globally accessible provider. The container cannot infer a correct lifetime policy for you.',
       [('Dependency injection and IServiceCollection','https://metanit.com/sharp/aspnet6/4.1.php')],expected='Ready')

lesson('csharp-40-efcore-01-01-context','csharp-40-efcore-01-introduction','DbContext and saving changes',
       'DbContext coordinates entity tracking and database operations for a unit of work. DbSet<T> exposes entities and query composition. Add stages an entity as Added; SaveChanges sends the pending changes to the configured provider. A context is not a thread-safe shared cache.',
       'using Microsoft.EntityFrameworkCore;\nusing var db = new NotesDb();\nConsole.WriteLine(db.Entry(new Note { Text = "Draft" }).State);\nvar note = new Note { Text = "Saved later" };\ndb.Notes.Add(note);\nConsole.WriteLine(db.Entry(note).State);\nclass Note { public int Id { get; set; } public string Text { get; set; } = ""; }\nclass NotesDb : DbContext\n{\n    public DbSet<Note> Notes => Set<Note>();\n    protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql("Host=localhost;Database=reading_example");\n}',
       'With the EF Core PostgreSQL provider referenced, the tracked states are Detached and Added. This example intentionally does not call SaveChanges or claim that data was persisted. In a configured application, await db.SaveChangesAsync(token) performs the save.',
       'The example requires Npgsql.EntityFrameworkCore.PostgreSQL. Schema creation/migrations and a real connection are separate setup. Await each context operation before starting another on the same context. Dispose a short-lived context rather than holding it as a singleton.',
       [('First EF Core application','https://metanit.com/sharp/efcore/1.2.php'),('Basic data operations','https://metanit.com/sharp/efcore/1.4.php')],expected='Detached\nAdded')

lesson('csharp-40-efcore-06-01-queries','csharp-40-efcore-06-queries','LINQ to Entities and query projection',
       'An EF Core query starts as an expression over an IQueryable<T>. The provider translates supported expressions to a database query when a terminal operation executes it. Filtering and projecting before materialization lets the database return only the rows and columns the application needs.',
       'using Microsoft.EntityFrameworkCore;\nusing var db = new NotesDb();\nvar query = db.Notes.Where(note => note.Id > 10).Select(note => note.Text);\nConsole.WriteLine(query.ToQueryString().Contains("SELECT"));\nclass Note { public int Id { get; set; } public string Text { get; set; } = ""; }\nclass NotesDb : DbContext\n{\n    public DbSet<Note> Notes => Set<Note>();\n    protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql("Host=localhost;Database=reading_example");\n}',
       'With the PostgreSQL provider, ToQueryString shows the translated SELECT without executing it. The program prints True. ToListAsync would execute the query and require an available database/schema.',
       'The example needs the EF Core PostgreSQL provider. A custom .NET function may not translate to SQL. Calling ToList too early moves later work into memory. Query translation is provider-dependent, and inspecting SQL alone does not verify results or performance.',
       [('LINQ to Entities','https://metanit.com/sharp/efcore/5.1.php'),('Filtering database queries','https://metanit.com/sharp/efcore/5.2.php')],expected='True')

lesson('csharp-40-efcore-06-02-tracking','csharp-40-efcore-06-queries','Tracking and AsNoTracking',
       'Tracking queries associate returned entity instances with a DbContext so changes can later be saved. AsNoTracking requests results without ordinary change tracking, which is useful for read-only work. A projection of scalar values does not need tracked entities merely because it started from a DbSet.',
       'using Microsoft.EntityFrameworkCore;\nusing var db = new NotesDb();\nvar query = db.Notes.AsNoTracking().Select(note => note.Text);\nConsole.WriteLine(query.ToQueryString().Contains("SELECT"));\nConsole.WriteLine(db.ChangeTracker.Entries().Count());\nclass Note { public int Id { get; set; } public string Text { get; set; } = ""; }\nclass NotesDb : DbContext\n{\n    public DbSet<Note> Notes => Set<Note>();\n    protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql("Host=localhost;Database=reading_example");\n}',
       'The query is translated but not executed. The output is True and then 0 tracked entries. When this scalar projection is executed, it returns text rather than tracked Note objects.',
       'The example requires the PostgreSQL provider. Adding AsNoTracking does not make an already tracked instance disappear. A no-tracking result does not automatically save later property changes. Tracking policy is not an authorization boundary or database isolation level.',
       [('Tracking and AsNoTracking','https://metanit.com/sharp/efcore/5.7.php')],expected='True\n0')

lesson('csharp-50-01-constraints','csharp-50-data','SQL queries and durable constraints',
       'A SELECT describes rows to return; WHERE filters them and ORDER BY specifies their order. A database constraint enforces a rule against every writer. A prior application lookup is not an adequate uniqueness guarantee because another transaction can insert a matching row after the lookup.',
       'CREATE TABLE books (\n    id integer PRIMARY KEY,\n    isbn text NOT NULL UNIQUE,\n    title text NOT NULL\n);\nSELECT title FROM books WHERE isbn = \'978-example\' ORDER BY id;',
       'The key identifies each row; NOT NULL rejects absent required values and UNIQUE prevents duplicate ISBN values under the database comparison rules. The query returns matching titles and does not modify rows.',
       'This SQL illustration is compatible with PostgreSQL; it is not executed by the reading page. Bind user values as query parameters rather than concatenating SQL. A database index and a constraint serve related but distinct purposes; uniqueness semantics depend on the database and null/collation rules.',
       [('EF Core keys','https://metanit.com/sharp/efcore/2.7.php'),('EF Core indexes','https://metanit.com/sharp/efcore/2.17.php')],language='sql')

lesson('csharp-50-02-transactions','csharp-50-data','Transaction boundaries and rollback',
       'A transaction groups database changes into a commit or rollback boundary. EF Core normally applies a single SaveChanges call transactionally when its provider supports transactions. A sequence of separate saves may require an explicit transaction when their changes must succeed together. Isolation governs what concurrent transactions can observe.',
       'BEGIN;\nUPDATE accounts SET balance = balance - 10 WHERE id = 1;\nUPDATE accounts SET balance = balance + 10 WHERE id = 2;\nCOMMIT;',
       'This SQL outline groups both updates into one commit. If the application detects a failure before commit, it must roll back rather than treating the first update as a completed transfer.',
       'A transaction does not itself verify balances, affected-row counts or business rules. This outline omits those checks and is not a complete transfer implementation. Database rollback does not undo a sent email or an external API call. Provider support, retries and isolation require explicit decisions.',
       [('EF Core transactions','https://learn.microsoft.com/en-us/ef/core/saving/transactions')],language='sql')

lesson('csharp-60-01-tests','csharp-60-testing','Behavioral tests and failure cases',
       'A useful test checks an observable contract under explicit inputs and conditions. It separates arranging the state, acting on it and checking the result. Failure cases and boundary values expose assumptions that a normal example may miss. Passing tests provide bounded evidence rather than proof of all behavior.',
       'int actual = Total(3, 4);\nif (actual != 7) throw new Exception("Expected total 7");\nConsole.WriteLine("Contract checked");\nstatic int Total(int a, int b) => checked(a + b);',
       'This small executable assertion checks one successful result and prints Contract checked. A test framework supplies richer assertions, discovery and reporting; the assertion shown is not a new exercise or a grading mechanism.',
       'Also cover the contract boundaries, such as the checked overflow behavior of this method. Do not assert private call sequences unless they are part of the contract. A mocked database test cannot establish actual provider transaction semantics.',
       [('Unit testing best practices','https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices')],expected='Contract checked')

# Prerequisites are concept relationships, not embedded hard-coded topic URLs.
PREREQUISITES = {
 'csharp-02-01-variables':['csharp-01-01-program'],
 'csharp-02-02-expressions':['csharp-02-01-variables'],
 'csharp-02-03-conditions':['csharp-02-02-expressions'],
 'csharp-02-04-loops':['csharp-02-03-conditions'],
 'csharp-02-05-arrays':['csharp-02-04-loops'],
 'csharp-02-06-methods':['csharp-02-03-conditions'],
 'csharp-02-07-parameters':['csharp-02-06-methods'],
 'csharp-03-01-classes':['csharp-02-07-parameters'],
 'csharp-03-02-properties':['csharp-03-01-classes'],
 'csharp-03-03-values':['csharp-03-01-classes','csharp-02-01-variables'],
 'csharp-03-04-null':['csharp-03-03-values'],
 'csharp-03-05-namespaces':['csharp-03-01-classes'],
 'csharp-04-01-inheritance':['csharp-03-02-properties'],
 'csharp-04-02-generics':['csharp-03-01-classes'],
 'csharp-05-01-exceptions':['csharp-02-06-methods'],
 'csharp-06-01-lambdas':['csharp-02-07-parameters'],
 'csharp-06-02-captures':['csharp-06-01-lambdas'],
 'csharp-07-01-contracts':['csharp-03-01-classes'],
 'csharp-10-01-list':['csharp-02-05-arrays','csharp-04-02-generics'],
 'csharp-10-02-dictionary':['csharp-10-01-list'],
 'csharp-10-03-enumeration':['csharp-10-01-list','csharp-07-01-contracts'],
 'csharp-17-01-queries':['csharp-10-03-enumeration','csharp-06-01-lambdas'],
 'csharp-17-02-execution':['csharp-17-01-queries','csharp-06-02-captures'],
 'csharp-16-01-await':['csharp-02-06-methods'],
 'csharp-16-02-errors':['csharp-16-01-await','csharp-05-01-exceptions'],
 'csharp-16-03-cancellation':['csharp-16-01-await','csharp-05-01-exceptions'],
 'csharp-14-01-shared-state':['csharp-06-01-lambdas','csharp-16-01-await'],
 'csharp-21-01-disposal':['csharp-05-01-exceptions','csharp-07-01-contracts'],
 'csharp-30-aspnet-01-01-http':['csharp-03-02-properties'],
 'csharp-30-aspnet-01-02-middleware':['csharp-30-aspnet-01-01-http','csharp-16-01-await','csharp-06-01-lambdas'],
 'csharp-30-aspnet-01-03-endpoints':['csharp-30-aspnet-01-01-http','csharp-04-02-generics'],
 'csharp-30-aspnet-03-01-registration':['csharp-07-01-contracts'],
 'csharp-30-aspnet-03-02-lifetimes':['csharp-30-aspnet-03-01-registration','csharp-21-01-disposal'],
 'csharp-40-efcore-01-01-context':['csharp-03-02-properties','csharp-21-01-disposal'],
 'csharp-40-efcore-06-01-queries':['csharp-40-efcore-01-01-context','csharp-17-02-execution'],
 'csharp-40-efcore-06-02-tracking':['csharp-40-efcore-06-01-queries'],
 'csharp-50-01-constraints':['csharp-40-efcore-01-01-context'],
 'csharp-50-02-transactions':['csharp-50-01-constraints','csharp-05-01-exceptions'],
 'csharp-60-01-tests':['csharp-02-06-methods','csharp-05-01-exceptions'],
}
# Dependencies describe useful background knowledge, not a compulsory course.
PREREQUISITES.update({
 'csharp-02-01-variables': [],
 'csharp-02-04-loops': ['csharp-02-01-variables', 'csharp-02-03-conditions'],
 'csharp-02-05-arrays': ['csharp-02-01-variables'],
 'csharp-02-06-methods': ['csharp-02-01-variables'],
 'csharp-03-01-classes': ['csharp-02-01-variables', 'csharp-02-06-methods'],
 'csharp-10-02-dictionary': ['csharp-04-02-generics'],
 'csharp-30-aspnet-01-01-http': [],
 'csharp-50-01-constraints': [],
})
for node in NODES:
    node['prerequisites'] = PREREQUISITES.get(node['key'], [])
    # These are navigational containers, not additional assessed skills.
    node['kind'] = 'section' if node['key'] in GROUPS else 'concept'

# Preserve stable concept identities; names describe mechanisms rather than
# learner milestones. One concept has independent RU/EN publication series.
LABELS = {}
for node in NODES:
    key = node['key']
    if key in GROUPS:
        en, ru, description = GROUPS[key]
    else:
        en, ru = READINGS[key]['en'], READINGS[key]['ru']
        description = READINGS[key]['explanation'].split('. ')[0].rstrip('.') + '.'
    node['name'] = en
    LABELS[key] = dict(en=dict(name=en, description=node['description']),
                       ru=dict(name=ru, description=description))

SOURCE_CORRECTIONS = {
 'csharp-01-01-program': [('Program entry point and top-level statements', 'https://metanit.com/sharp/tutorial/1.4.php')],
 'csharp-02-07-parameters': [('Passing parameters by value and reference', 'https://metanit.com/sharp/tutorial/2.27.php')],
 'csharp-03-05-namespaces': [('Namespaces', 'https://metanit.com/sharp/tutorial/3.25.php')],
 'csharp-14-01-shared-state': [('Synchronization', 'https://metanit.com/sharp/tutorial/11.4.php'), ('Interlocked.Increment', 'https://learn.microsoft.com/en-us/dotnet/api/system.threading.interlocked.increment?view=net-10.0')],
}
LOCALIZED_PACKS = []
for pack in PACKS:
    key = pack['conceptKey']
    item = READINGS[key]
    pack['revision'] = 2  # v1 may already exist in the isolated preview database.
    pack['title'] = pack['conceptName'] = item['en']
    pack['lesson'][0]['text'] = item['en']
    if key in SOURCE_CORRECTIONS:
        pack['references'] = [dict(key=f'source-{i+1}', title=title, url=url, section=title,
          sourceVersion='C#/.NET 10 compatible summary; source checked '+CHECKED,
          checkedOn=CHECKED, summary='Reference for '+item['en']+'. Original summary and example.')
          for i, (title, url) in enumerate(SOURCE_CORRECTIONS[key])]
        at = next(i for i, b in enumerate(pack['lesson']) if b.get('text') == 'Sources')
        pack['lesson'] = pack['lesson'][:at+1] + [dict(kind='link', text=r['title']+' — Metanit', url=r['url']) for r in pack['references']]
    ru = deepcopy(pack)
    ru.update(key=pack['key']+'-ru', revision=1, title=item['ru'], conceptName=item['en'], locale='ru',
              description=LABELS[key]['ru']['description'])
    code = next((deepcopy(b) for b in pack['lesson'] if b['kind']=='code'), None)
    ru['lesson'] = [dict(kind='heading', text=item['ru']), dict(kind='paragraph', text=item['explanation'])]
    if code:
        ru['lesson'] += [dict(kind='heading', text='Пример'), code, dict(kind='paragraph', text=item['behavior'])]
    ru['lesson'] += [dict(kind='heading', text='Ограничения и частые ошибки'), dict(kind='paragraph', text=item['limits']), dict(kind='heading', text='Источники')]
    for reference in ru['references']:
        reference['url'] = reference['url'].replace('learn.microsoft.com/en-us/', 'learn.microsoft.com/ru-ru/')
        reference['summary'] = 'Русская авторская адаптация исходного материала; пример составлен отдельно. Не перевод английского чтения.'
        ru['lesson'].append(dict(kind='link', text=reference['title']+' — '+('Metanit' if 'metanit.com' in reference['url'] else 'Microsoft'), url=reference['url']))
    LOCALIZED_PACKS.extend([pack, ru])
PACKS = LOCALIZED_PACKS

# Add independent backend subjects without regenerating any existing prose,
# pack keys, revisions or content identities.
from BackendLibrary import extend, report
ASSOCIATIONS, SOURCE_GAPS, SOURCE_REGISTER = extend(NODES, PACKS, LABELS)

def write():
    OUT.mkdir(parents=True,exist_ok=True)
    outputs = [(OUT/'catalog.json',NODES),(OUT/'packs.json',PACKS),(OUT/'examples.json',EXAMPLES),
               (ROOT/'client/src/learning/readingLabels.json',LABELS),
               (OUT/'associations.json',ASSOCIATIONS),(OUT/'source-gaps.json',SOURCE_GAPS),
               (ROOT/'docs/content/backend-source-register.json',SOURCE_REGISTER)]
    for target,value in outputs:
        text=json.dumps(value,ensure_ascii=False,indent=2)+'\n'
        if '--check' in sys.argv:
            if not target.exists() or target.read_text(encoding='utf-8')!=text: raise SystemExit('Outdated generated reading file: '+str(target))
        else: target.write_text(text,encoding='utf-8')
    report_path = ROOT/'docs/content/backend-source-register.md'
    report_text = report(SOURCE_REGISTER, NODES, PACKS)
    if '--check' in sys.argv:
        if not report_path.exists() or report_path.read_text(encoding='utf-8') != report_text:
            raise SystemExit('Outdated generated source register')
    else:
        report_path.write_text(report_text, encoding='utf-8')
    print(f"{sum(n['kind']=='concept' for n in NODES)} concepts, {sum(n['kind']=='section' for n in NODES)} navigation sections, {len(PACKS)} RU/EN readings, zero exercises; {len(SOURCE_GAPS)} explicit localization gaps")

if __name__=='__main__': write()
