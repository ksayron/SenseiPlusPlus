using Microsoft.Extensions.Configuration;
using Sensei.Host.Integrations;
using Sensei.Modules.Learning.Application;

namespace Sensei.Api.IntegrationTests;

public sealed class PracticeCodeExecutorTests
{
    [Fact]
    public async Task Isolated_DI_preview_and_grading_compile_the_submission_and_report_source_locations()
    {
        var runner = Runner();
        var preview = await runner.Execute(PracticeCatalogue.StageReference, false, 0, CancellationToken.None, isolatedStages: true);
        Assert.True(preview.Passed, preview.Output);
        var final = await runner.Execute(PracticeCatalogue.StageReference, true, 0, CancellationToken.None, isolatedStages: true);
        Assert.True(final.Passed, final.Output);
        var invalid = await runner.Execute("public class Demo {", false, 0, CancellationToken.None, isolatedStages: true);
        Assert.False(invalid.Passed, invalid.Output);
        Assert.Contains("Solution.cs(1,", invalid.Output);
        Assert.Contains("error CS", invalid.Output);
    }

    [Fact]
    public void Compiler_feedback_retains_positions_and_deduplicates_msbuild_summary()
    {
        const string line = "/work/Solution.cs(12,9): error CS1002: ; expected [/work/Submission.csproj]";
        Assert.Equal("Solution.cs(12,9): error CS1002: ; expected",
            PracticeCodeExecutor.Diagnostics($"Build FAILED.\n{line}\n{line}\n1 Error(s)"));
    }

    [Fact]
    public async Task Revised_DI_transfer_requires_two_distinct_work_units_and_accepts_legacy_reference_only_for_old_transfer()
    {
        var runner = Runner();
        var old = await runner.Execute(PracticeCatalogue.ReferenceCode, true, 0, CancellationToken.None);
        Assert.True(old.Passed, old.Output);
        var newWithOldAnswer = await runner.Execute(PracticeCatalogue.ReferenceCode, true, 0, CancellationToken.None, isolatedStages: true);
        Assert.False(newWithOldAnswer.Passed, newWithOldAnswer.Output);
        Assert.Equal("stage_two_required", newWithOldAnswer.Output);
        var starter = await runner.Execute(PracticeCatalogue.StageStarter, true, 0, CancellationToken.None, isolatedStages: true);
        Assert.False(starter.Passed, starter.Output);
        Assert.Equal("stage_work_unit_reused_or_not_executed", starter.Output);
        var revised = await runner.Execute(PracticeCatalogue.StageReference, true, 1, CancellationToken.None, isolatedStages: true);
        Assert.True(revised.Passed, revised.Output);
    }

    private static PracticeCodeExecutor Runner()=>new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["PracticeRunner:Enabled"]="true"}).Build());
    [Fact]
    public async Task Real_compiler_accepts_two_implementations_and_rejects_captive_or_leaking_lifetimes()
    {
        var runner=Runner();
        var first=await runner.Execute(PracticeCatalogue.ReferenceCode,true,1,CancellationToken.None); Assert.True(first.Passed,first.Output);
        var alternative=PracticeCatalogue.ReferenceCode.ReplaceLineEndings("\n").Replace("using var scope = scopes.CreateScope();\n        scope.ServiceProvider.GetRequiredService<WorkUnit>().Execute();", "var scope = scopes.CreateScope();\n        try { scope.ServiceProvider.GetRequiredService<WorkUnit>().Execute(); }\n        finally { scope.Dispose(); }");
        Assert.NotEqual(PracticeCatalogue.ReferenceCode,alternative);
        Assert.True((await runner.Execute(alternative,true,0,CancellationToken.None)).Passed);
        Assert.False((await runner.Execute(PracticeCatalogue.Starter,false,0,CancellationToken.None)).Passed);
        Assert.False((await runner.Execute(PracticeCatalogue.ReferenceCode.Replace("using var scope", "var scope"),true,0,CancellationToken.None)).Passed);
    }
    [Fact]
    public async Task Cancellation_and_output_flood_are_bounded_and_do_not_produce_a_passing_result()
    {
        var runner=Runner();using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var loop=PracticeCatalogue.ReferenceCode.Replace("scope.ServiceProvider.GetRequiredService<WorkUnit>().Execute();","while (true) { Console.Error.WriteLine(new string('x',4096)); }");
        var result=await runner.Execute(loop,true,0,cancel.Token);
        Assert.Null(result.Passed);Assert.Equal("cancelled",result.Output);
    }
    [Fact]
    public async Task Submission_has_no_root_socket_network_or_host_secrets()
    {
        var safe=PracticeCatalogue.ReferenceCode.Replace("scope.ServiceProvider.GetRequiredService<WorkUnit>().Execute();", """
            if (System.IO.File.Exists("/var/run/docker.sock")) throw new Exception("socket");
            if (Environment.GetEnvironmentVariable("ConnectionStrings__Sensei") != null) throw new Exception("host_secret");
            if (System.IO.File.ReadAllText("/proc/self/status").Contains("Uid:\t0\t")) throw new Exception("root");
            if (System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.NetworkInterfaceType!=System.Net.NetworkInformation.NetworkInterfaceType.Loopback)) throw new Exception("network");
            scope.ServiceProvider.GetRequiredService<WorkUnit>().Execute();
            """);
        var result=await Runner().Execute(safe,true,0,CancellationToken.None); Assert.True(result.Passed,result.Output);
    }
}
