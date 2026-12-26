using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using QQMusicWallpaper;

namespace ControllerRegression.Tests;

internal static class SurfaceMotionRegression
{
    [DllImport("user32.dll")] private static extern void NotifyWinEvent(uint type, IntPtr hwnd, int obj, int child);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    internal static void Register(Action<string, Action> run)
    {
        run("motion color layer never remains at the old position during a native drag", Drag);
        run("Explorer colors move with their parent, animate, resize and release", OwnedExplorer);
    }
    [DllImport("user32", CharSet=CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr h, IntPtr after, string cls, string title);
    [DllImport("user32")] private static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32",CharSet=CharSet.Unicode)] private static extern IntPtr CreateWindowEx(int ex,string cls,string text,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr data);
    [DllImport("user32")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] private static extern IntPtr SendMessage(IntPtr h, int message, IntPtr w, IntPtr l);
    private static void OwnedExplorer()
    {
        using (var root = new Form { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(-18000,-18000,640,400), ShowInTaskbar=false })
        using (var tree = new TreeView { Bounds = new Rectangle(0,90,150,230) })
        {
            // Use a native tree class, exactly as Explorer exposes it.
            root.Controls.Add(tree);
            Native.ShowWindow(root.Handle,4);
            Assert(tree.Handle != IntPtr.Zero, "Test tree missing");
            var nativeTree = CreateWindowEx(0,"SysTreeView32","",0x50000000,0,90,150,230,root.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            Assert(nativeTree!=IntPtr.Zero,"Could not create the native navigation fixture");
            try { CheckExplorer(root.Handle); } finally { DestroyWindow(nativeTree); }
        }
    }
    internal static int VerifyExplorer(IntPtr root)
    {
        uint pid; Native.GetWindowThreadProcessId(root, out pid);
        Assert(SurfaceWindows.ClassName(root) == "CabinetWClass" && ProcessIdentity.Matches(pid,"explorer"),
            "Expected a dedicated File Explorer fixture");
        try { CheckExplorer(root); CheckDisplayedEdges(root); return 0; }
        catch (Exception error) { Console.Error.WriteLine("Explorer fixture: "+error.Message); return 1; }
    }
    internal static IntPtr Header(IntPtr root) => FindWindowEx(root,IntPtr.Zero,null,"MusicWallpaper moving header");
    internal static IntPtr Sidebar(IntPtr root) => FindWindowEx(root,IntPtr.Zero,null,"MusicWallpaper moving sidebar");
    private static Color ScreenColor(IntPtr root, IntPtr part)
    {
        Assert(Native.GetWindowRect(part,out var rect),"Missing test region");
        var point = new Native.POINT { X=rect.Left+6, Y=rect.Top+6 };
        Assert(Native.GetAncestor(Native.WindowFromPoint(point),2)==root,"Test region obscured");
        using var bitmap = new Bitmap(1,1);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(point.X,point.Y,0,0,bitmap.Size);
        return bitmap.GetPixel(0,0);
    }

    private static void CheckDisplayedEdges(IntPtr root)
    {
        using var manager = new AppearanceSurfaces((h,s) => h==root ? SurfaceKind.Explorer : SurfaceKind.None);
        var theme = new ThemePreferences { Palette=ThemePalette.Artwork, Tone=ThemeTone.Original };
        var options = new ExplorerAppearanceSettings { HeaderStyle=ExplorerHeaderStyle.ThemeColor, HeaderTint=85, SidebarAcrylic=true };
        manager.Configure(new SurfaceAppearanceState(theme,options,Color.Magenta,true)); manager.Tick(); Pump(120);
        var header=Header(root);
        var side=Sidebar(root);
        int samples=0;
        try
        {
            foreach(bool moving in new[]{true,false,true,false})
            {
                // Deliver native material changes as well as the accessibility notification.
                SendMessage(root,moving ? 0x231 : 0x232,IntPtr.Zero,IntPtr.Zero);
                NotifyWinEvent(moving ? 0xAu : 0xBu,root,0,0);
                for(int i=0;i<8;i++)
                {
                    Application.DoEvents();
                    Assert(DwmFlush()==0,"Could not synchronize to desktop composition");
                    foreach(var part in new[]{header,side})
                    {
                        var color=ScreenColor(root,part);
                        Assert(Math.Min(color.R,color.B)-color.G>25,
                            "Missing magenta tint at "+(moving?"start":"release")+" sample "+i+" RGB "+color);
                        samples++;
                    }
                }
            }
        }
        finally
        {
            SendMessage(root,0x232,IntPtr.Zero,IntPtr.Zero);
            NotifyWinEvent(0xB,root,0,0);
        }
        Console.WriteLine("Composited header/sidebar samples across four drag edges: "+samples);
    }
    internal static int Pixel(IntPtr part)
    {
        using (var bitmap = new Bitmap(12,12))
        using (var g = Graphics.FromImage(bitmap))
        {
            var dc = g.GetHdc();
            try { SendMessage(part, 0x318, dc, new IntPtr(4)); }
            finally { g.ReleaseHdc(dc); }
            return bitmap.GetPixel(5,5).ToArgb();
        }
    }
    private static void CheckExplorer(IntPtr root)
    {
        using var manager = new AppearanceSurfaces((h,s) => h==root ? SurfaceKind.Explorer : SurfaceKind.None);
        var theme = new ThemePreferences { Palette = ThemePalette.Spectrum };
        var explorer = new ExplorerAppearanceSettings { HeaderStyle=ExplorerHeaderStyle.ThemeColor, HeaderTint=85, SidebarAcrylic=true };
        manager.Configure(new SurfaceAppearanceState(theme,explorer,Color.Teal,true)); manager.Tick();
        var motion = typeof(AppearanceSurfaces).GetMethod("OnMotion", BindingFlags.Instance | BindingFlags.NonPublic);
        var header=Header(root);
        var side=FindWindowEx(root,IntPtr.Zero,null,"MusicWallpaper moving sidebar");
        // Inspect the event-to-timer gap. Pumping first would miss a one-frame flash.
        foreach (uint edge in new uint[] { 0xA, 0xB })
        {
            motion.Invoke(manager, new object[] { root, edge });
            Assert(Native.IsWindowVisible(header) && Native.IsWindowVisible(side),
                "Explorer exposes its original color before the next animation tick at motion event "+edge);
            manager.Tick();
        }
        Native.GetWindowRect(root,out var original);
        NotifyWinEvent(0xA,root,0,0); Pump(170);
        Assert(header!=IntPtr.Zero && side!=IntPtr.Zero,"Moving header or sidebar missing");
        uint pid; Native.GetWindowThreadProcessId(header,out pid);
        Assert(pid==Process.GetCurrentProcess().Id && GetParent(header)==root && GetParent(side)==root,"Unexpected moving window ownership");
        var colors=new HashSet<int>(); var navColors=new HashSet<int>();
        var displayed=new HashSet<int>(); bool real = SurfaceWindows.ClassName(root) == "CabinetWClass";
        try
        {
            for(int i=1;i<=24;i++)
            {
                Native.GetWindowRect(root,out var before); Native.GetWindowRect(header,out var first);
                Assert(Native.SetWindowPos(root,IntPtr.Zero,original.Left+3*i,original.Top+i,
                    original.Right-original.Left+2*i,original.Bottom-original.Top,0x14),"Test move failed");
                Native.GetWindowRect(root,out var after); Native.GetWindowRect(header,out var second);
                Assert(second.Left-first.Left==after.Left-before.Left && second.Top-first.Top==after.Top-before.Top,
                    "Paint region failed to follow its owner between animation ticks");
                Pump(75); manager.Tick();
                colors.Add(Pixel(header)); navColors.Add(Pixel(side));
                if (real)
                {
                    Native.GetWindowRect(side,out var r);
                    // Sample just one pixel in the disposable folder's own sidebar.
                    var point = new Native.POINT { X=r.Left+6, Y=r.Top+6 };
                    IntPtr hit=Native.WindowFromPoint(point);
                    if(i==1 && Native.GetAncestor(hit,2)!=root)
                        Console.WriteLine("Sidebar sample obscured at "+point.X+","+point.Y+" by "+SurfaceWindows.ClassName(Native.GetAncestor(hit,2)));
                    Assert(hit!=side && hit!=header, "The moving layer intercepted hit testing");
                    if (Native.GetAncestor(hit,2)==root)
                    {
                        using (var pixel = new Bitmap(1,1))
                        using (var g=Graphics.FromImage(pixel))
                        {
                            g.CopyFromScreen(point.X,point.Y,0,0,new Size(1,1));
                            displayed.Add(pixel.GetPixel(0,0).ToArgb());
                        }
                    }
                }
            }
            Assert(colors.Count>2 && navColors.Count>2,"Painted pixels did not animate");
            Assert(SendMessage(header,0x84,IntPtr.Zero,IntPtr.Zero)==new IntPtr(-1),"Header took pointer input");
            Native.GetClientRect(root,out var client); Native.GetWindowRect(header,out var last);
            Assert(last.Right-last.Left==client.Right,"Header failed to resize");
            Console.WriteLine("Explorer moves=24 headerColors="+colors.Count+" sidebarColors="+navColors.Count+" displayedSidebarColors="+displayed.Count);
        }
        finally
        {
            NotifyWinEvent(0xB,root,0,0); Pump(130);
            Native.SetWindowPos(root,IntPtr.Zero,original.Left,original.Top,original.Right-original.Left,original.Bottom-original.Top,0x14);
        }
        Assert(Native.IsWindowVisible(header) && Native.IsWindowVisible(side),"Tint disappeared after release");
        manager.Configure(new SurfaceAppearanceState(theme,explorer,Color.Teal,false)); manager.Tick();
        Assert(!Native.IsWindow(header) && !Native.IsWindow(side),"Tint survived disabling appearance");
        if (real) Assert(displayed.Count>2,"Could not confirm visible sidebar color changes in the test window: "+displayed.Count);
    }
    private static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Pump(int milliseconds)
    { var watch = Stopwatch.StartNew(); do { Application.DoEvents(); Thread.Sleep(1); } while (watch.ElapsedMilliseconds < milliseconds); }
    private static void Drag()
    {
        using (var owner = new Form { Bounds = new Rectangle(-18000, -18000, 340, 220), ShowInTaskbar = false })
        using (var other = new Form { Bounds = new Rectangle(-19000, -19000, 340, 220), ShowInTaskbar = false })
        {
            Native.ShowWindow(owner.Handle, 4); Native.ShowWindow(other.Handle, 4);
            using (var manager = new AppearanceSurfaces((hwnd,state) => hwnd == owner.Handle ? SurfaceKind.Word : SurfaceKind.None))
            {
                manager.Configure(new SurfaceAppearanceState(new ThemePreferences { Palette = ThemePalette.Spectrum }, new ExplorerAppearanceSettings(), Color.Teal, true));
                manager.Tick(); Pump(80);
                var layers = (Dictionary<IntPtr,TintSurface>)typeof(AppearanceSurfaces).GetField("surfaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
                var surface = layers[owner.Handle];
                Assert(surface.Visible, "Missing initial color layer");
                NotifyWinEvent(0xA, other.Handle, 0, 0); Pump(20);
                Assert(surface.Visible, "Unrelated window drag hid this window");
                NotifyWinEvent(0xA, owner.Handle, 0, 0); Pump(25);
                Assert(!surface.Visible, "Old-position color frame remains visible after drag starts");
                for (int i = 0; i < 8; i++)
                {
                    owner.Left += 30; owner.Width += 4; manager.Tick(); Pump(8);
                    Assert(!surface.Visible, "Animation repainted a detached frame during drag");
                }
                NotifyWinEvent(0xB, owner.Handle, 0, 0); Pump(160);
                Rectangle bounds; SurfaceWindows.TryBounds(owner.Handle, out bounds);
                Assert(surface.Visible && surface.Bounds == bounds, "Color failed to resume at final owner geometry: visible=" + surface.Visible +
                    "; moving=" + surface.Moving + "; layer=" + surface.Bounds + "; owner=" + bounds);
                manager.Configure(new SurfaceAppearanceState(new ThemePreferences(), new ExplorerAppearanceSettings(), Color.Teal, false)); manager.Tick();
                NotifyWinEvent(0xA, owner.Handle, 0, 0); NotifyWinEvent(0xB, owner.Handle, 0, 0); Pump(80);
                Assert(layers.Count == 0, "Late native event resurrected paused color layers");
            }
        }
    }
}
