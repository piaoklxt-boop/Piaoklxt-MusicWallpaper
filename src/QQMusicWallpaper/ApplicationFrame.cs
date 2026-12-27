using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace QQMusicWallpaper;

// Decoration only. No child windows, document APIs, DWM text or client-area changes.
internal sealed class ApplicationFrame : IDisposable
{
    private const int Border = 34, Caption = 35, Default = -1;
    private const string Marker = "Piaoklxt.MusicWallpaper.Frame.v1";
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int id, out int value, int bytes);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int id, ref int value, int bytes);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr window, string name, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr RemoveProp(IntPtr window, string name);

    private static int nextId;
    private readonly IntPtr marker = new IntPtr(System.Threading.Interlocked.Increment(ref nextId));
    private readonly IntPtr hwnd;
    private readonly uint process;
    internal readonly SurfaceKind Kind;
    private readonly int previousCaption, previousBorder;
    private readonly bool dark;
    private bool marked, refusedCaption, refusedBorder;
    internal int CaptionColor { get; private set; } = Default;
    internal int BorderColor { get; private set; } = Default;
    internal bool Applied { get { return CaptionColor != Default || BorderColor != Default; } }

    internal ApplicationFrame(IntPtr window, SurfaceKind kind)
    {
        hwnd = window;
        Kind = kind;
        Native.GetWindowThreadProcessId(hwnd, out process);
        previousCaption = Read(Caption, Default);
        previousBorder = Read(Border, Default);
        dark = Read(20, 0) != 0;
        // A window property disappears on destruction, even if the HWND is
        // recycled by another window in the same process between ticks.
        marked = SetProp(hwnd, Marker, marker);
    }

    private int Read(int id, int fallback)
    {
        int value;
        return DwmGetWindowAttribute(hwnd, id, out value, 4) == 0 ? value : fallback;
    }

    internal bool Current
    {
        get
        {
            uint pid;
            return marked && Native.GetWindowThreadProcessId(hwnd, out pid) != 0 &&
                pid == process && GetProp(hwnd, Marker) == marker;
        }
    }

    internal static int Strength(SurfaceKind kind, ThemePreferences theme)
    {
        if (kind == SurfaceKind.Application) return theme.GeneralApps ? theme.GeneralTint : 0;
        if (!theme.OfficeInterface) return 0;
        if ((kind == SurfaceKind.Word && theme.Word) || (kind == SurfaceKind.Excel && theme.Excel) ||
            (kind == SurfaceKind.PowerPoint && theme.PowerPoint)) return theme.OfficeTint;
        return 0;
    }

    internal static int Blend(Color color, int percent, bool dark)
    {
        int baseChannel = dark ? 32 : 248;
        int t = Math.Max(0, Math.Min(45, percent));
        int Mix(int channel) => (baseChannel * (100 - t) + channel * t + 50) / 100;
        return Mix(color.R) | Mix(color.G) << 8 | Mix(color.B) << 16;
    }

    internal void Apply(Color caption, Color border, int strength)
    {
        if (strength <= 0 || !Current) return;
        int top = Blend(caption, strength, dark);
        int edge = Blend(border, strength, dark);
        if (!refusedCaption && top != CaptionColor)
        {
            refusedCaption = DwmSetWindowAttribute(hwnd, Caption, ref top, 4) != 0;
            if (!refusedCaption) CaptionColor = top;
        }
        if (!refusedBorder && edge != BorderColor)
        {
            refusedBorder = DwmSetWindowAttribute(hwnd, Border, ref edge, 4) != 0;
            if (!refusedBorder) BorderColor = edge;
        }
    }

    private void Restore(int attribute, int applied, int previous)
    {
        // Preserve an application's newer color when readback is available.
        if (applied != Default && Read(attribute, applied) == applied)
            DwmSetWindowAttribute(hwnd, attribute, ref previous, 4);
    }

    public void Dispose()
    {
        if (!Current) return;
        Restore(Caption, CaptionColor, previousCaption);
        Restore(Border, BorderColor, previousBorder);
        RemoveProp(hwnd, Marker);
        marked = false;
    }
}
