using System.Diagnostics;

namespace Sensei.ForegroundSpike;

public sealed record EventRecord(Guid Launch, Guid Run, Guid? Segment, long Sequence, double HostMs,
    string Category, string? Tool, string CatalogVersion, string SensorVersion = "foreground-spike/0.1.0");
public sealed record ObservationState(Guid? Run, Guid? Segment, bool Active, bool SignalObserved,
    bool CoverageInterrupted, int Events);
public sealed record BrowserReply(string Type, string Epoch, string Nonce, long Sequence,
    bool Focused, bool Permissions, string? Site, string CatalogVersion);
public sealed record SampleRequest(string Type, string Epoch, string Nonce, bool Active);

public static class NativeEventBoundary
{
    // WinEvent timestamps and TickCount use wrapping 32-bit milliseconds. A tie
    // cannot establish whether a queued event preceded this segment's start.
    public static int Classify(uint now, uint segmentStart, uint eventTime)
    {
        var age = unchecked(now - eventTime);
        var elapsed = unchecked(now - segmentStart);
        return age > elapsed ? -1 : age == elapsed ? 0 : 1;
    }
}

// No UI, traffic, filesystem identity or browser URL enters this state machine.
public sealed class Observation(Catalog catalog, Action<EventRecord> persist)
{
    private readonly Guid launch = Guid.NewGuid();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Dictionary<string, (string Nonce, long Sent, nint Window, uint Pid)> pending = [];
    private readonly Dictionary<string, long> browserSequences = [];
    private Guid? run, segment;
    private bool signal, interrupted;
    private long sequence;
    private int eventCount;
    private string epoch = Guid.NewGuid().ToString("N");
    private string? lastNative, lastBrowser;
    private long lastBrowserReply;
    private bool browserReady;
    public Func<double> Now { get; set; } = () => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
    public ObservationState State => new(run, segment, segment is not null, signal, interrupted, eventCount);

    public void NewRun()
    {
        Finish(); run = Guid.NewGuid(); signal = interrupted = false; eventCount = 0;
        Record("run-created");
    }
    public void Begin()
    {
        if (segment is not null) throw new InvalidOperationException("segment_already_active");
        if (run is null) NewRun();
        segment = Guid.NewGuid(); epoch = Guid.NewGuid().ToString("N");
        pending.Clear(); browserSequences.Clear(); lastNative = lastBrowser = lastGap = null;
        Record("segment-started");
        // Browser handshake is required before begin, but snapshots are renewed per segment.
        if (!browserReady) Gap("browser-not-connected");
    }
    public void Stop()
    {
        if (segment is null) return;
        Record("segment-stopped"); segment = null; epoch = Guid.NewGuid().ToString("N"); pending.Clear();
    }
    public void Finish()
    {
        if (run is null) return;
        Stop(); Record("run-finished"); run = null;
    }
    public void NativeSample(Foreground f)
    {
        if (segment is null) return;
        if (f.Kind == "unavailable") { Gap("native-unavailable"); return; }
        var current = f.Kind + ":" + f.Tool;
        if (f.Kind == "ai-app" && current != lastNative) Signal("native-foreground", f.Tool!);
        if (current != lastNative) lastBrowser = null;
        lastNative = current;
    }
    public void NativeBoundarySnapshot(nint eventWindow, Foreground current)
    {
        // A fresh matching foreground state is valid even if the queued event's
        // ordering is ambiguous. A different old HWND cannot be assigned to this run.
        if (eventWindow != current.Window) Gap("native-boundary-ambiguous");
        NativeSample(current);
    }
    public SampleRequest Request(string connection, Foreground f)
    {
        var nonce = Guid.NewGuid().ToString("N");
        pending[connection] = (nonce, (long)Now(), f.Window, f.Pid);
        return new("sample", epoch, nonce, segment is not null);
    }
    public bool Reply(string connection, uint browserPid, BrowserReply reply, Foreground current)
    {
        if (!pending.TryGetValue(connection, out var request) || reply.Type != "snapshot" ||
            reply.Nonce != request.Nonce || reply.Epoch != epoch || reply.Sequence <= browserSequences.GetValueOrDefault(connection))
            return false;
        pending.Remove(connection);
        browserSequences[connection] = reply.Sequence;
        if (Now() - request.Sent > 750 || request.Window != current.Window || request.Pid != current.Pid)
        { Gap("browser-sample-ambiguous"); return false; }
        if (!reply.Permissions || reply.CatalogVersion != catalog.Version ||
            reply.Site is not null && !catalog.Sites.Any(s => s.Id == reply.Site))
        { Gap("browser-permission-or-catalog"); browserReady = false; return false; }
        browserReady = true; lastBrowserReply = (long)Now();
        if (segment is null) return true;
        if (current.Kind != "browser") { lastBrowser = null; return true; }
        if (browserPid != current.Pid || !reply.Focused) { Gap("browser-profile-unavailable"); return false; }
        if (reply.Site is not null && reply.Site != lastBrowser) Signal("browser-foreground", reply.Site);
        lastBrowser = reply.Site;
        return true;
    }
    public void Tick(Foreground current)
    {
        if (segment is null) return;
        NativeSample(current);
        if (!browserReady || Now() - lastBrowserReply > 1500) Gap("browser-heartbeat-lost");
    }
    public void Disconnected() { browserReady = false; lastBrowser = null; Gap("browser-disconnected"); }
    public void Gap(string reason)
    {
        if (segment is null) return;
        if (!interrupted) Record("coverage-interrupted");
        interrupted = true;
        // Reasons are a bounded code supplied by the observer, never external text.
        if (lastGap != reason) { Record(reason); lastGap = reason; }
    }
    private string? lastGap;
    private void Signal(string category, string tool) { signal = true; Record(category, tool); }
    private void Record(string category, string? tool = null)
    {
        if (run is not { } id) return;
        eventCount++;
        persist(new(launch, id, segment, ++sequence, Math.Round(clock.Elapsed.TotalMilliseconds, 3), category, tool, catalog.Version));
    }
}
