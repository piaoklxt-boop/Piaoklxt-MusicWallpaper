using System;
using System.Drawing;

namespace QQMusicWallpaper;

internal static class NetEaseInput
{
    internal static bool Post(NetEasePage page, Point desktop, Rectangle work, uint message, IntPtr key)
    {
        if (page == null || !page.IsLyrics || page.Minimized || work.Width <= 0 || work.Height <= 0 || !Native.IsWindow(page.Widget) ||
            Native.GetAncestor(page.Widget, 2u) != page.Window) return false;
        Native.GetWindowThreadProcessId(page.Window, out uint pid);
        if (pid == 0 || pid != page.ProcessId) return false;
        var point = new Native.POINT {
            X = page.SourceBounds.Left + (int)((long)(desktop.X - work.Left) * page.SourceBounds.Width / work.Width),
            Y = page.SourceBounds.Top + (int)((long)(desktop.Y - work.Top) * page.SourceBounds.Height / work.Height)
        };
        if (message != 0x020A && !Native.ScreenToClient(page.Widget, ref point)) return false;
        return Native.PostMessage(page.Widget, message, key, new IntPtr((point.X & 0xffff) | ((point.Y & 0xffff) << 16)));
    }

    internal static bool DoubleClickRow(NetEasePage page, Point point, Rectangle work, Func<bool> current)
    {
        // Chromium counts complete, timed click pairs on the row body.
        // Once a down is posted its up must still be delivered on cancellation.
        if (!current() || !Post(page, point, work, 0x0200, IntPtr.Zero)) return false;
        for (int i = 0; i < 2; i++)
        {
            System.Threading.Thread.Sleep(40);
            if (!current() || !Post(page, point, work, 0x0201, new IntPtr(1))) return false;
            System.Threading.Thread.Sleep(40);
            if (!Post(page, point, work, 0x0202, IntPtr.Zero)) return false;
        }
        return true;
    }

    internal static bool CommitDrag(NetEasePage start, Rectangle timeline, Rectangle work, int pointerX,
        Func<IntPtr, NetEasePage> read, Func<NetEasePage, bool> current,
        Func<uint, double, Func<bool>, DirectActionResult> mediaSeek = null)
    {
        if (start == null || !current(start) || timeline.Width <= 1 || start.Project(NetEaseControl.Progress, work) != timeline) return false;
        if (!start.Controls.TryGetValue(NetEaseControl.Progress, out var rail) || rail.Width < 2) return false;
        double fraction = (double)Math.Max(0, Math.Min(timeline.Width - 1, pointerX - timeline.Left)) / (timeline.Width - 1);
        if (mediaSeek != null)
        {
            var result = mediaSeek(start.ProcessId, fraction, () =>
            {
                if (!current(start)) return false;
                var latest = read(start.Window);
                return latest != null && latest.IsLyrics && latest.MatchesSeekWindow(start) && latest.SameTrack(start) && current(latest) &&
                    (!latest.Controls.TryGetValue(NetEaseControl.Progress, out var visible) || SameRail(visible, rail));
            });
            if (result != DirectActionResult.Unsupported) return result == DirectActionResult.Delivered;
        }
        bool revealed = false;
        var wait = System.Diagnostics.Stopwatch.StartNew();
        for (int attempt = 0; attempt < 5 && wait.ElapsedMilliseconds < 1200; attempt++)
        {
            if (attempt != 0) System.Threading.Thread.Sleep(110);
            if (!current(start)) return false;
            var live = read(start.Window);
            if (live == null) continue;
            if (!live.MatchesSeekWindow(start)) return false;
            if (!live.IsLyrics)
            {
                // Chromium can briefly expose neither the lyrics nor the mini bar during
                // the toolbar animation. Poll again without sending input to that view.
                if (live.Controls.ContainsKey(NetEaseControl.CommentsArea) ||
                    (!live.HasSongPage && live.Controls.ContainsKey(NetEaseControl.OpenLyrics))) return false;
                continue;
            }
            if (!current(live) || live.AmbiguousTrack || start.AmbiguousTrack) return false;
            if (start.Track != null && live.Track == null) continue;
            if (!live.SameTrack(start)) return false;
            if (live.Controls.TryGetValue(NetEaseControl.Progress, out var confirmed))
            {
                // Hover can expand a 3 px rail to 8 px around the same center.
                if (!SameRail(confirmed, rail)) return false;
                return Seek(live, fraction, () => current(live));
            }
            if (revealed) continue;
            // Use distinct points in source pixels, including on scaled displays.
            int x = rail.Left + (int)Math.Round(fraction * (rail.Width - 1));
            int adjacent = x < rail.Left + rail.Width / 2 ? Math.Min(x + 16, rail.Right - 1) : Math.Max(x - 16, rail.Left);
            int y = rail.Top + rail.Height / 2;
            if (!Post(live, new Point(adjacent, y), live.SourceBounds, 0x0200, IntPtr.Zero)) return false;
            System.Threading.Thread.Sleep(45);
            if (!current(live) || !Post(live, new Point(x, y), live.SourceBounds, 0x0200, IntPtr.Zero)) return false;
            revealed = true;
        }
        return false;
    }

    private static bool SameRail(Rectangle live, Rectangle start)
    {
        return live.Left == start.Left && live.Width == start.Width &&
            live.Top + live.Height / 2 == start.Top + start.Height / 2;
    }

    internal static bool Seek(NetEasePage live, double fraction, Func<bool> current)
    {
        if (live == null || !live.IsLyrics || live.Minimized || live.HasPopup || fraction < 0 || fraction > 1 || double.IsNaN(fraction) ||
            !live.Controls.TryGetValue(NetEaseControl.Progress, out Rectangle rect) || !current()) return false;
        var point = new Point(rect.Left + (int)Math.Round(fraction * (rect.Width - 1)), rect.Top + rect.Height / 2);
        if (!Post(live, point, live.SourceBounds, 0x0200, IntPtr.Zero) || !current() ||
            !Post(live, point, live.SourceBounds, 0x0201, new IntPtr(1))) return false;
        return Post(live, point, live.SourceBounds, 0x0202, IntPtr.Zero);
    }
}
