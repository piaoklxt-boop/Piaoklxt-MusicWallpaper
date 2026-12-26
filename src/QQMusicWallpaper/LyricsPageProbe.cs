using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace QQMusicWallpaper;

// The UI thread only reads the last confirmed page. Slow/stale scans expire
// and a window change invalidates a pending result, including A -> B -> A.
internal sealed class LyricsPageProbe
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly object gate = new object();
    private readonly Func<IntPtr, bool> read;
    private IntPtr source;
    private int generation;
    private bool busy, lyrics;
    private long next, expires;

    private readonly QQMusicAccessibility.LyricsMarkers markers = new QQMusicAccessibility.LyricsMarkers();
    internal LyricsPageProbe() { read = ReadPage; }
    internal LyricsPageProbe(Func<IntPtr, bool> read) { this.read = read; }

    private bool ReadPage(IntPtr window)
    {
        using var dpi = new SurfaceDpiScope();
        uint pid;
        Native.GetWindowThreadProcessId(window, out pid);
        if (!ProcessIdentity.Matches(pid, "QQMusic") || Native.IsIconic(window) ||
            !Native.GetWindowRect(window, out var bounds)) return false;
        bool confirmed = markers.CheckWindow(window, Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
        Native.GetWindowThreadProcessId(window, out uint after);
        return confirmed && pid == after && !Native.IsIconic(window) &&
            Native.GetWindowRect(window, out var end) && end.Left == bounds.Left && end.Top == bounds.Top &&
            end.Right == bounds.Right && end.Bottom == bounds.Bottom;
    }

    internal bool Check(IntPtr window)
    {
        lock (gate)
        {
            if (source != window)
            {
                source = window;
                generation++;
                lyrics = false;
                next = 0;
            }
            if (window == IntPtr.Zero) return false;
            long now = clock.ElapsedMilliseconds;
            if (!busy && now >= next)
            {
                busy = true;
                next = now + 1000;
                int epoch = generation;
                AccessibilityWork.Current.Queue(_ =>
                {
                    bool result = false;
                    try { result = read(window); }
                    catch (Exception) { /* A closed or inaccessible player has no confirmed page. */ }
                    finally
                    {
                        lock (gate)
                        {
                            if (epoch == generation) { lyrics = result; expires = now + 2200; }
                            busy = false;
                        }
                    }
                });
            }
            return lyrics && now < expires;
        }
    }
}
