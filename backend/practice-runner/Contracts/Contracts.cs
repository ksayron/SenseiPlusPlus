using System.Collections.Concurrent;
public interface IProcessor { void Run(); }
public sealed class WorkUnit : IDisposable
{
    public static ConcurrentBag<WorkUnit> Created { get; } = new();
    public static bool ThrowNext;
    public Guid Id { get; } = Guid.NewGuid();
    public int Calls { get; private set; }
    public bool Disposed { get; private set; }
    public WorkUnit() => Created.Add(this);
    public void Execute()
    {
        if (Disposed) throw new ObjectDisposedException(nameof(WorkUnit));
        Calls++;
        if (ThrowNext) { ThrowNext = false; throw new InvalidOperationException("work_failure"); }
    }
    public void Dispose() => Disposed = true;
}
