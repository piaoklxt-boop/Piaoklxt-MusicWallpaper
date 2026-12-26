using System.Diagnostics;
using System.Threading;

namespace QQMusicWallpaper;

// The CLR may abort ThreadPool workers on return from Main, including one
// still inside an out-of-process MSAA provider. Track the actual callback
// lifetime independently of snapshot validity. Only process shutdown waits.
internal sealed class AccessibilityWork
{
    internal static readonly AccessibilityWork Current = new AccessibilityWork();
    private readonly object gate = new object();
    private int active;
    private bool closed;

    internal void Queue(WaitCallback callback)
    {
        ThreadPool.QueueUserWorkItem(state =>
        {
            lock (gate)
            {
                if (closed) return;
                active++;
            }
            try { callback(state); }
            finally
            {
                lock (gate)
                {
                    if (--active == 0) Monitor.PulseAll(gate);
                }
            }
        });
    }

    internal bool Shutdown(int timeoutMs)
    {
        var clock = Stopwatch.StartNew();
        lock (gate)
        {
            closed = true;
            while (active > 0)
            {
                int remaining = timeoutMs - (int)clock.ElapsedMilliseconds;
                if (remaining <= 0) return false;
                Monitor.Wait(gate, remaining);
            }
            return true;
        }
    }
}
