using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows.Forms;
using QQMusicWallpaper;
using QQMusicWallpaperThemeSync;

namespace ControllerRegression.Tests;

internal static class QQMusicTintRegression
{
    internal static void Register(Action<string, Action> run)
    {
        run("QQ Music tint follows shared solid color and tone without feedback", ColorPolicy);
        run("lyrics scope identifies only a visible song detail control in source bounds", PageMarker);
        run("light tone retains vivid channel contrast", LightContrast);
        run("QQ renderer clears its field after leaving lyrics", LyricsScope);
        run("QQ Music tint panel persists independent switch and bounded strength", Settings);
        run("taskbar background sends only a stable color across player and renderer changes", EdgeBackground);
        run("QQ Music tint renderer channel coalesces and replays after replacement", Channel);
        run("QQ Music tint parked source stays hidden and master disable clears layers", ParkedSource);
        run("QQ Music tint shares exact animated fields with all applications", SharedFields);
        run("QQ Music tint avoids extra native reads for an unrelated global palette", NativeRead);
        run("QQ Music frameless main window survives native style changes", FramelessMain);
        run("QQ Music normal window remains themed while wallpaper surfaces pause", PausedWallpaper);
        run("QQ Music normal window theme updates without system registry writes", PausedThemeUpdate);
    }
    private static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Pump()
    { var watch = Stopwatch.StartNew(); do { Application.DoEvents(); Thread.Sleep(2); } while (watch.ElapsedMilliseconds < 30); }
    private static void ColorPolicy()
    {
        Color native = Color.FromArgb(32, 180, 219), before = PlaybackAccent.LastSampledColor;
        foreach (ThemePalette palette in Enum.GetValues(typeof(ThemePalette)))
        foreach (ThemeTone tone in Enum.GetValues(typeof(ThemeTone)))
        {
            var theme = new ThemePreferences { Palette = palette, Tone = tone, QQMusicTint = 22 };
            Color actual = Color.FromArgb(QQMusicTint.Resolve(theme, native, true));
            Color expected = ThemePaletteColors.ApplyTone(native, tone);
            Assert(actual.R == expected.R && actual.G == expected.G && actual.B == expected.B && actual.A == 56, "QQ did not follow shared color/tone");
            Assert(QQMusicTint.Resolve(theme, Color.Empty, true) == 0 && QQMusicTint.Resolve(theme, native, false) == 0, "Missing color or paused session retained tint");
            theme.QQMusic = false; Assert(QQMusicTint.Resolve(theme, native, true) == 0, "QQ switch ignored");
            theme.QQMusic = true; theme.Enabled = false; Assert(QQMusicTint.Resolve(theme, native, true) == 0, "Master switch ignored");
        }
        Assert(Color.FromArgb(QQMusicTint.Resolve(new ThemePreferences { QQMusicTint = 999 }, native, true)).A == 115, "Excessive opacity accepted");
        Assert(QQMusicTint.Resolve(new ThemePreferences { QQMusicTint = -1 }, native, true) == 0, "Negative strength accepted");
        Assert(PlaybackAccent.LastSampledColor == before, "Displayed color fed back into native property cache");
    }
    private static void PageMarker()
    {
        var source = new Rectangle(-18000, -100, 360, 240);
        var button = new Rectangle(source.Left + 20, source.Top + 10, 30, 20);
        Func<string, bool, Rectangle, bool> matches = (name, hidden, bounds) =>
            new AccessibleTreeSnapshot(new[] { new AccessibleNodeSnapshot(name, "", "", 43, hidden, 1, bounds) }).IsLyricsPage(source);
        var top = new AccessibleNodeSnapshot("", "收起歌曲详情页", "", 43, false, 1,
            new Rectangle(source.Left + 20, source.Top - 38, 30, 30));
        var bottom = new AccessibleNodeSnapshot("", "收起歌曲详情页", "", 43, false, 1,
            new Rectangle(source.Left + 14, source.Bottom + 13, 50, 50));
        var retracted = new AccessibleTreeSnapshot(new[] { top, bottom });
        Assert(retracted.IsLyricsPage(source) && !retracted.IsLyricsPage(source, false), "Retracted detail toolbars lost or enabled for hit testing");
        Assert(!new AccessibleTreeSnapshot(new[] { top }).IsLyricsPage(source), "One offscreen control confirmed a page");
        Assert(matches("收起歌曲详情页", false, button), "Parked lyrics page was excluded");
        Assert(!matches("播放", false, button) && !matches("收起歌曲详情页", true, button) &&
            !matches("收起歌曲详情页", false, new Rectangle(0, 0, 30, 20)), "Inactive detail page was accepted");
    }

    private static void LightContrast()
    {
        foreach (var color in new[] { Color.Red, Color.FromArgb(219, 90, 32), Color.FromArgb(40, 125, 215) })
        {
            Color light = ThemePaletteColors.ApplyTone(color, ThemeTone.Light);
            Assert(light.GetBrightness() > color.GetBrightness(), "Light mode failed to brighten color");
            Assert(Math.Abs(light.R - light.B) >= .85 * Math.Abs(color.R - color.B), "Light mode washed out channel contrast");
        }
    }

    private static void LyricsScope()
    {
        using (var qq = new Fixture())
        using (var receiver = new Fixture())
        {
            qq.Show();
            int page = 0;
            var probe = new LyricsPageProbe(window => Interlocked.CompareExchange(ref page, 0, 0) == 1);
            var channel = new RendererTintChannel(p => receiver.Handle);
            channel.SetTarget((uint)Process.GetCurrentProcess().Id);
            using (var manager = new AppearanceSurfaces((h,s) => h == qq.Handle ? SurfaceKind.QQMusic : SurfaceKind.None, channel, probe))
            {
                var theme = new ThemePreferences { Palette = ThemePalette.Warm };
                manager.Configure(new SurfaceAppearanceState(theme, new ExplorerAppearanceSettings(), Color.Teal, true));
                manager.Tick(); Pump();
                Assert(receiver.Frames.Count == 0, "Unknown page received a field");
                Interlocked.Exchange(ref page, 1);
                var watch = Stopwatch.StartNew();
                while (receiver.Frames.Count == 0 && watch.ElapsedMilliseconds < 3500) { manager.Tick(); Pump(); }
                Assert(receiver.Frames.Count > 0, "Confirmed lyrics did not receive field");
                receiver.Colors.Clear();
                Interlocked.Exchange(ref page, 0);
                watch.Restart();
                while (!receiver.Colors.Contains(0) && watch.ElapsedMilliseconds < 3500) { manager.Tick(); Pump(); }
                Assert(receiver.Colors.Contains(0), "Leaving lyrics did not clear the mirror");
            }
        }
    }
    private static void Settings()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            File.WriteAllText(path, "Palette=4\n");
            Assert(ThemePreferences.Load(path).LyricsOnly && ThemePreferences.Load(path).QQMusic && ThemePreferences.Load(path).QQMusicTint == 22, "Upgrade defaults lost");
            using (var panel = new ControlPanelForm(new ThemePreferences(), new ExplorerAppearanceSettings()))
            {
                var check = (CheckBox)panel.Controls.Find("QQMusic", true)[0];
                var slider = (TrackBar)panel.Controls.Find("QQMusicTint", true)[0];
                ((CheckBox)panel.Controls.Find("LyricsOnly", true)[0]).Checked = false;
                check.Checked = false; slider.Value = 31;
                Assert(!slider.Enabled, "Disabled QQ tint slider remains enabled");
                File.WriteAllText(path, panel.ReadTheme().Serialize());
                var saved = ThemePreferences.Load(path);
                Assert(!saved.LyricsOnly && !saved.QQMusic && saved.QQMusicTint == 31 && saved.GeneralApps, "Settings mixed QQ and general coverage");
            }
            File.WriteAllText(path, "QQMusicTint=999\n");
            Assert(ThemePreferences.Load(path).QQMusicTint == 45, "Malformed strength escaped clamp");
        }
        finally { File.Delete(path); }
    }
    private sealed class Fixture : Form
    {
        internal readonly List<int> Edges = new List<int>();
        internal readonly List<int> Colors = new List<int>();
        internal readonly List<byte[]> Frames = new List<byte[]>();
        internal Fixture() { Bounds = new Rectangle(-18000, -18000, 360, 240); StartPosition = FormStartPosition.Manual; }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message message)
        {
            if ((uint)message.Msg == RendererTintChannel.EdgeMessage) { Edges.Add(message.WParam.ToInt32()); return; }
            if ((uint)message.Msg == RendererTintChannel.Message) { Colors.Add(unchecked((int)message.WParam.ToInt64())); return; }
            if (message.Msg == 0x4A)
            {
                var packet = (RendererTintChannel.CopyData)Marshal.PtrToStructure(message.LParam, typeof(RendererTintChannel.CopyData));
                if (packet.Tag.ToInt64() != RendererTintChannel.FieldTag || packet.Size != RendererTintChannel.FieldBytes) return;
                var bytes = new byte[packet.Size]; Marshal.Copy(packet.Data, bytes, 0, bytes.Length);
                Frames.Add(bytes); message.Result = new IntPtr(1); return;
            }
            base.WndProc(ref message);
        }
    }
    private static void EdgeBackground()
    {
        using var first = new Fixture();
        using var next = new Fixture();
        IntPtr target = first.Handle;
        uint pid = (uint)Process.GetCurrentProcess().Id;
        var channel = new RendererTintChannel(p => target);
        channel.SetTarget(pid);
        using var manager = new AppearanceSurfaces((h,s)=>SurfaceKind.None, channel);
        var options = new ExplorerAppearanceSettings { ExtendBottom = true };
        var theme = new ThemePreferences { Enabled = false };
        manager.Configure(new SurfaceAppearanceState(theme, options, Color.Lime, true));
        for (int i=0; i<10; i++) manager.Tick();
        Pump();
        Assert(first.Edges.Count == 1 && first.Edges[0] == 0x181818 && first.Frames.Count == 0, "App accent, image or duplicate sent as background");
        theme.Enabled = true; theme.Palette = ThemePalette.Spectrum;
        manager.Configure(new SurfaceAppearanceState(theme, options, Color.Red, true, playerLight:true));
        manager.Tick(); Pump();
        Assert(first.Edges.Count == 2 && first.Edges[1] == 0xf5f5f5, "Light background lost");
        channel.SetTarget(0); target = next.Handle; manager.Tick(); Pump();
        Assert(next.Edges.Count == 0, "Detached renderer accepted an edge");
        channel.SetTarget(pid); manager.Tick(); Pump();
        Assert(next.Edges.Count == 1 && next.Edges[0] == 0xf5f5f5, "New renderer did not get edge");
        Assert(RendererAppearance.EdgeRgb(WallpaperPlayer.NetEase,null,ThemeTone.Original,Color.Teal)==0x008080 &&
            RendererAppearance.EdgeRgb(WallpaperPlayer.QQMusic,null,ThemeTone.Original,Color.Teal)==0x181818,
            "Album background leaked across players");
        options.ExtendBottom = false; theme.Tone = ThemeTone.Dark;
        manager.Configure(new SurfaceAppearanceState(theme, options, Color.Lime, true));
        manager.Tick(); Pump(); Assert(next.Edges.Count == 1, "Disabled edge still updates");
    }

    private static void Channel()
    {
        using (var first = new Fixture())
        using (var second = new Fixture())
        {
            IntPtr target = first.Handle;
            uint pid = (uint)Process.GetCurrentProcess().Id;
            var channel = new RendererTintChannel(p => target);
            channel.Apply(123); Pump(); Assert(first.Colors.Count == 0, "Unowned renderer received a message");
            channel.SetTarget(pid);
            int color = QQMusicTint.Resolve(new ThemePreferences(), Color.Coral, true);
            for (int i = 0; i < 100; i++) channel.Apply(color);
            Pump(); Assert(first.Colors.Count == 1 && first.Colors[0] == color, "Unchanged color was flooded or altered");
            channel.Apply(0); Pump(); Assert(first.Colors.Count == 2 && first.Colors[1] == 0, "Disable did not clear brush");
            channel.SetTarget(0); channel.Apply(color); Pump(); Assert(first.Colors.Count == 2, "Detached renderer still updated");
            target = second.Handle; channel.SetTarget(pid); channel.Apply(color); Pump();
            Assert(second.Colors.Count == 1 && second.Colors[0] == color, "Replacement renderer did not receive current color");
            channel.SetTarget(pid + 1); channel.Apply(0); Pump(); Assert(second.Colors.Count == 1, "PID mismatch accepted");
        }
    }
    private static void ParkedSource()
    {
        using (var owner = new Fixture())
        using (var manager = new AppearanceSurfaces((h,s) => h == owner.Handle && s.Theme.QQMusic ? SurfaceKind.QQMusic : SurfaceKind.None))
        {
            owner.Show();
            Assert(!AppearanceSurfaces.IntersectsDisplay(owner.Bounds), "Fixture must remain outside all displays");
            var theme = new ThemePreferences { Palette = ThemePalette.Spectrum, LyricsOnly = false };
            manager.Configure(new SurfaceAppearanceState(theme, new ExplorerAppearanceSettings(), Color.Red, true)); manager.Tick();
            var layers = (Dictionary<IntPtr,TintSurface>)typeof(AppearanceSurfaces).GetField("surfaces", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(manager);
            Assert(layers.Count == 1 && !layers[owner.Handle].Visible, "Parked source added a redundant visible layer");
            Assert(layers[owner.Handle].Field != null, "QQ lost the shared global animation field");
            theme.QQMusic = false;
            manager.Configure(new SurfaceAppearanceState(theme, new ExplorerAppearanceSettings(), Color.Red, true)); manager.Tick();
            Assert(layers.Count == 0, "QQ disable retained layer");
            manager.Configure(new SurfaceAppearanceState(new ThemePreferences(), new ExplorerAppearanceSettings(), Color.Red, false)); manager.Tick();
            Assert(layers.Count == 0, "Paused session retained layer");
        }
    }
    private static void NativeRead()
    {
        using (var requested = new ManualResetEvent(false))
        using (var surfaces = new AppearanceSurfaces((h,s) => SurfaceKind.None))
        using (var samples = new ThemeSamples(() => { requested.Set(); return new ThemeSample(Color.Coral, .9); }))
        {
            var context = (ThemeContext)FormatterServices.GetUninitializedObject(typeof(ThemeContext));
            Action<string,object> set = (name,value) => typeof(ThemeContext).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(context,value);
            set("updateLock", new object()); set("enabled", true); set("wallpaperSessionActive", true);
            set("samples", samples); set("surfaces", surfaces); set("explorerPreferences", new ExplorerAppearanceSettings());
            set("officePreferences", new ThemePreferences()); set("palette", ThemePalette.Spectrum);
            set("applyRegistry", new Action<Color,bool?,bool,bool>((c,l,s,d) => {}));
            bool ok = (bool)typeof(ThemeContext).GetMethod("UpdateColor", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(context, new object[] { true });
            Assert(ok && !requested.WaitOne(100), "QQ added native property reads to a non-native palette");
        }
    }

    private static void SharedFields()
    {
        using (var receiver = new Fixture())
        {
            var channel = new RendererTintChannel(p => receiver.Handle);
            channel.SetTarget((uint)Process.GetCurrentProcess().Id);
            using (var manager = new AppearanceSurfaces((h,s) => SurfaceKind.None, channel))
            {
                foreach (var palette in new[] { ThemePalette.Warm, ThemePalette.Cool, ThemePalette.Spectrum, ThemePalette.MonochromeGradient })
                foreach (ThemeTone tone in Enum.GetValues(typeof(ThemeTone)))
                {
                    var theme = new ThemePreferences { Palette = palette, Tone = tone, QQMusicTint = 31, LyricsOnly = false };
                    manager.Configure(new SurfaceAppearanceState(theme, new ExplorerAppearanceSettings(), Color.Teal, true)); manager.Tick();
                    var field = (Bitmap)typeof(AppearanceSurfaces).GetField("field", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
                    Assert(receiver.Frames.Count > 0, "Flowing palette delivered no renderer field");
                    var packet = receiver.Frames[receiver.Frames.Count - 1];
                    Assert(BitConverter.ToInt32(packet, 0) == 31, "Independent QQ strength lost");
                    var colors = new HashSet<int>();
                    for (int y = 0; y < 40; y++) for (int x = 0; x < 64; x++)
                    {
                        int actual = BitConverter.ToInt32(packet, 4 + (y * 64 + x) * 4);
                        Assert(actual == field.GetPixel(x, y).ToArgb(), "QQ field diverged from shared application field");
                        colors.Add(actual);
                    }
                    Assert(colors.Count > 100, "Flowing theme collapsed to one representative color");
                }
                var solid = new ThemePreferences { Tone = ThemeTone.Light, LyricsOnly = false };
                manager.Configure(new SurfaceAppearanceState(solid, new ExplorerAppearanceSettings(), Color.Coral, true)); manager.Tick(); Pump();
                Assert(receiver.Colors[receiver.Colors.Count - 1] == QQMusicTint.Resolve(solid, Color.Coral, true), "Field survived transition to solid theme");
                solid.QQMusic = false;
                manager.Configure(new SurfaceAppearanceState(solid, new ExplorerAppearanceSettings(), Color.Coral, true)); manager.Tick(); Pump();
                Assert(receiver.Colors[receiver.Colors.Count - 1] == 0, "Disabled QQ retained a theme");
            }
        }
    }

    private sealed class FramelessFixture : NativeWindow, IDisposable
    {
        internal FramelessFixture()
        {
            CreateHandle(new CreateParams { ClassName = "STATIC", Style = unchecked((int)0x86000000),
                ExStyle = 0x00200200, X = -18000, Y = -18000, Width = 600, Height = 400 });
        }
        public void Dispose() { DestroyHandle(); }
    }
    private static void FramelessMain()
    {
        using (var owner = new FramelessFixture())
        using (var parent = new FramelessFixture())
        {
            Assert(SurfaceWindows.IsQQMainWindow(owner.Handle), "Real QQ frameless style was excluded for lacking standard caption/minimize bits");
            foreach (long excluded in new[] { 0x00200280L, 0x08200200L })
            {
                Native.SetWindowLongPtr(owner.Handle, -20, new IntPtr(excluded));
                Assert(!SurfaceWindows.IsQQMainWindow(owner.Handle), "Tool/no-activate popup accepted as main window: expected=" + excluded.ToString("X") + "; actual=" + Native.GetWindowLongPtr(owner.Handle, -20).ToInt64().ToString("X"));
            }
            Native.SetWindowLongPtr(owner.Handle, -20, new IntPtr(0x00200200));
            Native.SetWindowLongPtr(owner.Handle, -8, parent.Handle);
            Assert(!SurfaceWindows.IsQQMainWindow(owner.Handle), "Owned accessory accepted as main window");
            Native.SetWindowLongPtr(owner.Handle, -8, IntPtr.Zero);
            Native.SetWindowPos(owner.Handle, IntPtr.Zero, -18000, -18000, 120, 80, 0x14);
            Assert(!SurfaceWindows.IsQQMainWindow(owner.Handle), "Small undecorated popup accepted as main window");
        }
    }
    private static void PausedWallpaper()
    {
        using (var qq = new Fixture())
        using (var word = new Fixture())
        using (var receiver = new Fixture())
        {
            qq.Show(); word.Show();
            var channel = new RendererTintChannel(p => receiver.Handle);
            channel.SetTarget((uint)Process.GetCurrentProcess().Id);
            using (var manager = new AppearanceSurfaces((h,s) => h == qq.Handle ? SurfaceKind.QQMusic : h == word.Handle ? SurfaceKind.Word : SurfaceKind.None, channel))
            {
                var theme = new ThemePreferences { Palette = ThemePalette.Spectrum, LyricsOnly = false };
                manager.Configure(new SurfaceAppearanceState(theme, new ExplorerAppearanceSettings(), Color.Teal, true, true)); manager.Tick();
                var layers = (Dictionary<IntPtr,TintSurface>)typeof(AppearanceSurfaces).GetField("surfaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
                Assert(layers.Count == 1 && manager.Frames[word.Handle].Applied, "Active surface fixture incomplete");
                int frames = receiver.Frames.Count;
                manager.Configure(new SurfaceAppearanceState(theme, new ExplorerAppearanceSettings(), Color.Teal, false, true)); manager.Tick(); Pump();
                Assert(manager.Frames.Count == 0 && layers.Count == 1 && layers.ContainsKey(qq.Handle) && layers[qq.Handle].Field != null, "Pausing wallpaper removed QQ window theme or kept other applications");
                Assert(receiver.Frames.Count == frames && receiver.Colors[receiver.Colors.Count - 1] == 0, "Paused desktop renderer retained a color field");
                theme.Enabled = false;
                manager.Configure(new SurfaceAppearanceState(theme, new ExplorerAppearanceSettings(), Color.Teal, false, true)); manager.Tick();
                Assert(layers.Count == 0, "Master switch no longer clears QQ normal-window color");
            }
        }
    }
    private static void PausedThemeUpdate()
    {
        using (var surfaces = new AppearanceSurfaces((h,s) => SurfaceKind.None))
        using (var samples = new ThemeSamples(() => null))
        {
            var context = (ThemeContext)FormatterServices.GetUninitializedObject(typeof(ThemeContext));
            Action<string,object> set = (name,value) => typeof(ThemeContext).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(context,value);
            set("updateLock", new object()); set("enabled", true); set("wallpaperSessionActive", false);
            set("samples", samples); set("surfaces", surfaces); set("explorerPreferences", new ExplorerAppearanceSettings());
            set("officePreferences", new ThemePreferences()); set("palette", ThemePalette.Warm);
            int writes = 0; set("applyRegistry", new Action<Color,bool?,bool,bool>((c,l,s,d) => { writes++; }));
            bool ok = (bool)typeof(ThemeContext).GetMethod("UpdateColor", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(context, new object[] { true });
            var state = (SurfaceAppearanceState)typeof(AppearanceSurfaces).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(surfaces);
            Assert(ok && state != null && state.QQWindowActive && !state.Active && state.Accent == ThemePaletteColors.Resolve(ThemePalette.Warm, 0), "Paused QQ window never received its shared theme");
            Assert(writes == 0, "QQ-only display changed Windows appearance after wallpaper pause");
        }
    }
}
