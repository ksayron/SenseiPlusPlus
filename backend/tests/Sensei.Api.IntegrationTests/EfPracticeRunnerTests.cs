using Microsoft.Extensions.Configuration;
using Sensei.Host.Integrations;
using Sensei.Modules.Learning.Application;

namespace Sensei.Api.IntegrationTests;

public class EfPracticeRunnerTests
{
    [Fact]
    public async Task Actual_sqlite_commands_and_ordered_rows()
    {
        if (Environment.GetEnvironmentVariable("SENSEI_TEST_EF_IMAGE")!="1") return;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {["PracticeRunner:Enabled"]="true"}).Build();
        var executor = new PracticeCodeExecutor(configuration);
        async Task Check(string source,bool transfer,bool pass,string text)
        {
            var result=await executor.Execute(source,transfer,1,CancellationToken.None,orders:true);
            Assert.True(result.Passed==pass && result.Output.Contains(text,StringComparison.Ordinal),result.Output);
        }
        await Check(EfOrders.Starter,false,false,"[5, 17]");
        await Check(EfOrders.Reference,true,true,"[1, 1]");
        await Check("""
public static class Solution
{
    public static Row[] Load(Shop db)
    {
        var totals=db.Lines.GroupBy(l=>l.OrderId).Select(g=>new {Id=g.Key, Units=g.Sum(l=>l.Quantity)})
            .ToDictionary(x=>x.Id,x=>x.Units);
        return db.Orders.OrderByDescending(o=>o.Day).ThenBy(o=>o.Id).AsEnumerable()
            .Select(o=>new Row(o.Id,totals.GetValueOrDefault(o.Id))).ToArray();
    }
}
""",true,true,"[2, 2]");
        await Check(EfOrders.Reference.Replace("ThenBy(","ThenByDescending(",StringComparison.Ordinal),true,false,"stage_orders_result");
        await Check(EfOrders.Reference.Replace("l.Quantity","1",StringComparison.Ordinal),false,false,"stage_orders_result");
        await Check("public class Solution {",false,false,"compile_error");
    }
}