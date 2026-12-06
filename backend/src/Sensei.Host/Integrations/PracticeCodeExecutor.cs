using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Sensei.Modules.Learning.Domain;

namespace Sensei.Host.Integrations;

public sealed record CodeExecution(bool? Passed, string Output);
// Only this trusted controller has Docker access. Submissions receive neither a socket nor host files.
public sealed class PracticeCodeExecutor(IConfiguration config)
{
    private readonly SemaphoreSlim slots = new(1);
    public bool Enabled => config.GetValue<bool>("PracticeRunner:Enabled");
    public async Task<CodeExecution> Execute(string source, bool transfer, int variant, CancellationToken ct)
    {
        if (!Enabled) return new(null, "runner_unavailable");
        if (source.Length is < 1 or > 30000) return new(null, "source_too_large");
        await slots.WaitAsync(ct);
        var name = $"sensei-practice-{Guid.NewGuid():N}";
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(45));
            var token = deadline.Token;
            var image = config["PracticeRunner:Image"] ?? "sensei-practice-runner:2";
            var create = await Docker(["create", "--name", name, "--label", "sensei.practice=true", "--network", "none", "--read-only", "--cap-drop", "ALL", "--security-opt", "no-new-privileges", "--memory", "1g", "--memory-swap", "1g", "--cpus", "1", "--pids-limit", "96", "--env", "DOTNET_PROCESSOR_COUNT=1", "--ulimit", "nofile=1024:1024", "--ulimit", "core=0:0", "--tmpfs", "/work:rw,nosuid,nodev,size=128m,uid=1654,gid=1654", "--tmpfs", "/tmp:rw,nosuid,nodev,size=16m,mode=1777", image, "sleep", "90"], token);
            if (create.Code != 0) return new(null, "runner_unavailable");
            if ((await Docker(["start", name], token)).Code != 0) return new(null, "runner_start_failed");
            // Stream source to one fixed filename inside tmpfs; no host mount or user-controlled shell text.
            var copy = await Docker(["exec", "-i", name, "sh", "-c", "cat > /work/Solution.cs"], token, source);
            if (copy.Code != 0) return new(null, "runner_copy_failed");
            var build = await Docker(["exec", name, "sh", "-c", "cp /template/* /work/ && dotnet build /work/Submission.csproj -c Release -o /work/out --nologo -v:q --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false"], token);
            if (build.Code != 0) return build.Output.Contains("Out of memory", StringComparison.OrdinalIgnoreCase)
                ? new(null, "runner_resource_limit") : new(false, "compile_error\n" + build.Output);
            foreach (var mode in transfer ? new[] { "sequential", "parallel", "failure" } : new[] { "sequential", "failure" })
            {
                var count = transfer ? variant % 2 + 4 : 2;
                var run = await Docker(["exec", name, "dotnet", "/app/Harness.dll", "/work/out/Submission.dll", mode, count.ToString(System.Globalization.CultureInfo.InvariantCulture)], token);
                if (run.Code != 0) return new(false, $"behavior_failed:{mode}\n{run.Output}");
                try
                {
                    using var result = JsonDocument.Parse(run.Output);
                    var root = result.RootElement;
                    var records = root.GetProperty("records").EnumerateArray().ToArray();
                    if (!root.GetProperty("singleton").GetBoolean() || !root.GetProperty("disposedBeforeReturn").GetBoolean() ||
                        records.Length != count + (mode == "failure" ? 1 : 0) ||
                        records.Any(x => x.GetProperty("calls").GetInt32() != 1 || !x.GetProperty("disposed").GetBoolean()) ||
                        records.Select(x => x.GetProperty("id").GetGuid()).Distinct().Count() != records.Length ||
                        mode == "failure" && !root.GetProperty("caught").GetBoolean())
                        return new(false, $"behavior_failed:{mode}");
                }
                catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
                { return new(false, "invalid_test_observation"); }
            }
            return new(true, "behavior_verified");
        }
        catch (OperationCanceledException) { return new(null, ct.IsCancellationRequested ? "cancelled" : "execution_timeout"); }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await Docker(["rm", "-f", name], cleanup.Token); } catch (Exception e) when (e is OperationCanceledException or System.ComponentModel.Win32Exception) { }
            slots.Release();
        }
    }
    private static async Task<(int Code, string Output)> Docker(string[] args, CancellationToken ct, string? input = null)
    {
        var start = new ProcessStartInfo("docker") { RedirectStandardInput = input is not null, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("docker_start_failed");
        var output = new StringBuilder(); var gate = new object();
        async Task Drain(StreamReader reader)
        {
            var buffer = new char[1024]; int n;
            while ((n = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None)) > 0)
                lock (gate) { if (output.Length < 8192) output.Append(buffer, 0, Math.Min(n, 8192 - output.Length)); }
        }
        var drains = Task.WhenAll(Drain(process.StandardOutput), Drain(process.StandardError));
        if (input is not null) { await process.StandardInput.WriteAsync(input.AsMemory(), ct); process.StandardInput.Close(); }
        try { await process.WaitForExitAsync(ct); }
        catch { if (!process.HasExited) process.Kill(true); throw; }
        finally { await drains; }
        return (process.ExitCode, output.ToString().Trim());
    }
}
