using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using QQMusicWallpaper;
using QQMusicWallpaperThemeSync;

namespace ControllerRegression.Tests;

internal static class AppearanceSurfacesRegression
{
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);

    // Explicit fixture window supplied by the local test runner, never selected
    // by its document title. No input is sent and no existing document is edited.
    internal static int VerifyOfficeFixture(IntPtr target)
    {
        try
        {
            var theme = new ThemePreferences { Palette = ThemePalette.Spectrum, OfficeTint = 35 };
            var explorer = new ExplorerAppearanceSettings { Enabled = false };
            var initial = new SurfaceAppearanceState(theme, explorer, Color.Teal, true);
            var kind = SurfaceWindows.Identify(target, initial);
            Assert(kind == SurfaceKind.Application || kind == SurfaceKind.Word || kind == SurfaceKind.Excel || kind == SurfaceKind.PowerPoint, "Not a supported frame.");
            Rectangle bounds;
            Assert(SurfaceWindows.TryBounds(target, out bounds), "Fixture bounds unavailable.");
            var point = new Point(bounds.Left + bounds.Width/2, bounds.Top + bounds.Height/2);
            IntPtr before = Native.GetAncestor(WindowFromPoint(point), 2);
            using (var manager = new AppearanceSurfaces((hwnd, state) => hwnd == target ? SurfaceWindows.Identify(hwnd, state) : SurfaceKind.None))
            {
                manager.Configure(initial);
                Pump(manager, 250);
                var frame = manager.Frames[target];
                Assert(frame.Current && frame.Applied && Layers(manager).Count == 0, "No native frame or unexpected overlay");
                int start = frame.CaptionColor;
                Pump(manager, 1350);
                Assert(frame.CaptionColor != start && frame.BorderColor != -1, "Native colors did not change");
                IntPtr after = Native.GetAncestor(WindowFromPoint(point), 2);
                Assert(after == target || before == after, "Window hit target changed");
                Console.WriteLine(kind + " DWM accepted caption=" + frame.CaptionColor.ToString("X6") +
                    " border=" + frame.BorderColor.ToString("X6") + " overlays=" + Layers(manager).Count);
                theme.OfficeInterface = theme.GeneralApps = false;
                manager.Configure(new SurfaceAppearanceState(theme, explorer, Color.Teal, true));
                manager.Tick();
                Assert(!frame.Current && manager.Frames.Count == 0 && Layers(manager).Count == 0, "Disable retained frame");
            }
            Console.WriteLine(kind + " frame and release passed");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL " + error.Message); return 1; }
    }

    private static void Pump(AppearanceSurfaces manager, int milliseconds)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds) { manager.Tick(); Application.DoEvents(); Thread.Sleep(35); }
    }

    // Opt-in, read-only probe. It emits geometry/counts, never document titles,
    // document text, account details or full-screen captures.
    internal static int ProbeLive()
    {
        var state = new SurfaceAppearanceState(new ThemePreferences { Palette = ThemePalette.Spectrum },
            new ExplorerAppearanceSettings { TaskbarAcrylic = true }, Color.Teal, true);
        IntPtr source = IntPtr.Zero; long area = 0;
        Native.EnumWindows((hwnd, unused) =>
        {
            var kind = SurfaceWindows.Identify(hwnd, state);
            Rectangle bounds;
            if (kind != SurfaceKind.None && Native.IsWindowVisible(hwnd) && SurfaceWindows.TryBounds(hwnd, out bounds))
            {
                Console.WriteLine(kind + " size=" + bounds.Size + " minimized=" + Native.IsIconic(hwnd));
            }
            uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
            Native.RECT rect;
            if (SurfaceWindows.ClassName(hwnd) == "TXGuiFoundation" && ProcessIdentity.Matches(pid, "QQMusic") &&
                Native.IsWindowVisible(hwnd) && Native.GetWindowRect(hwnd, out rect))
            {
                long current = (long)(rect.Right - rect.Left) * (rect.Bottom - rect.Top);
                if (current > area) { source = hwnd; area = current; }
            }
            return true;
        }, IntPtr.Zero);
        Color accent; double light;
        bool sampled = Sampler.TrySample(out accent, out light);
        Console.WriteLine("Native lyric property=" + QQMusicThemeProperties.PropertyName + " available=" + sampled +
            " accent=" + (sampled ? ColorTranslator.ToHtml(accent) : "unavailable") + " themeLight=" + light);
        return sampled ? 0 : 2;
    }

    internal static void Register(Action<string, Action> run)
    {
        run("appearance Office switches submit and persist independently", OfficeSettings);
        run("appearance content masks exclude disabled regions and unknown geometry", Masks);
        run("appearance display surface follows owner without activating or receiving input", WindowLifecycle);
        run("appearance manager removes surfaces on pause and app disable", ManagerLifecycle);
        run("appearance flowing palettes contain moving spatial colors", Flow);
    }

    private static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    private static T Find<T>(Control root, string name) where T : Control { return (T)root.Controls.Find(name, true)[0]; }

    private static void OfficeSettings()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            using (var panel = new ControlPanelForm(new ThemePreferences(), new ExplorerAppearanceSettings()))
            {
                Find<CheckBox>(panel, "Word").Checked = false;
                Assert(panel.Controls.Find("OfficeContent", true).Length == 0, "Legacy overlay option still exposed.");
                Find<TrackBar>(panel, "OfficeTint").Value = 31;
                ThemePreferences submitted = null;
                panel.ApplyRequested += (theme, explorer, done) => { submitted = theme; done(null); };
                typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(Find<Button>(panel, "Apply"), new object[] { EventArgs.Empty });
                Assert(submitted != null && !submitted.Word && submitted.Excel && submitted.PowerPoint &&
                    submitted.OfficeInterface && submitted.OfficeTint == 31, "Panel submitted stale Office switches.");
                AppearanceIni.WriteAtomic(path, submitted.Serialize(), System.Text.Encoding.UTF8);
                var loaded = ThemePreferences.Load(path);
                Assert(loaded.Serialize() == submitted.Serialize(), "Restart lost Office preferences.");
                Find<CheckBox>(panel, "FollowArtwork").Checked = false;
                Assert(!Find<CheckBox>(panel, "Word").Enabled && !Find<CheckBox>(panel, "OfficeInterface").Enabled,
                    "Office controls do not reflect the theme master switch.");
            }
        }
        finally { File.Delete(path); }
    }

    private static void Masks()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "OfficeContent=1\nOfficeInterface=0\nWord=1\nExcel=1\nPowerPoint=1\n");
            var theme = ThemePreferences.Load(path);
            Assert(theme.Serialize().Contains("OfficeContent=0"), "Unsafe legacy content option persisted");
            using var owner = Owner();
            foreach (var kind in new[] { SurfaceKind.Word, SurfaceKind.Excel, SurfaceKind.PowerPoint })
            using (var manager = new AppearanceSurfaces((h,s) => h == owner.Handle ? kind : SurfaceKind.None))
            {
                manager.Configure(new SurfaceAppearanceState(theme,new ExplorerAppearanceSettings(),Color.Teal,true));
                manager.Tick();
                Assert(manager.Frames.Count == 0 && Layers(manager).Count == 0, "Content-only config touched the client or frame");
            }
        }
        finally { File.Delete(path); }
    }

    private static Form Owner()
    {
        var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(-18000, -18000, 800, 600), BackColor = Color.White };
        var handle = form.Handle;
        Native.SetWindowLongPtr(handle, -20, new IntPtr(Native.GetWindowLongPtr(handle, -20).ToInt64() | 0x08000000L));
        Native.ShowWindow(handle, 4);
        return form;
    }

    private static void WindowLifecycle()
    {
        using (var owner = Owner())
        using (var surface = new TintSurface(owner.Handle, (uint)Process.GetCurrentProcess().Id, SurfaceKind.QQMusic))
        using (var region = new Region(new Rectangle(0, 0, 800, 600)))
        {
            IntPtr foreground = Native.GetForegroundWindow();
            surface.Present(owner.Bounds, region, 22, null, Color.Teal);
            Application.DoEvents();
            Assert(Native.GetForegroundWindow() == foreground, "Tint activated or focused a window.");
            long style = Native.GetWindowLongPtr(surface.Handle, -20).ToInt64();
            Assert((style & 0x080800A0L) == 0x080800A0L && (style & 8) == 0, "Tint is interactive or globally topmost.");
            Assert(Native.GetWindowLongPtr(surface.Handle, -8) == owner.Handle, "Tint has the wrong native owner.");
            Rectangle moved = new Rectangle(-17000, -17500, 900, 650);
            owner.Bounds = moved;
            surface.Present(moved, region, 22, null, Color.Teal);
            Assert(surface.Bounds == moved, "Tint failed to follow physical window bounds.");
            surface.Present(moved, region, 0, null, Color.Teal);
            Assert(!Native.IsWindowVisible(surface.Handle), "Zero intensity left a visible layer.");
        }
    }

    private static Dictionary<IntPtr, TintSurface> Layers(AppearanceSurfaces manager)
    { return (Dictionary<IntPtr, TintSurface>)typeof(AppearanceSurfaces).GetField("surfaces", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(manager); }

    private static void ManagerLifecycle()
    {
        using (var owner = Owner())
        using (var manager = new AppearanceSurfaces((hwnd, state) => hwnd == owner.Handle && state.Theme.Word ? SurfaceKind.Word : SurfaceKind.None))
        {
            var settings = new ThemePreferences { Palette = ThemePalette.Spectrum };
            manager.Configure(new SurfaceAppearanceState(settings, new ExplorerAppearanceSettings(), Color.Blue, true));
            manager.Tick();
            Assert(Layers(manager).Count == 0 && manager.Frames.Count == 1, "Office did not acquire a native frame");
            var frame = manager.Frames[owner.Handle];
            Assert(frame.Applied, "DWM rejected Office frame");
            owner.Bounds = new Rectangle(-17500, -18000, 700, 500);
            manager.Tick();
            Assert(frame.Current, "Manager lost frame on move");
            Native.ShowWindow(owner.Handle, 6);
            Pump(manager,200);
            Assert(!frame.Current && manager.Frames.Count == 0, "Minimized Office retained a frame");
            Native.ShowWindow(owner.Handle, 4);
            manager.Configure(new SurfaceAppearanceState(settings, new ExplorerAppearanceSettings(), Color.Blue, true));
            manager.Tick();
            frame = manager.Frames[owner.Handle];
            settings.Word = false;
            manager.Configure(new SurfaceAppearanceState(settings, new ExplorerAppearanceSettings(), Color.Blue, true));
            manager.Tick();
            Assert(Layers(manager).Count == 0 && !frame.Current && manager.Frames.Count == 0, "App disable leaked a layer.");
            settings.Word = true;
            manager.Configure(new SurfaceAppearanceState(settings, new ExplorerAppearanceSettings(), Color.Blue, true));
            manager.Tick();
            manager.Configure(new SurfaceAppearanceState(settings, new ExplorerAppearanceSettings(), Color.Blue, false));
            manager.Tick();
            Assert(Layers(manager).Count == 0 && manager.Frames.Count == 0, "Wallpaper pause retained themed windows.");
        }
    }

    private static void Flow()
    {
        string output = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appearance-visuals");
        Directory.CreateDirectory(output);
        foreach (var palette in new[] { ThemePalette.Warm, ThemePalette.Cool, ThemePalette.Spectrum })
        using (var first = ThemePaletteColors.CreateField(palette, 0))
        using (var later = ThemePaletteColors.CreateField(palette, 4))
        using (var montage = new Bitmap(640, 200))
        using (var graphics = Graphics.FromImage(montage))
        {
            int spatial = 0, temporal = 0;
            Color center = first.GetPixel(32, 20);
            for (int y = 0; y < first.Height; y += 4) for (int x = 0; x < first.Width; x += 4)
            {
                Color a = first.GetPixel(x, y), b = later.GetPixel(x, y);
                if (Distance(center, a) > 35) spatial++;
                if (Distance(a, b) > 25) temporal++;
                float hue = a.GetHue();
                Assert(palette != ThemePalette.Warm || hue >= 323 || hue <= 57, "Warm flow leaves its family.");
                Assert(palette != ThemePalette.Cool || (hue >= 163 && hue <= 267), "Cool flow leaves its family.");
            }
            Assert(spatial > 30 && temporal > 20, "Flow is a uniform wash or does not move.");
            graphics.DrawImage(first, new Rectangle(0, 0, 320, 200));
            graphics.DrawImage(later, new Rectangle(320, 0, 320, 200));
            montage.Save(Path.Combine(output, palette + ".png"));
        }
    }
    private static int Distance(Color a, Color b) { return Math.Abs(a.R-b.R) + Math.Abs(a.G-b.G) + Math.Abs(a.B-b.B); }

}
