using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

// Narrow one-shot timer harness, not a general virtual clock. No elapsed
// sleeps or wall-clock assumptions: tests explicitly signal the framework timer.
internal sealed class ManualDeadlineClock(TimeSpan expectedDueTime) : TimeProvider
{
    internal sealed class OneShot(TimerCallback callback, object? state) : ITimer
    {
        private int disposed;
        private int fired;
        internal bool IsDisposed => Volatile.Read(ref disposed) != 0;

        internal void Fire()
        {
            if (!IsDisposed && Interlocked.Exchange(ref fired, 1) == 0)
                callback(state);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) =>
            throw new InvalidOperationException("Unexpected one-shot timer reconfiguration.");

        public void Dispose() => Interlocked.Exchange(ref disposed, 1);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private OneShot? timer;
    internal OneShot Timer => timer ?? throw new InvalidOperationException("No deadline timer created.");
    internal bool HasTimer => timer != null;

    public override ITimer CreateTimer(TimerCallback callback, object? state,
        TimeSpan dueTime, TimeSpan period)
    {
        Assert.AreEqual(expectedDueTime, dueTime);
        Assert.AreEqual(Timeout.InfiniteTimeSpan, period);
        Assert.IsNull(timer);
        return timer = new OneShot(callback, state);
    }
}
