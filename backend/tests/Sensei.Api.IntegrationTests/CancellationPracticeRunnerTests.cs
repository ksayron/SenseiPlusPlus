using Microsoft.Extensions.Configuration;
using Sensei.Host.Integrations;
using Sensei.Modules.Learning.Application;

namespace Sensei.Api.IntegrationTests;

public class CancellationPracticeRunnerTests
{
    [Fact]
    public async Task Queue_ownership_and_failure_paths()
    {
        if(Environment.GetEnvironmentVariable("SENSEI_TEST_CANCEL_IMAGE")!="1")return;
        var configuration=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {["PracticeRunner:Enabled"]="true"}).Build();
        var executor=new PracticeCodeExecutor(configuration);
        async Task Check(string source,bool transfer,string expected)
        {
            var result=await executor.Execute(source,transfer,0,CancellationToken.None,slotsTask:true);
            Assert.True(result.Passed==(expected=="behavior_verified") && result.Output.StartsWith(expected,StringComparison.Ordinal),result.Output);
        }
        const string good=SlotCancellation.Reference;
        await Check(SlotCancellation.Starter,false,"stage_cancel_running");
        await Check(good,true,"behavior_verified");
        await Check("""
public static class Solution
{
    public static async Task<int> RunAsync(SemaphoreSlim slots, Func<CancellationToken,Task<int>> io, CancellationToken token)
    {
        bool acquired=false;
        try { await slots.WaitAsync(token); acquired=true; return await io(token); }
        finally { if(acquired) slots.Release(); }
    }
}
""",true,"behavior_verified");
        await Check(good.Replace("io(token)","io(CancellationToken.None)",StringComparison.Ordinal),false,"stage_cancel_token");
        await Check(good.Replace("WaitAsync(token)","WaitAsync()",StringComparison.Ordinal),false,"stage_cancel_queued");
        await Check(good.Replace("await slots.WaitAsync(token);","",StringComparison.Ordinal).Replace("return await","await slots.WaitAsync(token); return await",StringComparison.Ordinal),false,"stage_cancel_queued");
        await Check(good.Replace("return await io(token);","try { return await io(token); } catch (InvalidOperationException) { return 0; }",StringComparison.Ordinal),true,"stage_cancel_error");
        await Check("public class Solution {",false,"compile_error");
    }
}