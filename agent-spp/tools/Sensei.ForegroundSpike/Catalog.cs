using System.Diagnostics;
using System.Text.Json;

namespace Sensei.ForegroundSpike;

public sealed record AppRule(string Id, string[] Executables, string[] Products);
public sealed record SiteRule(string Id, string Host, string? PathPrefix);
public sealed record Catalog(string Version, AppRule[] Apps, SiteRule[] Sites, string[] Browsers)
{
    public static Catalog Load() => JsonSerializer.Deserialize<Catalog>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "catalog.json")), Json.Options)!;

    public string? App(string path, string product) => Apps.FirstOrDefault(a =>
        a.Executables.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase) &&
        a.Products.Contains(product, StringComparer.OrdinalIgnoreCase))?.Id;

    // All identity material is transient. Never persist the path or product text.
    public Foreground ReadForeground() => ReadWindow(Native.GetForegroundWindow());
    public Foreground ReadWindow(nint window)
    {
        if (window == 0) return new(window, 0, "unavailable", null);
        Native.GetWindowThreadProcessId(window, out var pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            var path = process.MainModule?.FileName;
            if (path is null) return new(window, pid, "unavailable", null);
            if (pid == Environment.ProcessId) return new(window, pid, "ordinary", null);
            if (Browsers.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
                return new(window, pid, "browser", null);
            var id = App(path, FileVersionInfo.GetVersionInfo(path).ProductName ?? "");
            return new(window, pid, id is null ? "ordinary" : "ai-app", id);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
        { return new(window, pid, "unavailable", null); }
    }
}

public sealed record Foreground(nint Window, uint Pid, string Kind, string? Tool);
public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
}
