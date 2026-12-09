namespace Sensei.ForegroundSpike;

internal static class SelfTest
{
    public static int Run()
    {
        var catalog = Catalog.Load(); var passed = new List<string>();
        void Test(string name, Action body) { body(); passed.Add(name); }
        static void Require(bool value) { if (!value) throw new InvalidOperationException("fixture_assertion_failed"); }
        var ordinary = new Foreground(1, 1, "ordinary", null);
        var browser = new Foreground(2, 42, "browser", null);
        var ai = new Foreground(3, 43, "ai-app", "openai-desktop");
        (Observation E, List<EventRecord> Log) Ready()
        {
            var log = new List<EventRecord>(); var e = new Observation(catalog, log.Add);
            var q = e.Request("one", ordinary);
            Require(e.Reply("one", 42, new("snapshot", q.Epoch, q.Nonce, 1, false, true, null, catalog.Version), ordinary));
            e.Begin(); return (e, log);
        }
        BrowserReply Answer(SampleRequest q, string? site, long seq = 1, bool focused = true, bool permissions = true) =>
            new("snapshot", q.Epoch, q.Nonce, seq, focused, permissions, site, catalog.Version);
        try
        {
            Test("native-boundary-timestamp-tie-and-wrap", () =>
            {
                Require(NativeEventBoundary.Classify(110, 100, 99) == -1);
                Require(NativeEventBoundary.Classify(110, 100, 100) == 0);
                Require(NativeEventBoundary.Classify(110, 100, 101) == 1);
                Require(NativeEventBoundary.Classify(5, uint.MaxValue - 2, uint.MaxValue - 3) == -1);
                Require(NativeEventBoundary.Classify(5, uint.MaxValue - 2, 1) == 1);
                var (old, _) = Ready(); old.NativeBoundarySnapshot(ai.Window, ordinary);
                Require(!old.State.SignalObserved && old.State.CoverageInterrupted);
                var (current, _) = Ready(); current.NativeBoundarySnapshot(ai.Window, ai);
                Require(current.State.SignalObserved && !current.State.CoverageInterrupted);
            });
            Test("native-positive-and-background-negative", () =>
            {
                var (e, log) = Ready(); e.NativeSample(ordinary); Require(!e.State.SignalObserved);
                e.NativeSample(ai); Require(e.State.SignalObserved);
                e.NativeSample(ai); Require(log.Count(x => x.Category == "native-foreground") == 1);
            });
            Test("focused-browser-positive", () =>
            {
                var (e, _) = Ready(); var q = e.Request("one", browser);
                Require(e.Reply("one", 42, Answer(q, "chatgpt"), browser)); Require(e.State.SignalObserved);
            });
            Test("unfocused-browser-negative", () =>
            {
                var (e, _) = Ready(); var q = e.Request("one", ordinary);
                e.Reply("one", 42, Answer(q, "chatgpt", focused: false), ordinary);
                Require(!e.State.SignalObserved);
            });
            Test("stale-run-rejected", () =>
            {
                var (e, _) = Ready(); var old = e.Request("one", browser); e.NewRun(); e.Begin();
                e.Request("one", browser); Require(!e.Reply("one", 42, Answer(old, "chatgpt"), browser)); Require(!e.State.SignalObserved);
            });
            Test("stale-segment-and-replay-rejected", () =>
            {
                var (e, _) = Ready(); var old = e.Request("one", browser); e.Stop(); e.Begin();
                Require(!e.Reply("one", 42, Answer(old, "chatgpt"), browser));
                var q = e.Request("one", browser); Require(e.Reply("one", 42, Answer(q, null), browser));
                Require(!e.Reply("one", 42, Answer(q, "chatgpt"), browser)); Require(!e.State.SignalObserved);
            });
            Test("foreground-generation-race-rejected", () =>
            {
                var (e, _) = Ready(); var q = e.Request("one", browser);
                Require(!e.Reply("one", 42, Answer(q, "chatgpt"), ordinary));
                Require(!e.State.SignalObserved && e.State.CoverageInterrupted);
            });
            Test("late-browser-message-is-uncertain", () =>
            {
                var (e, _) = Ready(); double time = 1000; e.Now = () => time;
                var q = e.Request("one", browser); time += 751;
                Require(!e.Reply("one", 42, Answer(q, "chatgpt"), browser));
                Require(!e.State.SignalObserved && e.State.CoverageInterrupted);
            });
            Test("signal-survives-disconnect-and-followup", () =>
            {
                var (e, _) = Ready(); e.NativeSample(ai); var run = e.State.Run;
                e.Disconnected(); Require(e.State.SignalObserved && e.State.CoverageInterrupted);
                e.Stop(); e.Begin(); Require(e.State.Run == run && e.State.SignalObserved && e.State.CoverageInterrupted);
                e.NewRun(); Require(!e.State.SignalObserved && !e.State.CoverageInterrupted);
            });
            Test("revoked-permission-and-unknown-site-are-gaps", () =>
            {
                var (e, _) = Ready(); var q = e.Request("one", browser);
                e.Reply("one", 42, Answer(q, "chatgpt", permissions: false), browser);
                Require(e.State.CoverageInterrupted && !e.State.SignalObserved);
                q = e.Request("one", browser); e.Reply("one", 42, Answer(q, "not-in-catalog", 2), browser);
                Require(!e.State.SignalObserved);
            });
            Test("browser-process-mismatch-is-gap", () =>
            {
                var (e, _) = Ready(); var q = e.Request("one", browser);
                e.Reply("one", 99, Answer(q, "chatgpt"), browser);
                Require(e.State.CoverageInterrupted && !e.State.SignalObserved);
            });
            Test("unavailable-native-is-gap", () =>
            {
                var (e, _) = Ready(); e.NativeSample(new(0, 0, "unavailable", null)); Require(e.State.CoverageInterrupted);
            });
            Test("stopped-segment-cannot-record-signals", () =>
            {
                var (e, _) = Ready(); e.Stop(); e.NativeSample(ai); Require(!e.State.SignalObserved);
            });
            Test("catalog-does-not-classify-terminal-cli-or-editor", () =>
            {
                Require(catalog.App("codex.exe", "Codex") is null);
                Require(catalog.App("Code.exe", "Visual Studio Code") is null);
                Require(catalog.App("ChatGPT.exe", "Notepad") is null);
                Require(catalog.App("ChatGPT.exe", "Codex") == "openai-desktop");
            });
            Console.WriteLine(Json.Write(new { kind = "synthetic-state-fixtures", passed = passed.Count, cases = passed })); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(Json.Write(new { passed, error = e.GetType().Name })); return 1; }
    }
}
