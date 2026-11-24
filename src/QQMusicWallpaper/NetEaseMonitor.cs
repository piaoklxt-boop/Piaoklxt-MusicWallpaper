using System;
using System.Diagnostics;
using System.Threading;

namespace QQMusicWallpaper;

// One worker serves capture, theme and input. WinForms and the mouse hook read
// the last snapshot while the worker talks to the accessibility provider.
internal sealed class NetEaseMonitor
{
    private readonly object gate = new object();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Func<IntPtr, NetEasePage> read;
    private readonly Func<IntPtr, NetEaseControl, Func<bool>, bool> invoke;
    internal event Action PageChanged;
    private IntPtr source;
    private int generation;
    private bool busy, opened, allowOpen, pendingLyricScroll;
    private long next, completed, nextHint;
    private NetEasePage page;

    internal NetEaseMonitor() : this(NetEaseAccessibility.Read, NetEaseAccessibility.Invoke) { }
    internal NetEaseMonitor(Func<IntPtr, NetEasePage> read, Func<IntPtr, NetEaseControl, Func<bool>, bool> invoke)
    { this.read = read; this.invoke = invoke; }

    internal void Reset()
    {
        lock (gate)
        {
            pendingLyricScroll = false;
            source = IntPtr.Zero; generation++; page = null; opened = false; allowOpen = false; next = nextHint = 0;
        }
    }

    internal NetEasePage Latest(IntPtr window)
    {
        lock (gate)
            return source != IntPtr.Zero && source == window && clock.ElapsedMilliseconds - completed < 3000 ? page : null;
    }

    internal NetEasePage Current { get { lock (gate) return Latest(source); } }

    internal void Request(IntPtr window, bool autoOpen)
    {
        lock (gate)
        {
            if (source != window) { Reset(); source = window; }
            allowOpen = autoOpen;
            if (window != IntPtr.Zero && clock.ElapsedMilliseconds >= next) StartScan(window, 0);
        }
    }

    // A pointer entering the parked player may reveal its toolbar. Coalesce
    // these hints off the mouse hook and allow the browser to update its tree.
    internal void StructureHint(IntPtr window)
    {
        lock (gate)
        {
            long now = clock.ElapsedMilliseconds;
            if (source != window || source == IntPtr.Zero || busy || now < nextHint) return;
            nextHint = now + 450;
            StartScan(window, 45);
        }
    }

    internal void LyricScrollHint(IntPtr window)
    {
        lock (gate)
        {
            if (source == IntPtr.Zero || window != source) return;
            if (busy) pendingLyricScroll = true;
            else StartScan(window, 180);
        }
    }

    internal void ToolbarHint(IntPtr window)
    {
        lock (gate)
        {
            long now = clock.ElapsedMilliseconds;
            if (source != window || source == IntPtr.Zero || busy || now < nextHint ||
                page == null || !page.IsLyrics || page.Controls.ContainsKey(NetEaseControl.Play)) return;
            nextHint = now + 600;
            StartScan(window, 70);
        }
    }

    // The 750 ms maintenance timer observes the idle deadline on its third tick.
    // Keep the three-second snapshot expiry and all input hints independent of it.
    internal static bool CanSlowRefresh(NetEasePage previous, NetEasePage current)
    {
        return QuietLyrics(previous) && QuietLyrics(current) &&
            previous.Window == current.Window && previous.Widget == current.Widget &&
            previous.ProcessId == current.ProcessId && previous.SourceBounds == current.SourceBounds;
    }

    private static bool QuietLyrics(NetEasePage snapshot)
    {
        return snapshot?.IsLyrics == true && !snapshot.Minimized && snapshot.Controls.Count == 1;
    }

    private void StartScan(IntPtr window, int delay)
    {
        if (busy) return;
        int epoch = generation;
        busy = true;
        long started = clock.ElapsedMilliseconds;
        next = started + 1450;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                if (delay != 0) Thread.Sleep(delay);
                lock (gate) { if (generation != epoch) return; }
                NetEasePage result = read(window);
                bool expand, changed;
                lock (gate)
                {
                    if (epoch != generation) return;
                    // A resize can invalidate a whole scan. Keep the previous
                    // verified result only until its existing deadline.
                    if (result == null) return;
                    changed = (page?.IsLyrics == true) != result.IsLyrics;
                    completed = clock.ElapsedMilliseconds;
                    if (delay == 0 && completed - started < 350 && CanSlowRefresh(page, result))
                        next = started + 2100;
                    page = result;
                    if (result.HasSongPage) opened = true;
                    expand = !opened && allowOpen && result.Controls.ContainsKey(NetEaseControl.OpenLyrics) &&
                        result.Controls.ContainsKey(NetEaseControl.Play);
                    if (expand) opened = true;
                }
                if (changed) PageChanged?.Invoke();
                if (expand)
                {
                    bool delivered = invoke(window, NetEaseControl.OpenLyrics, () => {
                        lock (gate) return epoch == generation && allowOpen;
                    });
                    lock (gate)
                    {
                        if (epoch == generation && !delivered) { opened = false; next = clock.ElapsedMilliseconds + 2500; }
                    }
                }
            }
            catch (Exception) { /* Inaccessible or disappearing pages expire at their original deadline. */ }
            finally
            {
                lock (gate)
                {
                    busy = false;
                    if (pendingLyricScroll)
                    {
                        pendingLyricScroll = false;
                        StartScan(source, 180);
                    }
                }
            }
        });
    }
}
