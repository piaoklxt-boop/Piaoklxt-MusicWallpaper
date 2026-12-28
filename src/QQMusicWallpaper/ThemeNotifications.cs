using System;
using System.Threading;

namespace QQMusicWallpaper;

internal enum ThemeChange { None, Accent, Appearance, Restore }

internal sealed class ThemeNotifications
{
    private readonly Action<ThemeChange> deliver;
    private readonly object gate = new object();
    private bool running;
    private ThemeChange pending;
    internal ThemeNotifications(Action deliver) : this(_ => deliver()) { }
    internal ThemeNotifications(Action<ThemeChange> deliver) { this.deliver = deliver; }
    internal void Request(ThemeChange change = ThemeChange.Restore)
    {
        lock (gate)
        {
            // Coalescing must not downgrade a pending brightness change or restore.
            if (change > pending) pending = change;
            if (running) return;
            running = true;
        }
        ThreadPool.QueueUserWorkItem(_ => Drain());
    }
    private void Drain()
    {
        while (true)
        {
            ThemeChange next;
            lock (gate)
            {
                if (pending == ThemeChange.None) { running = false; return; }
                next = pending;
                pending = ThemeChange.None;
            }
            try { deliver(next); }
            catch (Exception error) { RuntimeLog.Write("Theme notification failed: " + error.GetType().Name); }
        }
    }
}
