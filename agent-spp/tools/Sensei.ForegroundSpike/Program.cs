using System.Diagnostics;
using System.Security.Principal;

namespace Sensei.ForegroundSpike;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--native-host") || args.Any(a => a.StartsWith("chrome-extension://", StringComparison.Ordinal)))
        {
            try { NativeBridge.Run().GetAwaiter().GetResult(); return 0; }
            catch (Exception e) when (e is IOException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException) { return 2; }
        }
        if (args.Contains("--self-test")) return SelfTest.Run();
        if (args.Contains("--summarize"))
        {
            var file = args[Array.IndexOf(args, "--summarize") + 1];
            var records = File.ReadLines(file).Take(100001).Select(line => System.Text.Json.JsonSerializer.Deserialize<EventRecord>(line, Json.Options)!).ToArray();
            if (records.Length > 100000) throw new InvalidOperationException("log_limit_exceeded");
            Console.WriteLine(Json.Write(records.GroupBy(r => (r.Launch, r.Run)).Select(group => new {
                group.Key.Launch, group.Key.Run,
                signalObserved = group.Any(r => r.Category is "native-foreground" or "browser-foreground"),
                coverageInterrupted = group.Any(r => r.Category == "coverage-interrupted") || !group.Any(r => r.Category == "run-finished"),
                finished = group.Any(r => r.Category == "run-finished"), events = group.Count()
            })));
            return 0;
        }
        if (args.Contains("--environment"))
        {
            using var user = WindowsIdentity.GetCurrent();
            Console.WriteLine(Json.Write(new { pipe = PipeHub.PipeName, windows = Environment.OSVersion.Version.ToString(),
                administrator = new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator), catalog = Catalog.Load().Version,
                monitors = Screen.AllScreens.Length }));
            return 0;
        }
        if (args.Contains("--target-info"))
        {
            using var process = Process.GetProcessById(int.Parse(args[Array.IndexOf(args, "--target-info") + 1]));
            var path = process.MainModule!.FileName;
            var info = FileVersionInfo.GetVersionInfo(path);
            var version = $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}.{info.FilePrivatePart}";
            Console.WriteLine(Json.Write(new { tool = Catalog.Load().App(path, info.ProductName ?? ""), executableVersion = version }));
            return 0;
        }
        if (args.Contains("--focus"))
        {
            var pid = uint.Parse(args[Array.IndexOf(args, "--focus") + 1]);
            nint target = 0;
            Native.EnumWindows((w, _) => { Native.GetWindowThreadProcessId(w, out var p); if (p == pid && Native.IsWindowVisible(w)) target = w; return true; }, 0);
            if (target == 0) return 3;
            Native.ShowWindow(target, 9);
            // Test actuator only: enable a foreground request using a synthetic Alt press.
            // Observation never reads keys. A failed actual focus change is not a sensor pass.
            Native.keybd_event(0x12, 0, 0, 0); Native.keybd_event(0x12, 0, 2, 0);
            Native.SetForegroundWindow(target);
            Thread.Sleep(100);
            return Native.GetForegroundWindow() == target ? 0 : 4;
        }
        if (!OperatingSystem.IsWindows()) return 2;
        if (args.Contains("--ordinary-window"))
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new Form { Text = "Ordinary window fixture / Обычное окно", ClientSize = new(440, 180) });
            return 0;
        }
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        { Console.Error.WriteLine("Run this experiment without administrator privileges."); return 2; }
        using var single = new Mutex(true, "Local\\Sensei.ForegroundSpike.v1", out var created);
        if (!created) { Console.Error.WriteLine("A foreground experiment is already running in this session."); return 2; }
        var directory = args.Contains("--output") ? args[Array.IndexOf(args, "--output") + 1] :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SenseiForegroundSpike", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(directory);
        ApplicationConfiguration.Initialize();
        Application.Run(new CaptureForm(Catalog.Load(), directory, args.Contains("--test-control"), args.Contains("--ru"), args.Contains("--ui-check")));
        return 0;
    }
}

internal sealed class CaptureForm : Form
{
    private readonly Catalog catalog;
    private readonly Observation engine;
    private readonly PipeHub hub;
    private readonly StreamWriter log;
    private readonly Label status;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    private readonly Native.WinEvent callback;
    private readonly nint hook, desktopHook;
    private uint started;
    private bool closing;
    private readonly bool ru;
    private string T(string en, string russian) => ru ? russian : en;
    public CaptureForm(Catalog catalog, string output, bool control, bool ru, bool uiCheck)
    {
        this.catalog = catalog; this.ru = ru;
        Text = T("Foreground observation experiment", "Эксперимент наблюдения за активными окнами");
        ClientSize = new(690, 600); MinimumSize = new(520, 650); StartPosition = FormStartPosition.CenterScreen;
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new(16), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        Controls.Add(panel);
        var description = new Label { AutoSize = true, MaximumSize = new(640, 0), Text = T(
            "Records recognized AI app/site identifiers locally. No traffic or content capture.",
            "Локальная запись идентификаторов известных ИИ-приложений и сайтов. Без трафика и содержимого.") };
        panel.Controls.Add(description);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        panel.Controls.Add(buttons);
        foreach (var (command, en, russian) in new[] { ("new", "New attempt", "Новый проход"), ("begin", "Start observation", "Начать наблюдение"), ("submit", "Submit and stop", "Сдать и остановить"), ("finish", "Finish attempt", "Завершить проход") })
        {
            var button = new Button { AutoSize = true, Text = T(en, russian) };
            button.Click += (_, _) => { try { ControlCommand(command); } catch (InvalidOperationException) { } };
            buttons.Controls.Add(button);
        }
        status = new Label { AutoSize = true, MaximumSize = new(640, 0) }; panel.Controls.Add(status);
        panel.Controls.SetChildIndex(status, 1);
        panel.Controls.Add(new Label { AutoSize = true, MaximumSize = new(640, 0), Text = T("Saved on this device: ", "Сохранено на устройстве: ") + output });
        void LayoutControls()
        {
            var width = Math.Max(250, panel.ClientSize.Width - panel.Padding.Horizontal - 20);
            description.MaximumSize = status.MaximumSize = new(width, 0);
            buttons.MaximumSize = new(width, 0); buttons.Width = width;
            if (panel.Controls[^1] is Label location) location.MaximumSize = new(width, 0);
        }
        panel.SizeChanged += (_, _) => LayoutControls(); LayoutControls();
        var file = Path.Combine(output, "events.jsonl");
        // CreateNew prevents silently mixing/replacing an earlier experiment log.
        log = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
        engine = new(catalog, record => log.WriteLine(Json.Write(record)));
        hub = new(catalog, action => { if (!closing && IsHandleCreated) BeginInvoke(action); }, () => engine, ControlCommand, control);
        callback = (_, kind, w, _, _, _, time) =>
        {
            if (kind == 0x20) { engine.Gap("desktop-switched"); return; }
            if (!engine.State.Active) return;
            var boundary = NativeEventBoundary.Classify((uint)Environment.TickCount, started, time);
            if (boundary < 0) return;
            if (boundary == 0)
            {
                // Never attribute a queued old HWND to a fresh attempt on a timestamp tie.
                engine.NativeBoundarySnapshot(w, catalog.ReadForeground());
            }
            else engine.NativeSample(catalog.ReadWindow(w));
            hub.Poll(true); RefreshStatus();
        };
        hook = Native.SetWinEventHook(3, 3, 0, callback, 0, 0, 0);
        desktopHook = Native.SetWinEventHook(0x20, 0x20, 0, callback, 0, 0, 0);
        if (hook == 0 || desktopHook == 0) throw new InvalidOperationException("foreground_hook_unavailable");
        timer.Tick += (_, _) => { if (engine.State.Active) engine.Tick(catalog.ReadForeground()); hub.Poll(); RefreshStatus(); };
        Shown += (_, _) => { _ = hub.Listen(); timer.Start(); RefreshStatus(); };
        if (uiCheck) Shown += async (_, _) =>
        {
            foreach (var width in new[] { 690, 520 })
            {
                ClientSize = new(width, 660); LayoutControls(); PerformLayout(); await Task.Delay(100);
                using var bitmap = new Bitmap(Width, Height); DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
                bitmap.Save(Path.Combine(output, $"ui-{(ru ? "ru" : "en")}-{width}.png"));
            }
            Close();
        };
        FormClosing += (_, _) =>
        {
            closing = true; timer.Stop(); engine.Gap("host-exit"); engine.Finish();
            Native.UnhookWinEvent(hook); Native.UnhookWinEvent(desktopHook); hub.Dispose(); log.Dispose();
        };
    }
    private object ControlCommand(string command)
    {
        switch (command)
        {
            case "new": engine.NewRun(); break;
            case "begin": started = (uint)Environment.TickCount; engine.Begin(); engine.NativeSample(catalog.ReadForeground()); break;
            case "submit": engine.Stop(); break;
            case "finish": engine.Finish(); break;
            case "status": break;
            case "quit": BeginInvoke(Close); break;
            default: throw new InvalidOperationException("unknown_command");
        }
        hub.Poll(true); RefreshStatus();
        var foreground = engine.State.Active ? catalog.ReadForeground() : new Foreground(0, 0, "ordinary", null);
        return new { state = engine.State, connections = hub.Connections, observerPid = Environment.ProcessId,
            transportState = hub.LastRejection, foreground = new { foreground.Kind, foreground.Tool, foreground.Pid } };
    }
    private void RefreshStatus()
    {
        var s = engine.State;
        status.Text = T("Observation: ", "Наблюдение: ") + (s.Active ? T("running", "идёт") : T("stopped", "остановлено")) +
            "\n" + T("AI app/site observed: ", "ИИ-приложение или сайт обнаружен: ") + (s.SignalObserved ? T("Yes", "Да") : T("No", "Нет")) +
            "\n" + T("Coverage interrupted: ", "Наблюдение прерывалось: ") + (s.CoverageInterrupted ? T("Yes", "Да") : T("No", "Нет")) +
            "\n" + T("Browser connections: ", "Подключения браузера: ") + hub.Connections;
    }
}
