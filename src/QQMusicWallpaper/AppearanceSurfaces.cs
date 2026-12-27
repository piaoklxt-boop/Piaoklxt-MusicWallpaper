using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace QQMusicWallpaper;

internal sealed class SurfaceAppearanceState
{
    internal readonly ThemePreferences Theme;
    internal readonly ExplorerAppearanceSettings Explorer;
    internal readonly Color Accent;
    internal readonly bool Active;
    internal readonly bool QQWindowActive;
    internal readonly WallpaperPlayer Player;
    internal readonly NetEaseMonitor NetEase;
    internal readonly bool? PlayerLight;
    internal SurfaceAppearanceState(ThemePreferences theme, ExplorerAppearanceSettings explorer, Color accent, bool active, bool qqWindowActive = false, WallpaperPlayer player = WallpaperPlayer.QQMusic, NetEaseMonitor netEase = null, bool? playerLight = null)
    {
        Player = player; NetEase = netEase; PlayerLight = playerLight;
        Theme = theme.Copy(); Explorer = explorer.Copy(); Accent = accent; Active = active && theme.Enabled;
        QQWindowActive = (active || qqWindowActive) && theme.Enabled && theme.QQMusic && theme.QQMusicTint > 0;
    }
}

// Runs on the theme worker's UI thread, never the desktop input hook thread.
// Only player windows use a foreground layer. Shell and app frames have separate owners.
internal sealed class AppearanceSurfaces : IDisposable
{
    private readonly System.Windows.Forms.Timer timer;
    private readonly Dictionary<IntPtr, TintSurface> surfaces = new Dictionary<IntPtr, TintSurface>();
    internal readonly Dictionary<IntPtr, ApplicationFrame> Frames = new Dictionary<IntPtr, ApplicationFrame>();
    private double nextFrameUpdate;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private volatile SurfaceAppearanceState state;
    private SurfaceAppearanceState previous;
    private double nextDiscovery;
    private readonly LyricsPageProbe lyricsPage;
    private DateTime nextErrorLog;
    private Bitmap field;
    private Color fieldStart, fieldEnd;
    private ThemeTone fieldTone;
    private readonly Func<IntPtr, SurfaceAppearanceState, SurfaceKind> identify;
    private readonly SurfaceMotionEvents motion;
    private readonly RendererTintChannel tint;

    internal readonly ShellBackground Background;
    internal AppearanceSurfaces() : this(SurfaceWindows.Identify, background: new ShellBackground(ShellBackground.Name)) { }

    internal AppearanceSurfaces(Func<IntPtr, SurfaceAppearanceState, SurfaceKind> identify, RendererTintChannel tint = null, LyricsPageProbe lyricsPage = null, ShellBackground background = null)
    {
        this.identify = identify;
        Background = background ?? new ShellBackground();
        this.lyricsPage = lyricsPage ?? new LyricsPageProbe();
        this.tint = tint ?? RendererAppearance.Tint;
        motion = new SurfaceMotionEvents(OnMotion);
        timer = new System.Windows.Forms.Timer { Interval = 66 };
        timer.Tick += delegate
        {
            try { Tick(); }
            catch (Exception error)
            {
                Clear();
                if (DateTime.UtcNow >= nextErrorLog)
                {
                    RuntimeLog.Write("Appearance surface refresh failed: " + error.GetType().Name);
                    nextErrorLog = DateTime.UtcNow.AddMinutes(1);
                }
            }
        };
        timer.Start();
    }

    internal void Configure(SurfaceAppearanceState value) { state = value; }

    internal void Tick()
    {
        // UIA and DWM return physical pixels. Scope DPI awareness to appearance
        // work so legacy QQ Music input/sampling coordinates are unaffected.
        using (new SurfaceDpiScope()) Refresh();
    }

    private void Refresh()
    {
        var current = state;
        // Independent of shell tint, lyrics visibility, and the color-source override.
        if (current != null && current.Explorer.ExtendBottom)
            tint.ApplyEdge(RendererAppearance.EdgeRgb(current.Player, current.PlayerLight,
                current.Theme.Enabled ? current.Theme.Tone : ThemeTone.Original, PlaybackAccent.NetEase.LastSampledColor));
        if (current == null || (!current.Active && !current.QQWindowActive))
        { Clear(); return; }
        bool generalColorAvailable = !current.Accent.IsEmpty ||
            (!ThemePaletteColors.UsesPlaybackColor(current.Theme.Palette) && ThemePaletteColors.IsFlowing(current.Theme.Palette));
        if (!generalColorAvailable) { Clear(); return; }
        if (current != previous) { nextFrameUpdate = nextDiscovery = 0; previous = current; }
        double seconds = clock.Elapsed.TotalSeconds;
        if (seconds >= nextDiscovery)
        {
            nextDiscovery = seconds + 1;
            Discover(current);
        }
        var remove = new List<IntPtr>();
        bool flowing = ThemePaletteColors.IsFlowing(current.Theme.Palette);
        IntPtr lyricsWindow = IntPtr.Zero;
        int qqSources = 0;
        foreach (var pair in surfaces)
        {
            if (pair.Value.Kind != SurfaceKind.QQMusic) continue;
            qqSources++;
            lyricsWindow = pair.Key;
        }
        bool scopeLyrics = current.Theme.LyricsOnly || current.Player == WallpaperPlayer.NetEase;
        bool checkPage = current.QQWindowActive && scopeLyrics && qqSources == 1;
        bool lyricsVisible = current.Player == WallpaperPlayer.NetEase
            ? checkPage && current.NetEase?.Latest(lyricsWindow)?.IsLyrics == true
            : lyricsPage.Check(checkPage ? lyricsWindow : IntPtr.Zero);
        bool qqEnabled = current.QQWindowActive && (!scopeLyrics || lyricsVisible);
        bool needsField = qqEnabled || Frames.Count != 0 || ShellBackground.Targets(current) != 0;
        if (flowing && needsField)
        {
            Color end = current.Theme.Palette == ThemePalette.MonochromeGradient &&
                current.Theme.ColorPlayer(current.Player) == WallpaperPlayer.NetEase ?
                PlaybackAccent.NetEase.GradientEnd(current.Accent) : Color.Empty;
            if (field == null || end.IsEmpty || fieldStart != current.Accent || fieldEnd != end || fieldTone != current.Theme.Tone)
            {
                var old = field;
                field = ThemePaletteColors.CreateField(current.Theme.Palette, seconds, current.Accent, current.Theme.Tone, end);
                fieldStart = current.Accent; fieldEnd = end; fieldTone = current.Theme.Tone;
                foreach (var surface in surfaces.Values) surface.Field = surface.Kind == SurfaceKind.QQMusic && !qqEnabled ? null : field;
                if (old != null) old.Dispose();
            }
        }
        Color accent = ThemePaletteColors.ApplyTone(current.Accent, current.Theme.Tone);
        Background.Publish(current, flowing ? field : null, accent);
        if (Frames.Count != 0 && seconds >= nextFrameUpdate)
        {
            nextFrameUpdate = seconds + .125;
            // DWM has two solid color slots. Sample the generated theme, never
            // the app's pixels. A moving window carries both colors with it.
            var top = flowing ? field.GetPixel(field.Width / 2, 0) : accent;
            var edge = flowing ? field.GetPixel(field.Width - 1, field.Height - 1) : accent;
            foreach (var pair in Frames)
            {
                if (!pair.Value.Current || !Native.IsWindowVisible(pair.Key) ||
                    Native.IsIconic(pair.Key) || SurfaceWindows.IsCloaked(pair.Key))
                { remove.Add(pair.Key); continue; }
                pair.Value.Apply(top, edge, ApplicationFrame.Strength(pair.Value.Kind, current.Theme));
            }
            foreach (var hwnd in remove) { Frames[hwnd].Dispose(); Frames.Remove(hwnd); }
            remove.Clear();
        }
        if (current.Active && qqEnabled && flowing) tint.ApplyField(field, current.Theme.QQMusicTint);
        else tint.Apply(QQMusicTint.Resolve(current.Theme, current.Accent, current.Active && qqEnabled));
        foreach (var pair in surfaces)
        {
            IntPtr hwnd = pair.Key;
            TintSurface surface = pair.Value;
            uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
            if (!Native.IsWindow(hwnd) || pid != surface.ProcessId) { remove.Add(hwnd); continue; }
            if (surface.Moving) { surface.Hide(); continue; }
            Rectangle bounds;
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) || SurfaceWindows.IsCloaked(hwnd) ||
                !SurfaceWindows.TryBounds(hwnd, out bounds) || bounds.Width < 2 || bounds.Height < 2 ||
                (long)bounds.Width * bounds.Height > 16000000)
            { surface.Hide(); continue; }
            // The parked source is already represented by the GPU renderer.
            if (!qqEnabled || !IntersectsDisplay(bounds)) { surface.Hide(); continue; }
            using (var region = new Region(new Rectangle(Point.Empty, bounds.Size)))
                surface.Present(bounds, region, current.Theme.QQMusicTint, flowing ? field : null, accent);
        }
        foreach (IntPtr hwnd in remove) { surfaces[hwnd].Dispose(); surfaces.Remove(hwnd); }
    }

    private void Discover(SurfaceAppearanceState current)
    {
        var wanted = new HashSet<IntPtr>();
        var native = new HashSet<IntPtr>();
        Native.EnumWindows((hwnd, unused) =>
        {
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return true;
            SurfaceKind kind = identify(hwnd, current);
            // Native brush targets never enter the foreground surface map.
            if (kind == SurfaceKind.None || kind == SurfaceKind.Explorer || kind == SurfaceKind.Taskbar) return true;
            if (kind != SurfaceKind.QQMusic)
            {
                if (!current.Active || ApplicationFrame.Strength(kind, current.Theme) <= 0 ||
                    SurfaceWindows.IsCloaked(hwnd) || SystemInformation.HighContrast) return true;
                native.Add(hwnd);
                ApplicationFrame old;
                if (Frames.TryGetValue(hwnd, out old))
                {
                    if (old.Current && old.Kind == kind) return true;
                    old.Dispose();
                }
                Frames[hwnd] = new ApplicationFrame(hwnd, kind);
                nextFrameUpdate = 0;
                return true;
            }
            wanted.Add(hwnd);
            if (!surfaces.ContainsKey(hwnd))
            {
                uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
                surfaces.Add(hwnd, new TintSurface(hwnd, pid, kind));
            }
            return true;
        }, IntPtr.Zero);
        var removed = new List<IntPtr>();
        foreach (var hwnd in Frames.Keys) if (!native.Contains(hwnd)) removed.Add(hwnd);
        foreach (var hwnd in removed) { Frames[hwnd].Dispose(); Frames.Remove(hwnd); }
        removed.Clear();
        foreach (var pair in surfaces) if (!wanted.Contains(pair.Key)) removed.Add(pair.Key);
        foreach (IntPtr hwnd in removed) { surfaces[hwnd].Dispose(); surfaces.Remove(hwnd); }
    }

    private void Clear()
    {
        Background.Clear();
        lyricsPage.Check(IntPtr.Zero);
        tint.Apply(0);
        foreach (var value in surfaces.Values) value.Dispose();
        surfaces.Clear();
        foreach (var frame in Frames.Values) frame.Dispose();
        Frames.Clear();
        if (field != null) { field.Dispose(); field = null; }
        nextDiscovery = 0;
    }

    internal static bool IntersectsDisplay(Rectangle bounds)
    {
        foreach (var screen in Screen.AllScreens) if (screen.Bounds.IntersectsWith(bounds)) return true;
        return false;
    }

    private void OnMotion(IntPtr hwnd, uint type)
    {
        TintSurface surface;
        if (!surfaces.TryGetValue(hwnd, out surface)) return;
        uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
        if (pid != surface.ProcessId) { surface.Hide(); return; }
        if (type == 0xA) { surface.Moving = true; surface.Hide(); }
        else if (type == 0xB) { surface.Moving = false; }
        else
        {
            Rectangle bounds;
            using (new SurfaceDpiScope())
                if (!SurfaceWindows.TryBounds(hwnd, out bounds) || bounds != surface.Bounds) surface.Hide();
        }
        // Never scan accessibility or paint in a native callback. The next
        // animation tick reconstructs masks from current owner geometry.
    }

    public void Dispose() { motion.Dispose(); timer.Dispose(); Clear(); Background.Dispose(); }
}

internal enum SurfaceKind { None, Word, Excel, PowerPoint, Explorer, Taskbar, Application, QQMusic }

internal sealed class SurfaceDpiScope : IDisposable
{
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    private readonly IntPtr previous;
    internal SurfaceDpiScope() { previous = SetThreadDpiAwarenessContext(new IntPtr(-4)); }
    public void Dispose() { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
}

internal static class SurfaceWindows
{
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Native.RECT value, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] private static extern int DwmGetInt(IntPtr window, int attribute, out int value, int size);
    [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr window, uint command);

    internal static string ClassName(IntPtr hwnd)
    { var name = new StringBuilder(128); Native.GetClassName(hwnd, name, name.Capacity); return name.ToString(); }

    internal static bool TryBounds(IntPtr hwnd, out Rectangle bounds)
    {
        Native.RECT rect;
        if (DwmGetWindowAttribute(hwnd, 9, out rect, 16) != 0 && !Native.GetWindowRect(hwnd, out rect))
        { bounds = Rectangle.Empty; return false; }
        bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return bounds.Width > 0 && bounds.Height > 0;
    }

    internal static bool IsCloaked(IntPtr hwnd)
    { int value; return DwmGetInt(hwnd, 14, out value, 4) == 0 && value != 0; }

    internal static SurfaceKind Identify(IntPtr hwnd, SurfaceAppearanceState state)
    {
        string name = ClassName(hwnd), process;
        SurfaceKind kind;
        if (name == "OrpheusBrowserHost" && PlayerWindows.IsNetEase(hwnd, 0))
            return state.Player == WallpaperPlayer.NetEase && state.QQWindowActive ? SurfaceKind.QQMusic : SurfaceKind.None;
        if (name == "TXGuiFoundation")
        {
            uint owner; Native.GetWindowThreadProcessId(hwnd, out owner);
            if (ProcessIdentity.Matches(owner, "QQMusic"))
            {
                return state.Player == WallpaperPlayer.QQMusic && IsQQMainWindow(hwnd) && state.QQWindowActive ? SurfaceKind.QQMusic : SurfaceKind.None;
            }
        }
        bool content = state.Theme.OfficeTint > 0 && state.Theme.OfficeInterface;
        if (name == "OpusApp" && content && state.Theme.Word) { kind = SurfaceKind.Word; process = "WINWORD"; }
        else if (name == "XLMAIN" && content && state.Theme.Excel) { kind = SurfaceKind.Excel; process = "EXCEL"; }
        else if (name == "PPTFrameClass" && content && state.Theme.PowerPoint) { kind = SurfaceKind.PowerPoint; process = "POWERPNT"; }
        else if (state.Explorer.Enabled && name == "CabinetWClass")
        { kind = SurfaceKind.Explorer; process = "explorer"; }
        else if (state.Theme.TaskbarColors &&
            (name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd"))
        { kind = SurfaceKind.Taskbar; process = "explorer"; }
        else
        {
            // Dedicated switches must not fall back to the general-app path.
            if (name == "OpusApp" || name == "XLMAIN" || name == "PPTFrameClass" || name == "CabinetWClass" ||
                name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd") return SurfaceKind.None;
            return state.Theme.GeneralApps && state.Theme.GeneralTint > 0 && OrdinaryApplication(hwnd, name)
                ? SurfaceKind.Application : SurfaceKind.None;
        }
        uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
        return ProcessIdentity.Matches(pid, process) ? kind : SurfaceKind.None;
    }

    // Called only after verifying QQMusic process identity and TXGuiFoundation.
    // QQ draws its own caption controls and can clear WS_EX_APPWINDOW while
    // changing pages/skins. Standard minimize/caption bits are not identity.
    internal static bool IsQQMainWindow(IntPtr hwnd)
    {
        long style = Native.GetWindowLongPtr(hwnd, -16).ToInt64();
        long extended = Native.GetWindowLongPtr(hwnd, -20).ToInt64();
        Rectangle bounds;
        return GetWindow(hwnd, 4) == IntPtr.Zero && (style & 0x40000000L) == 0 &&
            (extended & 0x08000080L) == 0 && TryBounds(hwnd, out bounds) && bounds.Width >= 320 && bounds.Height >= 180;
    }

    internal static bool OrdinaryApplication(IntPtr hwnd, string name)
    {
        if (name == "Progman" || name == "WorkerW" || name == "#32768" || name == "tooltips_class32" ||
            name == "Windows.UI.Core.CoreWindow" || name == "Win32CaptureSample.SampleWindow") return false;
        long style = Native.GetWindowLongPtr(hwnd, -16).ToInt64(), exStyle = Native.GetWindowLongPtr(hwnd, -20).ToInt64();
        if ((style & 0x40000000L) != 0 || (exStyle & 0x08000080L) != 0 || GetWindow(hwnd, 4) != IntPtr.Zero ||
            ((style & 0x00C20000L) == 0 && (exStyle & 0x00040000L) == 0)) return false;
        Rectangle bounds;
        if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) || IsCloaked(hwnd) ||
            !TryBounds(hwnd, out bounds) || bounds.Width < 120 || bounds.Height < 80) return false;
        uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
        if (pid == (uint)Process.GetCurrentProcess().Id) return false;
        try
        {
            using (var process = Process.GetProcessById((int)pid))
            {
                string processName = process.ProcessName;
                return !processName.Equals("WINWORD", StringComparison.OrdinalIgnoreCase) &&
                    !processName.Equals("EXCEL", StringComparison.OrdinalIgnoreCase) &&
                    !processName.Equals("POWERPNT", StringComparison.OrdinalIgnoreCase) &&
                    !processName.Equals("QQMusic", StringComparison.OrdinalIgnoreCase) &&
                    !processName.Equals("cloudmusic", StringComparison.OrdinalIgnoreCase) &&
                    !processName.StartsWith("Piaoklxt-MusicWallpaper", StringComparison.OrdinalIgnoreCase) &&
                    !processName.Equals("explorer", StringComparison.OrdinalIgnoreCase) &&
                    !processName.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) &&
                    !processName.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) &&
                    !processName.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

}

internal sealed class TintSurface : Form
{
    internal readonly IntPtr Target;
    internal readonly uint ProcessId;
    internal readonly SurfaceKind Kind;
    internal Bitmap Field;
    internal bool Moving;
    private Color accent;
    private Rectangle lastBounds;
    private Region lastRegion;

    internal TintSurface(IntPtr target, uint pid, SurfaceKind kind)
    {
        Target = target; ProcessId = pid; Kind = kind;
        if (kind != SurfaceKind.QQMusic)
            throw new ArgumentException("Foreground tint is reserved for the selected player.", nameof(kind));
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true; TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        // Native ownership tracks minimize/restore and keeps the surface above
        // only its target. Never promote the player to the global topmost band.
        using (new SurfaceDpiScope()) Native.SetWindowLongPtr(Handle, -8, target);
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var value = base.CreateParams; value.ExStyle |= 0x080800A0; return value; }
    }

    internal void Present(Rectangle bounds, Region region, int strength, Bitmap bitmap, Color color)
    {
        using (new SurfaceDpiScope()) PresentPhysical(bounds, region, strength, bitmap, color);
    }

    private void PresentPhysical(Rectangle bounds, Region region, int strength, Bitmap bitmap, Color color)
    {
        using (var graphics = CreateGraphics())
        {
            if (strength <= 0 || region.IsEmpty(graphics)) { Hide(); return; }
            if (lastRegion == null || lastBounds != bounds || !region.Equals(lastRegion, graphics))
            {
                Region old = Region;
                Region = region.Clone();
                if (old != null) old.Dispose();
                if (lastRegion != null) lastRegion.Dispose();
                lastRegion = region.Clone();
                lastBounds = bounds;
            }
        }
        bool repaint = bitmap != null || Field != bitmap || accent != color || Bounds != bounds;
        Field = bitmap; accent = color; BackColor = color.IsEmpty ? Color.Gray : color;
        Opacity = Math.Min(45, strength) / 100d;
        Bounds = bounds;
        if (!Visible) Show();
        // Place immediately above the owner, underneath any menus, dialogs or
        // unrelated applications which are already above that owner.
        IntPtr previous = SurfaceWindows.GetWindow(Target, 3); // GW_HWNDPREV
        if (previous != Handle)
            Native.SetWindowPos(Handle, previous, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0010 | 0x0200);
        if (repaint) Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Field == null) { e.Graphics.Clear(accent.IsEmpty ? Color.Gray : accent); return; }
        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        using (var attributes = new System.Drawing.Imaging.ImageAttributes())
        {
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            e.Graphics.DrawImage(Field, ClientRectangle, 0, 0, Field.Width, Field.Height, GraphicsUnit.Pixel, attributes);
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x84) { message.Result = new IntPtr(-1); return; }
        if (message.Msg == 0x21) { message.Result = new IntPtr(3); return; }
        base.WndProc(ref message);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && lastRegion != null) { lastRegion.Dispose(); lastRegion = null; }
        base.Dispose(disposing);
    }
}
