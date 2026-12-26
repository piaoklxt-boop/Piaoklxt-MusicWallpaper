using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QQMusicWallpaper;

// HWNDs and their paint procedures belong to the appearance worker. Creating
// them as children of this Explorer client gives DWM the movement relationship.
internal sealed class ExplorerMovingTint : IDisposable
{
    private readonly Part header, sidebar;
    private readonly TintSurface owner;
    internal ExplorerMovingTint(TintSurface owner)
    {
        this.owner = owner;
        header = new Part("MusicWallpaper moving header", owner);
        sidebar = new Part("MusicWallpaper moving sidebar", owner);
    }
    private Size size;
    private Rectangle headerBounds, treeBounds;
    private bool failed;
    private bool settle;
    private double recheck;
    [DllImport("user32")] private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
    [DllImport("user32")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    private static bool HeaderEnabled(ExplorerAppearanceSettings settings) =>
        settings.HeaderStyle != ExplorerHeaderStyle.Neutral &&
        (settings.HeaderStyle == ExplorerHeaderStyle.Acrylic || settings.HeaderTint > 0);
    internal bool NeedsHeaderFallback(ExplorerAppearanceSettings settings) => HeaderEnabled(settings) && header.Handle == IntPtr.Zero;
    internal bool NeedsSidebarFallback(ExplorerAppearanceSettings settings) => settings.SidebarAcrylic && sidebar.Handle == IntPtr.Zero;

    internal void Draw(IntPtr root, ExplorerAppearanceSettings settings, Bitmap field, Color color, double seconds, bool moving)
    {
        if (failed) return;
        owner.Field = field;
        IntPtr previous = SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(root));
        if (previous == IntPtr.Zero) return;
        try
        {
            Native.RECT client;
            if (!Native.GetClientRect(root, out client)) { Dispose(); return; }
            var currentSize = new Size(client.Right, client.Bottom);
            if (currentSize.IsEmpty) { Dispose(); return; }
            bool resized = currentSize != size;
            // Explorer can change navigation width or tabs while the client size stays fixed.
            if (resized || (seconds >= recheck && (settle || !moving)))
            {
                size = currentSize;
                FindRegions(root, size, out headerBounds, out treeBounds);
                settle = resized || (headerBounds.IsEmpty && treeBounds.IsEmpty);
                recheck = seconds + (settle ? 0.35 : 1.0);
            }
            header.Draw(root, HeaderEnabled(settings) ? headerBounds : Rectangle.Empty, size, field, color);
            sidebar.Draw(root, settings.SidebarAcrylic ? treeBounds : Rectangle.Empty, size, field, color);
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            Dispose(); failed = true;
            RuntimeLog.Write("Explorer moving tint unavailable: " + error.NativeErrorCode);
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    private static void FindRegions(IntPtr root, Size size, out Rectangle header, out Rectangle sidebar)
    {
        Rectangle client = new Rectangle(Point.Empty, size), tree = Rectangle.Empty;
        int top = size.Height;
        Native.EnumChildWindows(root, (child, unused) =>
        {
            if (!Native.IsWindowVisible(child)) return true;
            string name = SurfaceWindows.ClassName(child);
            if (name != "SHELLDLL_DefView" && name != "SysTreeView32") return true;
            Native.RECT r;
            if (!Native.GetWindowRect(child, out r)) return true;
            var pt = new Native.POINT { X = r.Left, Y = r.Top };
            if (!Native.ScreenToClient(root, ref pt)) return true;
            var area = Rectangle.Intersect(client, new Rectangle(pt.X, pt.Y, r.Right-r.Left, r.Bottom-r.Top));
            if (area.Width <= 0 || area.Height <= 0) return true;
            top = Math.Min(top, area.Top);
            if (name == "SysTreeView32" && (long)area.Width * area.Height > (long)tree.Width * tree.Height) tree = area;
            return true;
        }, IntPtr.Zero);
        sidebar = tree;
        header = top < size.Height ? new Rectangle(0, 0, size.Width, top) : Rectangle.Empty;
    }

    public void Dispose() { header.Dispose(); sidebar.Dispose(); size = Size.Empty; failed = false; }

    private sealed class Part : NativeWindow, IDisposable
    {
        private readonly string title;
        private readonly TintSurface owner;
        private Bitmap field;
        private Color color;
        private Rectangle bounds;
        private Size ownerSize;
        internal Part(string title, TintSurface owner) { this.title = title; this.owner = owner; }

        [DllImport("user32", SetLastError=true)] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
        [DllImport("user32")] private static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);
        [StructLayout(LayoutKind.Sequential)]
        private unsafe struct PaintInfo
        {
            internal IntPtr dc;
            internal int erase;
            internal Native.RECT update;
            internal int restore, incremental;
            internal fixed byte reserved[32];
        }
        [DllImport("user32")] private static extern IntPtr BeginPaint(IntPtr hwnd, out PaintInfo paint);
        [DllImport("user32")] private static extern bool EndPaint(IntPtr hwnd, ref PaintInfo paint);

        internal void Draw(IntPtr root, Rectangle rect, Size size, Bitmap image, Color value)
        {
            if (rect.Width <= 0 || rect.Height <= 0) { Dispose(); return; }
            bool fresh = Handle == IntPtr.Zero;
            if (fresh)
            {
                CreateHandle(new CreateParams { Caption = title, Parent = root,
                    Style = 0x40000000, // WS_CHILD, initially hidden
                    ExStyle = 0x08080024 }); // NOACTIVATE | LAYERED | TRANSPARENT | NOPARENTNOTIFY
                if (!SetLayeredWindowAttributes(Handle, 0, SurfaceOpacity.ExplorerAlpha, 2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            bool geometry = fresh || rect != bounds;
            bool repaint = geometry || size != ownerSize || image != field || color != value;
            bounds = rect; ownerSize = size; field = image; color = value;
            if (geometry && !Native.SetWindowPos(Handle, IntPtr.Zero, rect.X, rect.Y, rect.Width, rect.Height, 0x50))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if (repaint) InvalidateRect(Handle, IntPtr.Zero, false);
        }

        private void Paint(Graphics g)
        {
            // Refresh replaces shared Field on all surfaces before disposing the previous frame.
            Bitmap field = owner.Field;
            if (field == null) { g.Clear(color.IsEmpty ? Color.Gray : color); return; }
            if (ownerSize.Width <= 0 || ownerSize.Height <= 0) return;
            float sx = (float)field.Width / ownerSize.Width, sy = (float)field.Height / ownerSize.Height;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(field, new Rectangle(0,0,bounds.Width,bounds.Height),
                new RectangleF(bounds.X*sx,bounds.Y*sy,bounds.Width*sx,bounds.Height*sy), GraphicsUnit.Pixel);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x84: m.Result = new IntPtr(-1); return; // HTTRANSPARENT
                case 0x21: m.Result = new IntPtr(3); return;  // MA_NOACTIVATE
                case 0x14: m.Result = new IntPtr(1); return;
                case 0x318: // WM_PRINTCLIENT
                    if (m.WParam != IntPtr.Zero) using (var g = Graphics.FromHdc(m.WParam)) Paint(g);
                    return;
                case 0xF:
                    var dc = BeginPaint(m.HWnd, out var paint);
                    try { if (dc != IntPtr.Zero) using (var g = Graphics.FromHdc(dc)) Paint(g); }
                    finally { EndPaint(m.HWnd, ref paint); }
                    return;
            }
            base.WndProc(ref m);
        }
        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); field = null; }
    }
}
