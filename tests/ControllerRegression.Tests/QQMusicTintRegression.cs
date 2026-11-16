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
        run("QQ Music tint panel persists independent switch and bounded strength", Settings);
        run("QQ Music tint renderer channel coalesces and replays after replacement", Channel);
        run("QQ Music tint parked source stays hidden and master disable clears layers", ParkedSource);
        run("QQ Music tint shares exact animated fields with all applications", SharedFields);
        run("QQ Music tint avoids extra native reads for an unrelated global palette", NativeRead);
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
    private static void Settings()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            File.WriteAllText(path, "Palette=4\n");
            Assert(ThemePreferences.Load(path).QQMusic && ThemePreferences.Load(path).QQMusicTint == 22, "Upgrade defaults lost");
            using (var panel = new ControlPanelForm(new ThemePreferences(), new ExplorerAppearanceSettings()))
            {
                var check = (CheckBox)panel.Controls.Find("QQMusic", true)[0];
                var slider = (TrackBar)panel.Controls.Find("QQMusicTint", true)[0];
                check.Checked = false; slider.Value = 31;
                Assert(!slider.Enabled, "Disabled QQ tint slider remains enabled");
                File.WriteAllText(path, panel.ReadTheme().Serialize());
                var saved = ThemePreferences.Load(path);
                Assert(!saved.QQMusic && saved.QQMusicTint == 31 && saved.GeneralApps, "Settings mixed QQ and general coverage");
            }
            File.WriteAllText(path, "QQMusicTint=999\n");
            Assert(ThemePreferences.Load(path).QQMusicTint == 45, "Malformed strength escaped clamp");
        }
        finally { File.Delete(path); }
    }
    private sealed class Fixture : Form
    {
        internal readonly List<int> Colors = new List<int>();
        internal readonly List<byte[]> Frames = new List<byte[]>();
        internal Fixture() { Bounds = new Rectangle(-18000, -18000, 360, 240); StartPosition = FormStartPosition.Manual; }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message message)
        {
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
            var theme = new ThemePreferences { Palette = ThemePalette.Spectrum };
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
                    var theme = new ThemePreferences { Palette = palette, Tone = tone, QQMusicTint = 31 };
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
                var solid = new ThemePreferences { Tone = ThemeTone.Light };
                manager.Configure(new SurfaceAppearanceState(solid, new ExplorerAppearanceSettings(), Color.Coral, true)); manager.Tick(); Pump();
                Assert(receiver.Colors[receiver.Colors.Count - 1] == QQMusicTint.Resolve(solid, Color.Coral, true), "Field survived transition to solid theme");
                solid.QQMusic = false;
                manager.Configure(new SurfaceAppearanceState(solid, new ExplorerAppearanceSettings(), Color.Coral, true)); manager.Tick(); Pump();
                Assert(receiver.Colors[receiver.Colors.Count - 1] == 0, "Disabled QQ retained a theme");
            }
        }
    }
}
