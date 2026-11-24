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

    internal static bool Seek(NetEasePage live, double fraction, Func<bool> current)
    {
        if (live == null || !live.IsLyrics || live.Minimized || live.HasPopup || fraction < 0 || fraction > 1 || double.IsNaN(fraction) ||
            !live.Controls.TryGetValue(NetEaseControl.Progress, out Rectangle rect) || !current()) return false;
        var point = new Point(rect.Left + (int)Math.Round(fraction * (rect.Width - 1)), rect.Top + rect.Height / 2);
        if (!Post(live, point, live.SourceBounds, 0x0201, new IntPtr(1))) return false;
        return Post(live, point, live.SourceBounds, 0x0202, IntPtr.Zero);
    }
}
