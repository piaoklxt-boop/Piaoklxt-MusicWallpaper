using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using QQMusicWallpaper;
using QQMusicWallpaperThemeSync;

namespace ControllerRegression.Tests;

internal static class RenderingConflictRegression
{
    internal static void Register(Action<string,Action> run)
    {
        run("readability Windows accent and text variants use distinct slots", AccentText);
        run("render conflict slow theme receivers cannot block settings or animation dispatch", SlowNotification);
        run("render conflict taskbar page owns the wallpaper bottom extension", TaskbarGrouping);
        run("render conflict notifications coalesce while a receiver is slow", Coalescing);
        run("render conflict stalled capture stays single flight without blocking settings", Capture);
        run("render conflict palette and tone do not dictate Windows black or white theme", ColorIndependence);
        run("render conflict unchanged registry colors do not rebroadcast or force a dark taskbar", RegistryChanges);
        run("render conflict song changes never trigger a full application theme reload", SongUpdate);
        run("render conflict accents skip ordinary windows and brightness requests survive coalescing", PlaybackDelivery);
        run("render conflict taskbar transparency works without acrylic", TaskbarTransparency);
        run("render conflict theme notification queues the payload-free second message", NotificationOrder);
        run("render conflict native theme messages time out on an unresponsive receiver", NativeTimeout);
    }
    private static void Assert(bool condition,string message) { if(!condition)throw new Exception(message); }
    private static void SlowNotification()
    {
        using(var entered=new ManualResetEvent(false))
        using(var release=new ManualResetEvent(false))
        using(var returned=new ManualResetEvent(false))
        using(var finished=new ManualResetEvent(false))
        {
            int calls=0;
            var notifications=new ThemeNotifications(()=>{Interlocked.Increment(ref calls);entered.Set();release.WaitOne(3000);finished.Set();});
            var caller=new Thread(()=>{notifications.Request();returned.Set();}){IsBackground=true};caller.Start();
            Assert(entered.WaitOne(1000),"Notification never reached the receiver");
            bool responsive=returned.WaitOne(120);
            release.Set();caller.Join(1000);
            Assert(finished.WaitOne(1000),"Slow notification fixture did not finish");
            Assert(responsive,"A slow receiver blocked the settings caller and its render loop");
        }
    }
    private static TabPage Page(Control control) {while(control!=null&&!(control is TabPage))control=control.Parent;return control as TabPage;}
    private static void TaskbarGrouping()
    {
        using(var form=new ControlPanelForm(new ThemePreferences(),new ExplorerAppearanceSettings()))
            Assert(Page(form.Controls.Find("ExtendBottom",true)[0])==Page(form.Controls.Find("TaskbarAcrylic",true)[0]),"Bottom extension is detached from taskbar settings");
    }
    private static void Coalescing()
    {
        using(var entered=new ManualResetEvent(false))
        using(var release=new ManualResetEvent(false))
        using(var drained=new ManualResetEvent(false))
        {
            int calls=0,active=0,maximum=0;
            var notifications=new ThemeNotifications(()=>
            {
                int current=Interlocked.Increment(ref active);maximum=Math.Max(maximum,current);
                int call=Interlocked.Increment(ref calls);
                if(call==1){entered.Set();release.WaitOne(3000);}
                Interlocked.Decrement(ref active);if(call==2)drained.Set();
            });
            notifications.Request();Assert(entered.WaitOne(1000),"Notification did not start");
            for(int i=0;i<100;i++)notifications.Request();
            release.Set();Assert(drained.WaitOne(1500),"Latest theme notification was dropped");
            Thread.Sleep(40);Assert(calls==2 && maximum==1,"Notification requests grew into concurrent broadcasts");
        }
    }
    private static void Capture()
    {
        using(var entered=new ManualResetEvent(false))
        using(var release=new ManualResetEvent(false))
        using(var finished=new ManualResetEvent(false))
        {
            int calls=0;
            using(var samples=new ThemeSamples(()=>{Interlocked.Increment(ref calls);entered.Set();release.WaitOne(3000);finished.Set();return new ThemeSample(Color.Coral,.8);}))
            {
                var watch=Stopwatch.StartNew();Assert(samples.Read()==null,"Invented an initial frame");
                Assert(watch.ElapsedMilliseconds<120 && entered.WaitOne(1000),"Capture blocked its caller");
                watch.Restart();for(int i=0;i<100;i++)Assert(samples.Read()==null,"Blocked capture published a frame");
                Assert(watch.ElapsedMilliseconds<120 && calls==1,"Slow renderer queued repeated captures");
                release.Set();Assert(finished.WaitOne(1000),"Capture did not finish");
                var wait=Stopwatch.StartNew();ThemeSample result;
                do {result=samples.Read();if(result==null)Thread.Sleep(2);}while(result==null&&wait.ElapsedMilliseconds<500);
                Assert(result!=null && result.Color==Color.Coral,"Completed frame was not published");
                samples.Dispose();Assert(samples.Read()==null,"Disposed session revived its sample");
            }
        }
    }
    private static void Set(object instance,string field,object value)
    {instance.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(instance,value);}
    private static void ColorIndependence()
    {
        using(var surfaces=new AppearanceSurfaces((h,s)=>SurfaceKind.None))
        using(var samples=new ThemeSamples(()=>new ThemeSample(Color.Coral,.9)))
        {
            samples.Read();var wait=Stopwatch.StartNew();while(samples.Read()==null&&wait.ElapsedMilliseconds<1000)Thread.Sleep(3);
            var context=(ThemeContext)FormatterServices.GetUninitializedObject(typeof(ThemeContext));
            Set(context,"updateLock",new object());Set(context,"enabled",true);Set(context,"wallpaperSessionActive",true);
            Set(context,"samples",samples);Set(context,"surfaces",surfaces);Set(context,"explorerPreferences",new ExplorerAppearanceSettings());
            Color received=Color.Empty;bool? receivedLight=null;bool receivedDark=false;int calls=0;
            Set(context,"applyRegistry",new Action<Color,bool?,bool,bool>((c,l,s,d)=>{received=c;receivedLight=l;receivedDark=d;calls++;}));
            foreach(var palette in new[]{ThemePalette.Warm,ThemePalette.Cool,ThemePalette.Spectrum})
            foreach(ThemeTone tone in Enum.GetValues(typeof(ThemeTone)))
            foreach(bool automatic in new[]{false,true})
            {
                Set(context,"palette",palette);Set(context,"officePreferences",new ThemePreferences{Palette=palette,Tone=tone});
                Set(context,"matchBrightness",automatic);Set(context,"darkApps",false);Set(context,"lastColor",Color.Empty);Set(context,"lastLight",null);
                typeof(ThemeContext).GetMethod("UpdateColor",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(context,new object[]{true});
                Assert(received==ThemePaletteColors.Resolve(palette,0),"Display tone recolored the system accent");
                Assert(receivedLight==(automatic?(bool?)true:null) && !receivedDark,"Palette/tone overrode black-white theme or music brightness");
                using(var panel=new ControlPanelForm(new ThemePreferences{Palette=palette,Tone=tone},new ExplorerAppearanceSettings()))
                    Assert(panel.Controls.Find("DarkApps",true)[0].Enabled,"Palette tone disabled the independent system setting");
            }
            Assert(calls==18,"Production color update combinations were skipped");
            Set(context,"applyRegistry",new Action<Color,bool?,bool,bool>((c,l,s,d)=>{throw new InvalidOperationException("fixture");}));
            Assert(!(bool)typeof(ThemeContext).GetMethod("UpdateColor",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(context,new object[]{true}),"Theme registry failure was reported as success");
        }
    }
    private static double Luminance(byte[] palette, int slot)
    {
        double Linear(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        return .2126 * Linear(palette[slot*4]/255d) + .7152 * Linear(palette[slot*4+1]/255d) +
               .0722 * Linear(palette[slot*4+2]/255d);
    }

    private static void AccentText()
    {
        string root = @"Software\Piaoklxt-Regression-" + Guid.NewGuid().ToString("N");
        Func<string, RegistryKey> open = path => Registry.CurrentUser.CreateSubKey(root + @"\" + path);
        try
        {
            foreach (Color accent in new[] { Color.FromArgb(56,179,209), Color.White, Color.Black, Color.Yellow, Color.Blue, Color.Red })
            {
                ThemeRegistry.Apply(accent, true, false, false, open, _ => {});
                using var key = open(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
                var p = (byte[])key.GetValue("AccentPalette");
                Console.WriteLine("INFO accent={0:X6} palette={1}", accent.ToArgb() & 0xffffff, BitConverter.ToString(p));
                Assert(p.Length == 32 && p[12]==accent.R && p[13]==accent.G && p[14]==accent.B,
                    "Windows Accent must hold the exact song color in slot 3");
                Assert(1.05/(Luminance(p,4)+.05)>=4.5 && (Luminance(p,2)+.05)/.065>=4.5,
                    "Text accent lacks contrast against white or #202020");
                for (int i=1; i<=6; i++)
                    Assert(Luminance(p,i-1) >= Luminance(p,i), "Reversed Windows accent shade");
            }
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(root); }
    }

    private static void RegistryChanges()
    {
        string root=@"Software\Piaoklxt-Regression-"+Guid.NewGuid().ToString("N");
        Func<string,RegistryKey> open=path=>Registry.CurrentUser.CreateSubKey(root+"\\"+path);
        const string personalize=@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        try
        {
            using(var key=open(personalize))key.SetValue("SystemUsesLightTheme",1);
            int notified=0;Action<ThemeChange> notify=_=>notified++;
            ThemeRegistry.Apply(Color.Coral,true,true,false,open,notify);
            ThemeRegistry.Apply(Color.Coral,true,true,false,open,notify);
            Assert(notified==1,"Unchanged DWORD or binary palette caused another broadcast");
            using(var key=open(personalize))Assert((int)key.GetValue("SystemUsesLightTheme")==1 && (int)key.GetValue("AppsUseLightTheme")==1,"Accent forced black taskbar or lost explicit app brightness");
            ThemeRegistry.Apply(Color.Coral,false,true,false,open,notify);
            Assert(notified==2,"Actual brightness change did not notify");
        }
        finally {Registry.CurrentUser.DeleteSubKeyTree(root);}
    }
    private static void SongUpdate()
    {
        string root = @"Software\Piaoklxt-Regression-" + Guid.NewGuid().ToString("N");
        Func<string,RegistryKey> open = path => Registry.CurrentUser.CreateSubKey(root + @"\" + path);
        var changes = new System.Collections.Generic.List<ThemeChange>();
        try
        {
            using var menu = open(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            menu.SetValue("StartColorMenu", 12345, RegistryValueKind.DWord);
            ThemeRegistry.Apply(Color.Coral, true, false, false, open, changes.Add);
            ThemeRegistry.Apply(Color.Teal, true, false, false, open, changes.Add);
            ThemeRegistry.Apply(Color.Teal, true, false, false, open, changes.Add);
            ThemeRegistry.Apply(Color.Teal, false, false, false, open, changes.Add);
            Assert(changes.Count == 3 && changes[0] == ThemeChange.Appearance &&
                changes[1] == ThemeChange.Accent && changes[2] == ThemeChange.Appearance,
                "Automatic accent-only change woke every app or dropped a light/dark change");
            using var accent = open(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            var p = (byte[])accent.GetValue("AccentPalette");
            Assert(menu.GetValue("AccentColorMenu") == null && (int)menu.GetValue("StartColorMenu") == 12345,
                "Song colors wrote the system menu values that stall unrelated applications");
            ThemeRegistry.Apply(Color.Blue, false, true, false, open, changes.Add);
            Assert(menu.GetValue("AccentColorMenu") == null && (int)menu.GetValue("StartColorMenu") == 12345,
                "Colorizing the shell re-enabled blocking per-song menu writes");
            Assert(p[12] == 0 && p[13] == 128 && p[14] == 128, "Optimized update lost the Windows accent");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(root); }
    }

    private static void PlaybackDelivery()
    {
        using var shell = new OrderedReceiver();
        using var other = new OrderedReceiver();
        var roots = new[] { shell.Handle, IntPtr.Zero, shell.Handle };
        ThemeRegistry.DeliverPlayback(ThemeChange.Accent, roots, _ => throw new Exception("Enumerated apps"),
            ThemeRegistry.SendSettings);
        Application.DoEvents();
        Assert(shell.Seen == "ImmersiveColorSet" && other.Seen == "", "Accent caused a theme reload");
        ThemeRegistry.DeliverPlayback(ThemeChange.Appearance, roots, send => { send(shell.Handle); send(other.Handle); },
            ThemeRegistry.SendSettings);
        Application.DoEvents();
        Assert(shell.Seen == "ImmersiveColorSetImmersiveColorSet" && other.Seen == "ImmersiveColorSet",
            "Brightness update was lost or requested a second redraw");

        using var entered = new ManualResetEvent(false);
        using var release = new ManualResetEvent(false);
        using var complete = new ManualResetEvent(false);
        ThemeChange observed = ThemeChange.None;
        var queue = new ThemeNotifications(change =>
        {
            if (!entered.WaitOne(0)) { entered.Set(); release.WaitOne(3000); }
            else { observed = change; complete.Set(); }
        });
        queue.Request(ThemeChange.Accent);
        Assert(entered.WaitOne(1000), "Missing first update");
        queue.Request(ThemeChange.Appearance);
        queue.Request(ThemeChange.Accent);
        release.Set();
        Assert(complete.WaitOne(1500) && observed == ThemeChange.Appearance, "A later accent swallowed brightness");
    }

    private static void TaskbarTransparency()
    {
        using(var panel=new ControlPanelForm(new ThemePreferences{TaskbarColors=true},new ExplorerAppearanceSettings{TaskbarAcrylic=false}))
            Assert(panel.Controls.Find("TaskbarTransparency",true)[0].Enabled,"Independent color transparency is disabled without acrylic");
        using(var owner=new Form{Bounds=new Rectangle(-18000,-18000,500,40),ShowInTaskbar=false})
        {
            Native.ShowWindow(owner.Handle,4);
            using(var manager=new AppearanceSurfaces((h,s)=>h==owner.Handle?SurfaceKind.Taskbar:SurfaceKind.None))
            {
                var field=typeof(AppearanceSurfaces).GetField("surfaces",BindingFlags.NonPublic|BindingFlags.Instance);
                foreach(bool acrylic in new[]{false,true})
                {
                    manager.Configure(new SurfaceAppearanceState(new ThemePreferences{Palette=ThemePalette.Warm},new ExplorerAppearanceSettings{TaskbarAcrylic=acrylic,TaskbarTransparency=100},Color.Coral,true));manager.Tick();
                    var layers=(System.Collections.Generic.Dictionary<IntPtr,TintSurface>)field.GetValue(manager);
                    Assert(!layers.ContainsKey(owner.Handle) && (manager.Background.Flags & 2)==0,"100% transparency leaves a taskbar color layer");
                }
            }
        }
    }
    private sealed class OrderedReceiver : NativeWindow, IDisposable
    {
        internal string Seen = "";
        internal OrderedReceiver() { CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x1A) Seen += Marshal.PtrToStringUni(message.LParam);
            if (message.Msg == 0x31A) Seen += "Theme";
            base.WndProc(ref message);
        }
        public void Dispose() { DestroyHandle(); }
    }
    private static void NotificationOrder()
    {
        using var receiver = new OrderedReceiver();
        Assert(ThemeRegistry.SendSettings(receiver.Handle) == 0 && ThemeRegistry.QueueTheme(receiver.Handle) && receiver.Seen == "ImmersiveColorSet",
            "Settings string lost or second notification still synchronous");
        Application.DoEvents();
        Assert(receiver.Seen == "ImmersiveColorSetTheme", "Queued theme message missing or reordered");
    }

    private sealed class SlowReceiver : NativeWindow
    {
        internal SlowReceiver(){CreateHandle(new CreateParams{Parent=new IntPtr(-3)});}
        protected override void WndProc(ref Message message)
        {
            if(message.Msg==0x1A||message.Msg==0x31A)Thread.Sleep(700);
            if(message.Msg==0x10){DestroyHandle();Application.ExitThread();return;}
            base.WndProc(ref message);
        }
    }
    private static void NativeTimeout()
    {
        using(var ready=new ManualResetEvent(false))
        {
            IntPtr handle=IntPtr.Zero;
            var thread=new Thread(()=>{var receiver=new SlowReceiver();handle=receiver.Handle;ready.Set();Application.Run();GC.KeepAlive(receiver);}){IsBackground=true};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();Assert(ready.WaitOne(1000),"Native receiver unavailable");
            try
            {
                var watch=Stopwatch.StartNew();bool delivered=ThemeRegistry.SendSettings(handle) == 0;
                Assert(ThemeRegistry.QueueTheme(handle), "Could not queue repaint to slow receiver");
                Assert(!delivered && watch.ElapsedMilliseconds<500,"Native theme notification exceeded its recipient deadline");
            }
            finally {Native.PostMessage(handle,0x10,IntPtr.Zero,IntPtr.Zero);thread.Join(2000);}
        }
    }
}
