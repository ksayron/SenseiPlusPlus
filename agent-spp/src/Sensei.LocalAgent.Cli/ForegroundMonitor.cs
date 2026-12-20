using System.Diagnostics;
using System.Runtime.InteropServices;
using Sensei.Client.Contracts;

namespace Sensei.LocalAgent.Cli;

// A segment owns the sampler. Never enumerate the process list, inspect window titles,
// or retain the name/path of an application outside this classification call.
public sealed class ForegroundMonitor : IDisposable
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    private readonly object gate = new();
    private readonly Timer timer;
    private readonly string[] allowed;
    private readonly IDisposable? lease;
    private readonly Func<string>? sample;
    private long renewed = Environment.TickCount64;
    private bool disposed;
    private bool ai, switched, gap;
    public bool Alive { get { lock (gate) return !disposed && Environment.TickCount64 - renewed <= 4500; } }

    public ForegroundMonitor(string[] exceptions, IDisposable? lease = null, Func<string>? sample = null)
    {
        this.lease = lease;
        this.sample = sample;
        allowed = exceptions;
        timer = new Timer(_ => Sample(), null, Timeout.Infinite, Timeout.Infinite);
        Sample();
        timer.Change(200, 200);
    }

    public static string Classify(string executable, string product, string publisher, string[] allowed)
    {
        var app = executable.ToLowerInvariant();
        if (app == "chrome.exe") return "Browser";
        if (app is "msedge.exe" or "firefox.exe" or "brave.exe" or "opera.exe" or "explorer.exe"
            or "shellexperiencehost.exe" or "searchhost.exe" or "startmenuexperiencehost.exe" or "lockapp.exe"
            or "applicationframehost.exe" or "textinputhost.exe" or "systemsettings.exe" or "consent.exe") return "Gap";
        if (app == "chatgpt.exe" && product is "ChatGPT" or "Codex" ||
            app == "claude.exe" && product == "Claude") return "AI";
        var identity = app switch {
            "teams.exe" or "ms-teams.exe" when publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) => "Teams",
            "slack.exe" when publisher.Contains("Slack", StringComparison.OrdinalIgnoreCase) => "Slack",
            "zoom.exe" when publisher.Contains("Zoom", StringComparison.OrdinalIgnoreCase) => "Zoom",
            _ => null
        };
        if (identity != null && allowed.Contains(identity)) return "Allowed";
        if (identity == null && app is "teams.exe" or "ms-teams.exe" or "slack.exe" or "zoom.exe") return "Gap";
        return "Switch";
    }

    private static string Read(string[] allowed)
    {
        if (!OperatingSystem.IsWindows()) return "Gap";
        var window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out var pid) == 0) return "Gap";
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (process.MainModule?.FileName is not { } path) return "Gap";
            var info = FileVersionInfo.GetVersionInfo(path);
            return GetForegroundWindow() != window ? "Gap" :
                Classify(Path.GetFileName(path), info.ProductName ?? "", info.CompanyName ?? "", allowed);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
        { return "Gap"; }
    }
    private void Sample()
    {
        lock (gate)
        {
            if (!Alive) { Dispose(); return; }
            var kind = sample?.Invoke() ?? Read(allowed);
            ai |= kind == "AI"; switched |= kind == "Switch"; gap |= kind == "Gap";
        }
    }
    public Observation Drain(Observation previous)
    {
        lock (gate)
        {
            gap |= !Alive; renewed = Environment.TickCount64;
            var value = previous with { Ai = previous.Ai || ai, Switch = previous.Switch || switched,
                Interrupted = previous.Interrupted || gap };
            ai = switched = gap = false;
            return value;
        }
    }
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            timer.Dispose();
            lease?.Dispose();
        }
    }
}
