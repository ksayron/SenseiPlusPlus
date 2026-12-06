using Sensei.Modules.Learning.Domain;
using Sensei.Modules.Evidence.Domain;

namespace Sensei.UnitTests;

public sealed class PracticeScenarioTests
{
    private static readonly string[] Edges=["broker:consumer:deliver","consumer:database:write","consumer:broker:ack"];
    [Fact]
    public void Failure_windows_have_different_observable_consequences()
    {
        var early=new PracticeAnswer(Edges:Edges);
        Assert.False(PracticePolicy.Simulate(early,"before-write").Safe);
        Assert.True(PracticePolicy.Simulate(early,"after-write").Safe);
        var late=early with{AckAfterWrite=true};
        Assert.True(PracticePolicy.Simulate(late,"before-write").Safe);
        Assert.Contains("effect_duplicated",PracticePolicy.Simulate(late,"after-write").Trace);
        Assert.True(PracticePolicy.Simulate(late with{Deduplicate=true},"after-write").Safe);
        Assert.False(PracticePolicy.Simulate(late with{Edges=["database:broker:ack"]},"before-write").Safe);
    }
    [Fact]
    public void Assistance_changes_weight_and_latest_family_replaces_previous_evidence()
    {
        var now=DateTimeOffset.UtcNow;
        PracticeEvidence E(string family,double score,int help,int minute)=>new(){Family=family,Score=score,Weight=PracticePolicy.Weight(help),ReceivedAt=now.AddMinutes(minute)};
        Assert.Null(PracticeEstimatePolicy.Estimate([]));
        Assert.Equal(1,PracticeEstimatePolicy.Estimate([E("a",1,2,0)]));
        Assert.Equal(1d/3,PracticeEstimatePolicy.Estimate([E("a",0,0,0),E("b",1,1,1)]));
        Assert.Equal(1,PracticeEstimatePolicy.Estimate([E("a",0,0,0),E("a",1,0,1)]));
        var many=Enumerable.Range(0,21).Select(i=>E(i.ToString(),i==0?0:1,0,i));
        Assert.Equal(1,PracticeEstimatePolicy.Estimate(many));
    }
}
