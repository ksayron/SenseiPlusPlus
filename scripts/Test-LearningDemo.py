"""Compile/run the exact learner examples and predictions in the demo slice.

Uses the installed .NET SDK and a temporary console project; no application DB,
content approval, or learner code execution service is involved.
"""
import json
import os
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
CONTENT = ROOT / "backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Curriculum"


def main():
    manifest = json.loads((CONTENT / "catalog.v2.json").read_text(encoding="utf-8"))
    definitions = {s["packKey"]: json.loads((CONTENT / f"{s['packKey']}.v{s['revision']}.json").read_text(encoding="utf-8")) for s in manifest["stages"]}
    cases = []

    def add(name, snippet, expected, input_text=""):
        cases.append((name, snippet, expected, input_text))

    lesson_outputs = {
        "first-program": ["Hello, Sensei!\nI changed the program.\n"],
        "expressions-values": ["5\n", "", "2\n2.5\n2\n"],
        "decisions-loops": ["Empty\n", "3\n"],
        "methods-results": ["12\n", "Quantity?\n12\n"],
        "values-null": ["4\n", "2\n2\n", "0\n3\n"],
        "async-cancellation": ["8\n", "Cancelled\n"],
    }
    for key, outputs in lesson_outputs.items():
        d = definitions["cse-" + key]
        snippets = [b["text"] for b in d["lesson"] if b["kind"] == "code" and b.get("language") == "csharp"]
        if len(snippets) != len(outputs):
            raise AssertionError(f"Review the expected outputs for the changed lesson {key}")
        for i, (snippet, output) in enumerate(zip(snippets, outputs)):
            add(f"{key}/lesson-{i + 1}", snippet, output, "3\n")
        if key == "methods-results":
            for value, output in [("0", "0"), ("1", "4"), ("cats", "Enter a nonnegative whole number."), ("-1", "Enter a nonnegative whole number.")]:
                add(f"{key}/input-{value}", snippets[-1], f"Quantity?\n{output}\n", value + "\n")
        if key == "async-cancellation":
            add("async/uncancelled", snippets[-1].replace("source.Cancel();", ""), "Finished\n")

    prediction_outputs = {"first-program": "Hello, Sensei!\nI changed the program.\n", "expressions-values": "10\n", "decisions-loops": "3\n", "methods-results": "13\n", "values-null": "2\n", "async-cancellation": "8\n"}
    for key, output in prediction_outputs.items():
        s = next(s for s in definitions["cse-" + key]["scenarios"] if s["type"] == "Prediction")
        snippet = next(b["text"] for b in s["prompt"] if b["kind"] == "code")
        add(f"{key}/prediction", snippet, output)

    async_bug = next(s for s in definitions["cse-async-cancellation"]["scenarios"] if s["type"] == "BugSpotting")
    snippet = next(b["text"] for b in async_bug["prompt"] if b["kind"] == "code")
    add("async/discarded-save", snippet + '\nvar store = new Store();\nvar returned = PersistAsync(store);\nConsole.WriteLine(returned.IsCompleted);\nConsole.WriteLine(store.Completion.Task.IsCompleted);', "True\nFalse\n")

    # A struct with a reference field really does retain shared-object aliasing.
    add("values/struct-reference-counterexample", "var a = new Holder(new List<int> { 1 });\nvar b = a;\nb.Items.Add(2);\nConsole.WriteLine(a.Items.Count);", "2\n")

    def run(args, cwd, expected=0):
        result = subprocess.run(args, cwd=cwd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=180, env={**os.environ, "DOTNET_CLI_UI_LANGUAGE": "en-US"})
        if result.returncode != expected:
            raise RuntimeError(f"{args[0:3]} exited {result.returncode}\n{result.stdout}\n{result.stderr}")
        return result.stdout

    with tempfile.TemporaryDirectory(prefix="sensei-learning-demo-") as directory:
        path = Path(directory)
        run(["dotnet", "new", "console", "--framework", "net10.0", "--name", "DemoExamples", "--output", "."], path)
        lines = ["using System.Globalization;", "CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;", "var stdout = Console.Out;", "var stdin = Console.In;"]
        for i, (name, _, output, input_text) in enumerate(cases):
            lines += [f'Console.SetIn(new StringReader({json.dumps(input_text)}));', "using (var captured = new StringWriter())", "{", "    Console.SetOut(captured);", f"    await Case{i}();", "    Console.SetOut(stdout);", f'    if (captured.ToString().Replace("\\r\\n", "\\n") != {json.dumps(output)}) throw new Exception({json.dumps(name)} + " unexpected output: " + captured.ToString());', f'    Console.WriteLine({json.dumps("PASS " + name)});', "}"]
        lines += ["Console.SetIn(stdin);"]
        for i, (_, snippet, _, _) in enumerate(cases):
            lines += [f"async Task Case{i}()", "{", snippet, "}"]
        lines += ["sealed class Store { public TaskCompletionSource Completion { get; } = new(); public Task SaveAsync() => Completion.Task; }", "record struct Holder(List<int> Items);"]
        (path / "Program.cs").write_text("\n".join(lines), encoding="utf-8")
        run(["dotnet", "build", "--nologo", "--verbosity", "quiet"], path)
        print(run(["dotnet", "run", "--no-build"], path), end="")

        broken = next(s for s in definitions["cse-first-program"]["scenarios"] if s["type"] == "BugSpotting")
        (path / "Program.cs").write_text(next(b["text"] for b in broken["prompt"] if b["kind"] == "code"), encoding="utf-8")
        compiler = run(["dotnet", "build", "--nologo", "--verbosity", "quiet"], path, expected=1)
        if "CS1002" not in compiler:
            raise AssertionError("Expected the missing-semicolon diagnostic CS1002")
        print("PASS first-program/intentional-compiler-error (CS1002)")
    print(f"Verified {len(cases)} runnable cases and one intentionally invalid program.")


if __name__ == "__main__":
    main()
