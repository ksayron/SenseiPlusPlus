using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Learning.Application;

namespace Sensei.Host.Integrations;

public sealed record CodeExecution(bool? Passed, string Output);
// Only this trusted controller has Docker access. Submissions receive neither a socket nor host files.
public sealed class PracticeCodeExecutor(IConfiguration config)
{
    private readonly SemaphoreSlim slots = new(1);
    public bool Enabled => config.GetValue<bool>("PracticeRunner:Enabled");
    public async Task<CodeExecution> Execute(string source, bool transfer, int variant, CancellationToken ct, bool isolatedStages = false, bool orders = false, bool slotsTask = false, ChapterProgram? chapter = null)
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
            var image = slotsTask ? config["PracticeRunner:CancellationImage"] ?? "sensei-practice-cancel:1" : orders ? config["PracticeRunner:EfImage"] ?? "sensei-practice-ef:1" : config["PracticeRunner:Image"] ?? "sensei-practice-runner:2";
            var create = await Docker(["create", "--pull", "never", "--user", "1654:1654", "--name", name, "--label", "sensei.practice=true", "--network", "none", "--read-only", "--cap-drop", "ALL", "--security-opt", "no-new-privileges", "--memory", "1g", "--memory-swap", "1g", "--cpus", "1", "--pids-limit", "96", "--env", "DOTNET_PROCESSOR_COUNT=1", "--ulimit", "nofile=1024:1024", "--ulimit", "core=0:0", "--tmpfs", "/work:rw,nosuid,nodev,size=128m,uid=1654,gid=1654", "--tmpfs", "/tmp:rw,nosuid,nodev,size=16m,mode=1777", image, "sleep", "90"], token);
            if (create.Code != 0) return new(null, "runner_unavailable");
            if ((await Docker(["start", name], token)).Code != 0) return new(null, "runner_start_failed");
            // Stream source to one fixed filename inside tmpfs; no host mount or user-controlled shell text.
            var copy = await Docker(["exec", "-i", name, "sh", "-c", "cat > /work/Solution.cs"], token, chapter is null ? source : source + "\n" + chapter.Adapter(transfer));
            if (copy.Code != 0) return new(null, "runner_copy_failed");
            var build = await Docker(["exec", name, "sh", "-c", "cp /template/* /work/ && dotnet build /work/Submission.csproj" + (chapter is null ? "" : " -p:OutputType=Exe -p:StartupObject=SenseiChecks") + " -c Release -o /work/out --nologo -v:q --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false"], token);
            if (build.Code != 0) return build.Output.Contains("Out of memory", StringComparison.OrdinalIgnoreCase)
                ? new(null, "runner_resource_limit") : Diagnostics(build.Output) is { Length: > 0 } errors ? new(false, "compile_error\n" + errors) : new(null, "runner_build_failed");
            if (chapter is not null)
            {
                var run = await Docker(["exec", name, "dotnet", "/work/out/Submission.dll"], token);
                if (run.Code != 0) return new(false,"stage_chapter_execution");
                var tests = chapter.Tests(transfer);
                var actual = run.Output.Replace("\r", "").Split('\n');
                if (actual.Length != tests.Length) return new(false,"stage_chapter_output");
                for (int i = 0; i < tests.Length; ++i)
                    if (actual[i] != tests[i].Expected)
                        return new(false,"stage_chapter_" + chapter.Key + "_" + tests[i].Key);
                return new(true,"behavior_verified");
            }
            if (slotsTask)
            {
                var run = await Docker(["exec", name, "dotnet", "/cancel/CancellationHarness.dll", "/work/out/Submission.dll",
                    transfer ? "grade" : "preview"],token);
                if(run.Code!=0) return new(null,"runner_protocol_error");
                return run.Output switch
                {
                    "ok" => new(true,"behavior_verified"),
                    "signature" or "next" or "acquire" or "token" or "queued" or "running" or "early" or "error" or "permit"
                        => new(false,"stage_cancel_"+run.Output),
                    _ => new(null,"runner_protocol_error")
                };
            }
            if (orders)
            {
                var run = await Docker(["exec", name, "dotnet", "/app/EfHarness.dll", "/work/out/Submission.dll",
                    transfer ? "grade" : "preview", variant.ToString(System.Globalization.CultureInfo.InvariantCulture)], token);
                if (run.Code != 0) return new(false, "stage_orders_runtime");
                try
                {
                    using var document = JsonDocument.Parse(run.Output);
                    int[] sizes = transfer ? [4,16,0,1,53,119] : [4,16];
                    var rows = document.RootElement.EnumerateArray().ToArray();
                    if(rows.Length!=sizes.Length) return new(null,"runner_protocol_error");
                    var counts=new List<int>();
                    for(int i=0;i<sizes.Length;i++)
                    {
                        var row=rows[i];
                        if(row.GetProperty("count").GetInt32()!=sizes[i]) return new(null,"runner_protocol_error");
                        if(!row.GetProperty("matches").GetBoolean()) return new(false,"stage_orders_result");
                        var commands=row.GetProperty("commands").GetInt32();
                        if(commands<1) return new(false,"stage_orders_missing");
                        counts.Add(commands);
                    }
                    return new(counts.All(n=>n<=2), "SQL [4, 16] → ["+counts[0]+", "+counts[1]+"] · peak "+counts.Max()+"/2");
                }
                catch(Exception ex) when(ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
                { return new(null,"runner_protocol_error"); }
            }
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
                    if (isolatedStages)
                    {
                        if (!root.GetProperty("singleton").GetBoolean())
                            return new(false, "stage_processor_not_singleton");
                        if (mode == "failure" && !root.GetProperty("caught").GetBoolean())
                            return new(false, "stage_failure_suppressed");
                        if (!root.GetProperty("disposedBeforeReturn").GetBoolean() || records.Any(x => !x.GetProperty("disposed").GetBoolean()))
                            return new(false, "stage_scope_not_disposed");
                        if (records.Any(x => x.GetProperty("calls").GetInt32() != 1) ||
                            records.Select(x => x.GetProperty("id").GetGuid()).Distinct().Count() != records.Length)
                            return new(false, "stage_work_unit_reused_or_not_executed");
                        if (records.Length != 2 * count + (mode == "failure" ? 1 : 0))
                            return new(false, mode == "failure" ? "stage_failure_did_not_abort" : "stage_two_required");
                        continue;
                    }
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
        catch (System.ComponentModel.Win32Exception) { return new(null, "runner_unavailable"); }
        catch (OperationCanceledException) { return new(null, ct.IsCancellationRequested ? "cancelled" : "execution_timeout"); }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await Docker(["rm", "-f", name], cleanup.Token); } catch (Exception e) when (e is OperationCanceledException or System.ComponentModel.Win32Exception) { }
            slots.Release();
        }
    }
    internal static string Diagnostics(string log) => string.Join("\n", log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(line => line.Contains("error CS", StringComparison.Ordinal))
        .Select(line => line.Replace("/work/Solution.cs", "Solution.cs", StringComparison.Ordinal).Replace(" [/work/Submission.csproj]", "", StringComparison.Ordinal))
        .Distinct(StringComparer.Ordinal).Take(8));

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
