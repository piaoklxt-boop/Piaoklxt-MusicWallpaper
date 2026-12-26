using System;
using System.Diagnostics;
using System.Threading;

namespace QQMusicWallpaper;

// One worker serves capture, theme and input. WinForms and the mouse hook read
// the last snapshot while the worker talks to the accessibility provider.
internal sealed class NetEaseMonitor
{
    private const int ScrollDelayMs = 180;
    private readonly object gate = new object();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Func<IntPtr, NetEasePage> read;
    private readonly Func<IntPtr, NetEaseControl, Func<bool>, bool> invoke;
    private readonly Func<NetEasePage, bool> verifyLyrics;
    private long lastLyricsCheck;
    internal event Action PageChanged;
    private IntPtr source, hiddenWindow;
    private uint sourcePid, hiddenPid;
    private int generation;
    private bool busy, opened, allowOpen, pendingToolbar;
    private int pendingInputDelay;
    private bool pendingStructure;
    private long next, completed, nextHint, nextToolbarHint;
    private NetEasePage page;
    private bool controlsUnavailable;

    internal NetEaseMonitor() : this(NetEaseAccessibility.Read, NetEaseAccessibility.Invoke, NetEaseAccessibility.VerifyLyrics) { }
    internal NetEaseMonitor(Func<IntPtr, NetEasePage> read, Func<IntPtr, NetEaseControl, Func<bool>, bool> invoke,
        Func<NetEasePage, bool> verifyLyrics = null)
    { this.read = read; this.invoke = invoke; this.verifyLyrics = verifyLyrics; }

    internal void Reset()
    {
        lock (gate)
        {
            pendingInputDelay = 0; pendingToolbar = false; pendingStructure = false;
            hiddenWindow = IntPtr.Zero; hiddenPid = sourcePid = 0;
            source = IntPtr.Zero; generation++; page = null; lastLyricsCheck = 0; opened = false; allowOpen = false; next = nextHint = nextToolbarHint = 0;
        }
    }

    // An explicit request to visit the original window takes precedence over
    // an automatic expansion that may still be waiting on the provider.
    internal void KeepOriginalPage(IntPtr window)
    {
        lock (gate)
        {
            Reset();
            source = window;
            Native.GetWindowThreadProcessId(window, out sourcePid);
            opened = true;
        }
    }

    internal NetEasePage Latest(IntPtr window)
    {
        lock (gate)
            return !controlsUnavailable && source != IntPtr.Zero && source == window && clock.ElapsedMilliseconds - completed < 3000 ? page : null;
    }

    // Capture can survive a slow provider. Input, theme sampling and initial attachment still use Latest.
    internal bool KeepExistingCapture(IntPtr window, out NetEasePage observed)
    {
        lock (gate)
        {
            observed = Latest(window);
            return source == window && window != IntPtr.Zero && page?.IsLyrics == true &&
                clock.ElapsedMilliseconds - lastLyricsCheck < 15000;
        }
    }

    internal NetEasePage Current { get { lock (gate) return Latest(source); } }

    internal void Request(IntPtr window, bool autoOpen)
    {
        lock (gate)
        {
            if (source != window) SwitchSource(window);
            allowOpen = autoOpen;
            if (window != IntPtr.Zero && clock.ElapsedMilliseconds >= next) StartScan(window, 0);
        }
    }

    private void SwitchSource(IntPtr window)
    {
        // A tray-hidden window disappears from visible-window discovery. Drop all
        // cached controls, but remember that this exact player already opened its song.
        IntPtr previous = source;
        uint previousPid = sourcePid;
        bool remember = window == IntPtr.Zero && opened && OwnsWindow(previous, previousPid);
        uint resumePid = window != IntPtr.Zero && window == hiddenWindow && OwnsWindow(window, hiddenPid) ? hiddenPid : 0;
        Reset();
        source = window;
        opened = resumePid != 0;
        sourcePid = resumePid;
        if (remember) { hiddenWindow = previous; hiddenPid = previousPid; }
    }

    private static bool OwnsWindow(IntPtr window, uint pid)
    {
        return pid != 0 && Native.GetWindowThreadProcessId(window, out uint owner) != 0 && owner == pid;
    }

    // A pointer entering the parked player may reveal its toolbar. Coalesce
    // these hints off the mouse hook and allow the browser to update its tree.
    internal void StructureHint(IntPtr window)
    {
        lock (gate)
        {
            long now = clock.ElapsedMilliseconds;
            if (source != window || source == IntPtr.Zero) return;
            if (busy) { pendingStructure = true; return; }
            if (now < nextHint) return;
            nextHint = now + 450;
            StartScan(window, 45);
        }
    }

    internal void LyricScrollHint(IntPtr window)
    {
        lock (gate)
        {
            if (source == IntPtr.Zero || window != source) return;
            RequestInputScan(window, ScrollDelayMs, false);
        }
    }

    internal void ToolbarHint(IntPtr window)
    {
        lock (gate)
        {
            long now = clock.ElapsedMilliseconds;
            if (source != window || source == IntPtr.Zero || now < nextToolbarHint || !WaitingForToolbar()) return;
            nextToolbarHint = now + 600;
            RequestInputScan(window, 70, true);
        }
    }

    private bool WaitingForToolbar() =>
        page?.IsLyrics == true && !page.Minimized && !page.Controls.ContainsKey(NetEaseControl.Play);

    // Called under the monitor lock. Preserve a single input refresh when an
    // earlier scan already owns the provider. Scrolling has the longer settle time.
    private void RequestInputScan(IntPtr window, int delay, bool toolbar)
    {
        if (!busy) { StartScan(window, delay, toolbar); return; }
        pendingInputDelay = Math.Max(pendingInputDelay, delay);
        pendingToolbar |= toolbar;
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

    private NetEasePage ReadPage(IntPtr window)
    {
        try { return read(window); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private static bool UnidentifiedPage(NetEasePage result)
    {
        return result != null && !result.IsLyrics && !result.Hidden && !result.Minimized &&
            !result.NeedsNativeStyleWindow && !result.Controls.ContainsKey(NetEaseControl.CommentsArea) &&
            (result.HasSongPage || !result.Controls.ContainsKey(NetEaseControl.OpenLyrics));
    }

    private void StartScan(IntPtr window, int delay, bool confirmToolbar = false)
    {
        if (busy) return;
        int epoch = generation;
        busy = true;
        long started = clock.ElapsedMilliseconds;
        next = started + 1450;
        AccessibilityWork.Current.Queue(_ =>
        {
            try
            {
                if (delay != 0) Thread.Sleep(delay);
                lock (gate)
                {
                    if (generation != epoch) return;
                    // The read covers events received before it starts. Events during it need one later snapshot.
                    pendingStructure = false;
                }
                NetEasePage result = ReadPage(window);
                bool confirmPage;
                lock (gate)
                {
                    if (epoch != generation) return;
                    confirmPage = page?.IsLyrics == true && UnidentifiedPage(result);
                    if (confirmPage) controlsUnavailable = true;
                }
                if (confirmPage)
                {
                    // Chromium can momentarily remove the lyric list while mounting the toolbar.
                    // Confirm an unidentifiable transition before tearing down capture.
                    Thread.Sleep(140);
                    lock (gate) { if (epoch != generation) return; }
                    result = ReadPage(window);
                }
                if (result == null || (confirmPage && UnidentifiedPage(result)))
                {
                    NetEasePage previous;
                    lock (gate)
                    {
                        if (generation != epoch) return;
                        previous = page;
                        controlsUnavailable = true;
                    }
                    if (previous?.IsLyrics == true && verifyLyrics != null && verifyLyrics(previous))
                    {
                        lock (gate) { if (generation == epoch && page == previous) lastLyricsCheck = clock.ElapsedMilliseconds; }
                        return;
                    }
                    // A failed subtree cannot establish navigation. Keep the original 15 s deadline.
                    if (result == null || result.MissedSubtree || result.HasSongPage) return;
                }
                bool expand, changed;
                lock (gate)
                {
                    if (epoch != generation) return;
                    // Only a complete read can publish new input bounds.
                    changed = (page?.IsLyrics == true) != result.IsLyrics;
                    completed = clock.ElapsedMilliseconds;
                    controlsUnavailable = false;
                    if (result.IsLyrics) lastLyricsCheck = completed;
                    if (delay == 0 && completed - started < 350 && CanSlowRefresh(page, result))
                        next = started + 2100;
                    page = result;
                    sourcePid = result.ProcessId;
                    if (result.HasSongPage) opened = true;
                    expand = !opened && allowOpen && !result.Hidden && result.Controls.ContainsKey(NetEaseControl.OpenLyrics) &&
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
                    int inputDelay = pendingInputDelay;
                    bool toolbar = pendingToolbar && WaitingForToolbar();
                    pendingInputDelay = 0;
                    pendingToolbar = false;
                    if (inputDelay == ScrollDelayMs || toolbar) StartScan(source, inputDelay, toolbar);
                    else if (epoch == generation && confirmToolbar && WaitingForToolbar())
                        // Chromium can expose the buttons after its first animation frame.
                        // One confirmation also covers the pointer coming to rest.
                        StartScan(source, 140);
                    else if (pendingStructure && source != IntPtr.Zero)
                    {
                        int settle = (int)Math.Max(100, Math.Min(450, nextHint - clock.ElapsedMilliseconds));
                        nextHint = clock.ElapsedMilliseconds + settle + 450;
                        StartScan(source, settle);
                    }
                }
            }
        });
    }
}
