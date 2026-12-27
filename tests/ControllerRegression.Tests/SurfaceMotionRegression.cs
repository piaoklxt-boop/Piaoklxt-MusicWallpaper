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
    private static void OwnedExplorer()
    {
        using var root = new Form { StartPosition=FormStartPosition.Manual, Bounds=new Rectangle(-18000,-18000,640,400), ShowInTaskbar=false };
        Native.ShowWindow(root.Handle,4);
        CheckExplorer(root.Handle);
    }
    internal static int VerifyExplorer(IntPtr root)
    {
        uint pid; Native.GetWindowThreadProcessId(root, out pid);
        Assert(SurfaceWindows.ClassName(root) == "CabinetWClass" && ProcessIdentity.Matches(pid,"explorer"),
            "Expected a dedicated File Explorer fixture");
        try { CheckExplorer(root); return 0; }
        catch (Exception error) { Console.Error.WriteLine("Explorer fixture: "+error.Message); return 1; }
    }
    internal static IntPtr Header(IntPtr root) => FindWindowEx(root,IntPtr.Zero,null,"MusicWallpaper moving header");
    internal static IntPtr Sidebar(IntPtr root) => FindWindowEx(root,IntPtr.Zero,null,"MusicWallpaper moving sidebar");
    private static void CheckExplorer(IntPtr root)
    {
        // Read the exact wire payload a native brush would see. Never
        // publish fixture colors into a live Explorer session.
        string name = @"Local\QmwBackgroundTest-" + Guid.NewGuid().ToString("N");
        using var channel = new ShellBackground(name);
        using var reader = System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(name);
        using var view = reader.CreateViewAccessor();
        using var manager = new AppearanceSurfaces((h,s)=>h==root ? SurfaceKind.Explorer : SurfaceKind.None, background:channel);
        var theme=new ThemePreferences{Palette=ThemePalette.Spectrum,QQMusic=false};
        var settings=new ExplorerAppearanceSettings{SidebarAcrylic=true, FileAreaAcrylic=true};
        manager.Configure(new SurfaceAppearanceState(theme,settings,Color.Teal,true)); manager.Tick();
        Native.GetWindowRect(root,out var original);
        var colors=new HashSet<int>(); var side=new HashSet<int>(); var bar=new HashSet<int>();
        try
        {
            NotifyWinEvent(10,root,0,0);
            for(int i=1;i<=24;i++)
            {
                Assert(Native.SetWindowPos(root,IntPtr.Zero,original.Left+3*i,original.Top+i,
                    original.Right-original.Left+2*i,original.Bottom-original.Top,0x14),"Test move failed");
                Pump(70); manager.Tick();
                Assert(Header(root)==IntPtr.Zero && Sidebar(root)==IntPtr.Zero,"A foreground layer returned during movement");
                Assert((view.ReadInt32(0)&1)==0 && view.ReadInt32(4)==3,"Background frame lost at a drag boundary");
                colors.Add(view.ReadInt32(20)); side.Add(view.ReadInt32(52)); bar.Add(view.ReadInt32(40));
            }
        }
        finally
        {
            NotifyWinEvent(11,root,0,0);
            Native.SetWindowPos(root,IntPtr.Zero,original.Left,original.Top,original.Right-original.Left,original.Bottom-original.Top,0x14);
        }
        Assert(colors.Count>2 && side.Count>2 && bar.Count>2,"Animated material stopped");
        Assert(Header(root)==IntPtr.Zero && Sidebar(root)==IntPtr.Zero && view.ReadInt32(4)==3,"Wrong release state");
        theme.Palette=ThemePalette.MonochromeGradient;
        manager.Configure(new SurfaceAppearanceState(theme,settings,Color.Teal,true)); manager.Tick();
        Assert(view.ReadInt32(12)!=view.ReadInt32(28),"Gradient collapsed to a flat color");
        manager.Configure(new SurfaceAppearanceState(theme,settings,Color.Teal,false)); manager.Tick();
        Assert(view.ReadInt32(4)==0 && view.ReadInt32(52)==0,"Paused material retained previous colors");
        Console.WriteLine("Explorer moves=24 headerColors="+colors.Count+" sidebarColors="+side.Count+" taskbarColors="+bar.Count);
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
