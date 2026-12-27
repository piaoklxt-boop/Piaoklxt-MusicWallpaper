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

namespace ControllerRegression.Tests;

internal static class BroadThemeRegression
{
    [DllImport("user32.dll")] private static extern void NotifyWinEvent(uint type, IntPtr hwnd, int obj, int child);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern IntPtr CreateWindowEx(int ex, string name, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
    private sealed class Fixture : Form
    {
        internal Fixture() { Bounds = new Rectangle(-18000, -18000, 360, 240); StartPosition = FormStartPosition.Manual; }
        protected override bool ShowWithoutActivation { get { return true; } }
    }
    internal static int RunFixture(string path)
    {
        using (var fixture = new Fixture())
        using (var timeout = new System.Windows.Forms.Timer { Interval = 60000 })
        {
            File.WriteAllText(path, fixture.Handle.ToInt64().ToString());
            timeout.Tick += delegate { fixture.Close(); }; timeout.Start();
            Application.Run(fixture);
        }
        return 0;
    }
    internal static void Register(Action<string, Action> run)
    {
        run("readability Explorer attached header and navigation protect glyph contrast", ExplorerReadability);
        run("readability document, taskbar and general layers protect glyph contrast", LayerReadability);
        foreach (var kind in new[] { SurfaceKind.Explorer, SurfaceKind.Taskbar, SurfaceKind.Application, SurfaceKind.Word, SurfaceKind.Excel, SurfaceKind.PowerPoint })
            run("native background never covers text or icons on " + kind, () => BackgroundOnly(kind));
        run("broad theme light and dark persist with independent application switches", Settings);
        run("broad theme reaches all surface kinds and clears stale animation", Surfaces);
        run("broad theme discovers ordinary external windows and rejects tool windows", Discovery);
    }
    private static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    private static Dictionary<IntPtr,TintSurface> Layers(AppearanceSurfaces manager)
    { return (Dictionary<IntPtr,TintSurface>)typeof(AppearanceSurfaces).GetField("surfaces", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(manager); }
    private static void Pump(int ms)
    { var watch=Stopwatch.StartNew(); do { Application.DoEvents(); Thread.Sleep(3); } while(watch.ElapsedMilliseconds<ms); }
    private static void Settings()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")+".ini");
        try
        {
            File.WriteAllText(path, "Palette=4\n");
            var legacy=ThemePreferences.Load(path);
            Assert(legacy.GeneralApps && legacy.TaskbarColors && legacy.Tone==ThemeTone.Original, "Upgrade lost default app coverage or changed existing tone");
            foreach (ThemeTone tone in Enum.GetValues(typeof(ThemeTone)))
            {
                using(var panel=new ControlPanelForm(new ThemePreferences(),new ExplorerAppearanceSettings()))
                {
                    ((ComboBox)panel.Controls.Find("ThemeTone",true)[0]).SelectedIndex=(int)tone;
                    ((CheckBox)panel.Controls.Find("GeneralApps",true)[0]).Checked=false;
                    ((CheckBox)panel.Controls.Find("TaskbarColors",true)[0]).Checked=false;
                    ((TrackBar)panel.Controls.Find("GeneralTint",true)[0]).Value=31;
                    File.WriteAllText(path,panel.ReadTheme().Serialize());
                }
                var saved=ThemePreferences.Load(path);
                Assert(saved.Tone==tone && !saved.GeneralApps && !saved.TaskbarColors && saved.GeneralTint==31, "Panel settings did not persist");
            }
        }
        finally {File.Delete(path);}
    }
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr h, string key);

    private static void BackgroundOnly(SurfaceKind kind)
    {
        using var owner = new Fixture();
        using var tree = new TreeView();
        owner.Controls.Add(tree); owner.Show(); Pump(10);
        Assert(CreateWindowEx(0,"SysTreeView32","",0x50000000,0,40,100,150,owner.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)!=IntPtr.Zero,"Tree missing");
        using var manager = new AppearanceSurfaces((h,s)=>h==owner.Handle ? kind : SurfaceKind.None);
        foreach (var palette in new[]{ ThemePalette.Artwork, ThemePalette.MonochromeGradient, ThemePalette.Spectrum })
        {
            var options = new ExplorerAppearanceSettings{HeaderTint=93,Transparency=90,FileAreaAcrylic=false,TaskbarAcrylic=false};
            manager.Configure(new SurfaceAppearanceState(new ThemePreferences{Palette=palette},options,Color.Teal,true));
            manager.Tick();
            Assert(SurfaceMotionRegression.Sidebar(owner.Handle)==IntPtr.Zero &&
                SurfaceMotionRegression.Header(owner.Handle)==IntPtr.Zero, "Explorer child tint still covers foreground");
            Assert(!Layers(manager).ContainsKey(owner.Handle), kind + " still owns a foreground wash");
        }
    }

    private static void ExplorerReadability()
    {
        using var manager = new AppearanceSurfaces((h,s)=>SurfaceKind.None);
        foreach (var tone in new[]{ ThemeTone.Light, ThemeTone.Dark, ThemeTone.Original })
        {
            var theme = new ThemePreferences { Tone=tone, QQMusic=false, GeneralApps=false };
            var options = new ExplorerAppearanceSettings { HeaderTint=93, Transparency=90 };
            manager.Configure(new SurfaceAppearanceState(theme,options,Color.Teal,true)); manager.Tick();
            int expected = ThemePaletteColors.ApplyTone(Color.Teal,tone).ToArgb() & 0xffffff;
            Assert(manager.Background.Flags==3, "Color-only taskbar lost its independent target");
            for (int i=3;i<=13;i++) Assert(manager.Background.ColorAt(i)==expected, "Solid color altered before background composition");
            options.Enabled=false;
            manager.Configure(new SurfaceAppearanceState(theme,options,Color.Red,true)); manager.Tick();
            Assert(manager.Background.Flags==2, "Explorer disable leaked into taskbar");
            theme.TaskbarColors=false;
            manager.Configure(new SurfaceAppearanceState(theme,options,Color.Red,true)); manager.Tick();
            Assert(manager.Background.Flags==0, "Disabled brush retained old colors");
        }
    }

    private static void LayerReadability()
    {
        using var owner = new Fixture();
        owner.Show(); Pump(10);
        foreach (var kind in new[]{SurfaceKind.Application,SurfaceKind.Word,SurfaceKind.Excel,SurfaceKind.PowerPoint})
        {
            bool rejected = false;
            try { using var bad = new TintSurface(owner.Handle,(uint)Process.GetCurrentProcess().Id,kind); }
            catch (ArgumentException) { rejected = true; }
            Assert(rejected, kind + " allows a foreground layer");
            using var manager = new AppearanceSurfaces((h,s)=>h==owner.Handle ? kind : SurfaceKind.None);
            var theme = new ThemePreferences { OfficeTint=45, GeneralTint=45 };
            manager.Configure(new SurfaceAppearanceState(theme,new ExplorerAppearanceSettings(),Color.Blue,true)); manager.Tick();
            var frame = manager.Frames[owner.Handle];
            int high = frame.CaptionColor;
            theme.OfficeTint=theme.GeneralTint=9;
            manager.Configure(new SurfaceAppearanceState(theme,new ExplorerAppearanceSettings(),Color.Blue,true)); manager.Tick();
            Assert(frame.Applied && high != frame.CaptionColor && Layers(manager).Count==0, "Strength lost or foreground returned");
            theme.OfficeTint=theme.GeneralTint=0;
            manager.Configure(new SurfaceAppearanceState(theme,new ExplorerAppearanceSettings(),Color.Blue,true)); manager.Tick();
            Assert(!frame.Current && manager.Frames.Count==0,"Zero strength retained colors");
        }
    }

    private static void Surfaces()
    {
        foreach(var kind in new[]{SurfaceKind.Word,SurfaceKind.Excel,SurfaceKind.PowerPoint,SurfaceKind.Application})
        using(var owner=new Fixture())
        using(var tree=new TreeView { Dock=DockStyle.Fill })
        {
            owner.Controls.Add(tree); owner.Show(); Pump(10);
            using(var manager=new AppearanceSurfaces((h,s)=>h==owner.Handle?kind:SurfaceKind.None))
            {
                double light=0,dark=0;
                foreach(var tone in new[]{ThemeTone.Light,ThemeTone.Dark})
                {
                    var theme=new ThemePreferences{Palette=ThemePalette.Spectrum,Tone=tone};
                    manager.Configure(new SurfaceAppearanceState(theme,new ExplorerAppearanceSettings {TaskbarAcrylic=false},Color.Teal,true)); manager.Tick();
                    var frame=manager.Frames[owner.Handle];
                    Assert(frame.Applied && Layers(manager).Count==0,"Missing native frame for "+kind);
                    double brightness=ColorTranslator.FromWin32(frame.CaptionColor).GetBrightness() +
                        ColorTranslator.FromWin32(frame.BorderColor).GetBrightness();
                    if(tone==ThemeTone.Light)light=brightness;else dark=brightness;
                }
                Assert(light>dark, "Light and dark look identical for "+kind);
                manager.Configure(new SurfaceAppearanceState(new ThemePreferences{Palette=ThemePalette.Artwork,Tone=ThemeTone.Light},new ExplorerAppearanceSettings(),Color.Teal,true)); manager.Tick();
                var solid=manager.Frames[owner.Handle];
                var expected=ThemePaletteColors.ApplyTone(Color.Teal,ThemeTone.Light);
                Assert(solid.CaptionColor==solid.BorderColor && (solid.CaptionColor==ApplicationFrame.Blend(expected,22,false) ||
                    solid.CaptionColor==ApplicationFrame.Blend(expected,22,true)), "Old animation survived solid theme on "+kind);
            }
        }
    }
    private static void Discovery()
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".handle");
        var start=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--ordinary-fixture \""+path+"\""){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
        using(var child=Process.Start(start))
        {
            try
            {
                var watch=Stopwatch.StartNew();while(!File.Exists(path)&&watch.ElapsedMilliseconds<5000)Thread.Sleep(20);
                Assert(File.Exists(path),"External window fixture did not start");
                var hwnd=new IntPtr(long.Parse(File.ReadAllText(path))); Pump(150);
                var theme=new ThemePreferences {Palette=ThemePalette.Spectrum};
                var state=new SurfaceAppearanceState(theme,new ExplorerAppearanceSettings(),Color.Teal,true);
                Assert(SurfaceWindows.Identify(hwnd,state)==SurfaceKind.Application,"Ordinary external window not discovered");
                using(var manager=new AppearanceSurfaces((h,s)=>h==hwnd?SurfaceWindows.Identify(h,s):SurfaceKind.None))
                {
                    manager.Configure(state);manager.Tick();Assert(Layers(manager).Count==0 && manager.Frames[hwnd].Applied,"General app did not receive a native frame");
                    theme.GeneralApps=false;manager.Configure(new SurfaceAppearanceState(theme,new ExplorerAppearanceSettings(),Color.Teal,true));manager.Tick();Assert(manager.Frames.Count==0 && Layers(manager).Count==0,"Disabled general apps retained color");
                }
                long style=Native.GetWindowLongPtr(hwnd,-20).ToInt64();Native.SetWindowLongPtr(hwnd,-20,new IntPtr(style|0x80));
                Assert(SurfaceWindows.Identify(hwnd,state)==SurfaceKind.None,"Tool window was tinted as an application");
                Native.SetWindowLongPtr(hwnd,-20,new IntPtr(style));
                using(var own=new Fixture()){own.Show();Assert(SurfaceWindows.Identify(own.Handle,state)==SurfaceKind.None,"Controller decorated itself recursively");}
                Native.PostMessage(hwnd,0x10,IntPtr.Zero,IntPtr.Zero);child.WaitForExit(2000);
            }
            finally { if(!child.HasExited)child.Kill();File.Delete(path); }
        }
    }
    private static IntPtr InstalledLayer(uint pid,IntPtr owner)
    {
        IntPtr found=IntPtr.Zero; Native.EnumWindows((h,p)=>{uint id;Native.GetWindowThreadProcessId(h,out id);if(id==pid && SurfaceWindows.GetWindow(h,4)==owner)found=h;return true;},IntPtr.Zero);return found;
    }
    internal static int CheckInstalled(uint pid)
    {
        try
        {
            using(var owner=new Fixture())
            {
                owner.Show();Pump(2200);
                IntPtr marker=GetProp(owner.Handle,"Piaoklxt.MusicWallpaper.Frame.v1");
                Assert(marker!=IntPtr.Zero,"No installed frame marker");
                NotifyWinEvent(0xA,owner.Handle,0,0);Pump(40);
                for(int i=0;i<12;i++)
                {
                    owner.Left+=18;owner.Width+=2;Pump(40);
                    Assert(InstalledLayer(pid,owner.Handle)==IntPtr.Zero && GetProp(owner.Handle,"Piaoklxt.MusicWallpaper.Frame.v1")==marker,"Frame lost or overlaid during drag");
                }
                NotifyWinEvent(0xB,owner.Handle,0,0);Pump(200);
                Assert(InstalledLayer(pid,owner.Handle)==IntPtr.Zero && GetProp(owner.Handle,"Piaoklxt.MusicWallpaper.Frame.v1")==marker,"Release lost frame");
                Console.WriteLine("PASS installed ordinary app frame, drag, resize and release");
            }
            return 0;
        }
        catch(Exception e){Console.WriteLine("FAIL "+e.Message);return 1;}
    }
}
