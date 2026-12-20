using System.Reflection;
using System.Runtime.Loader;

var output=Console.Out;
Console.SetOut(TextWriter.Null);
var method=AssemblyLoadContext.Default.LoadFromAssemblyPath(args[0]).GetType("Solution")?.GetMethod("RunAsync",BindingFlags.Public|BindingFlags.Static);
if(method==null){output.WriteLine("signature");return;}
Func<SemaphoreSlim,Func<CancellationToken,Task<int>>,CancellationToken,Task<int>> run;
try {run=method.CreateDelegate<Func<SemaphoreSlim,Func<CancellationToken,Task<int>>,CancellationToken,Task<int>>>();}
catch(ArgumentException){output.WriteLine("signature");return;}

var stage="signature";
var timeout=TimeSpan.FromSeconds(4);
Task<int> Invoke(SemaphoreSlim gate,Func<CancellationToken,Task<int>> io,CancellationToken token) =>
    Task.Run(()=>run(gate,io,token)).WaitAsync(timeout);
void Require(bool condition){if(!condition)throw new InvalidOperationException();}
async Task Cancelled(Task<int> task,CancellationToken token)
{
    try {await task;}
    catch(OperationCanceledException ex) when (ex.CancellationToken==token){return;}
    throw new InvalidOperationException();
}
async Task Success(SemaphoreSlim slots)
{
    stage="next";
    int calls=0;
    var value=await Invoke(slots,_=>{calls++;return Task.FromResult(73);},CancellationToken.None);
    Require(calls==1 && value==73 && slots.CurrentCount==1);
}
try
{
    using var gate=new SemaphoreSlim(1,1);
    using var owner=new CancellationTokenSource();
    var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var finish=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
    stage="acquire";
    int activeCalls=0;
    bool forwarded=false;
    var active=Invoke(gate,ct=>{
        activeCalls++;
        forwarded=ct==owner.Token;
        entered.TrySetResult();
        return finish.Task.WaitAsync(ct);
    },owner.Token);
    await entered.Task.WaitAsync(timeout);
    Require(gate.CurrentCount==0);
    stage="token";
    Require(forwarded && !active.IsCompleted);
    using var queued=new CancellationTokenSource();
    stage="queued";
    int queuedCalls=0;
    // Run synchronously to the first await: the owner still holds the only permit.
    var waiting=run(gate,_=>{queuedCalls++;return Task.FromResult(5);},queued.Token);
    queued.Cancel();
    await Cancelled(waiting.WaitAsync(timeout),queued.Token);
    Require(queuedCalls==0 && gate.CurrentCount==0);
    stage="running";
    owner.Cancel();
    await Cancelled(active,owner.Token);
    Require(activeCalls==1 && gate.CurrentCount==1 && !finish.Task.IsCompleted);
    await Success(gate);
    if(args[1]=="grade")
    {
        stage="early";
        using var early=new CancellationTokenSource();
        early.Cancel();
        int calls=0;
        await Cancelled(Invoke(gate,_=>{calls++;return Task.FromResult(0);},early.Token),early.Token);
        Require(calls==0 && gate.CurrentCount==1);
        foreach(var sync in new[]{true,false})
        {
            stage="error";
            var failure=new InvalidOperationException("synthetic");
            bool caught=false;
            try {await Invoke(gate,_=>sync?throw failure:Task.FromException<int>(failure),CancellationToken.None);}
            catch(InvalidOperationException ex) when (ReferenceEquals(ex,failure)){caught=true;}
            Require(caught && gate.CurrentCount==1);
        }
        stage="permit";
        using var pair=new SemaphoreSlim(2,2);
        var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first=Invoke(pair,_=>{ready.TrySetResult();return release.Task;},CancellationToken.None);
        await ready.Task.WaitAsync(timeout);
        Require(pair.CurrentCount==1);
        Require(await Invoke(pair,_=>Task.FromResult(29),CancellationToken.None)==29 && pair.CurrentCount==1);
        release.SetResult(11);
        Require(await first==11 && pair.CurrentCount==2);
    }
    output.WriteLine("ok");
}
catch(Exception){output.WriteLine(stage);}
