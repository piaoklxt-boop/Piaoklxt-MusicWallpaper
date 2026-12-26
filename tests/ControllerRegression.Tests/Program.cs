using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows.Forms;
using QQMusicWallpaper;

namespace ControllerRegression.Tests;

internal static class Program
{
    private static int passed;
    private static int failed;
    private static string filter;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--desktop-pin-live")
        { DesktopPinRegression.NativePin(); Console.WriteLine("PASS live Shell pin/unpin on worker"); return 0; }
        string rendererFixture = Environment.GetEnvironmentVariable("QM_TEST_RENDERER_EXIT_EVENT");
        if (args.Length == 0 && rendererFixture != null && Environment.GetEnvironmentVariable("QQMUSIC_WALLPAPER_READY_EVENT") != null)
        {
            using var quit = EventWaitHandle.OpenExisting(rendererFixture);
            return quit.WaitOne(8000) ? 3 : 4;
        }
        if (args.Length > 0 && args[0] == "--direct-media-state")
        { Console.WriteLine(MediaSessionCommands.ReadPlaybackState()); return 0; }
        if (args.Length > 1 && args[0] == "--ordinary-fixture") return BroadThemeRegression.RunFixture(args[1]);
        if (args.Length > 1 && args[0] == "--installed-theme-fixture") return BroadThemeRegression.CheckInstalled(uint.Parse(args[1]));
        if (args.Length > 1 && args[0] == "--explorer-motion-fixture")
            return SurfaceMotionRegression.VerifyExplorer(new IntPtr(long.Parse(args[1])));
        if (args.Length > 0 && args[0] == "--appearance-probe") return AppearanceSurfacesRegression.ProbeLive();
        if (args.Length > 1 && args[0] == "--appearance-fixture") return AppearanceSurfacesRegression.VerifyOfficeFixture(new IntPtr(long.Parse(args[1])));
        if (args.Length > 0 && args[0] == "--netease-probe") return NetEaseRegression.Probe(args);
        filter = args.Length > 0 ? args[0] : null;
        typeof(AppPaths).GetField("LogPath", BindingFlags.Static | BindingFlags.Public)
            .SetValue(null, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "controller-regression.log"));
        Run("Parking audit normal", () => AuditStableParking(0));
        Run("Parking audit minimized", () => AuditStableParking(0x20000000L));
        Run("Parking audit maximized", () => AuditStableParking(0x01000000L));
        Run("Parking audit restore once", AuditMinimizeRecovery);
        NetEaseRegression.Register(Run);
        Run("NetEase stationary drag rechecks the native rail before its single click", NetEaseStationaryDrag);
        Run("NetEase passive restore preserves the tray window after capture", HiddenCaptureRestoresTray);
        Run("Renderer startup yields until ready and recovers on early process exit", RendererExitsBeforeReady);
        Run("Minimized QQ is drawable before capture and minimized again on passive release", MinimizedQQCaptureRestoresPlacement);
        Run("NetEase remembers the native page only for the same returning window", NetEaseHiddenSource);
        Run("comment invocation uses the active launcher from duplicate player bars",
            CommentInvocationUsesActiveLauncher);
        Run("missing comment controls do not dispatch a click", MissingCommentDoesNotClick);
        Run("unchanged source parking preserves the pending refresh deadline",
            RepeatedParkingPreservesRefreshDeadline);
        Run("maximized original style does not repeatedly invalidate parked controls",
            () => DynamicStyleDoesNotInvalidateCache(0x01000000L));
        Run("minimized original style does not repeatedly invalidate parked controls",
            () => DynamicStyleDoesNotInvalidateCache(0x20000000L));
        Run("source movement invalidates cached control mappings", SourceMovementInvalidatesCache);
        Run("source recovery invalidates cached control mappings", SourceRecoveryInvalidatesCache);
        Run("HQ keeps its quality identity after its display name changes to accompaniment", RenamedQualityLauncher);
        Run("the right accompaniment entry remains a separate launcher", RightAccompanimentLauncher);
        Run("visible accompaniment wins over the hidden translation at identical bounds", () => SharedTranslationSlot(false));
        Run("visible translation wins over the hidden accompaniment at identical bounds", () => SharedTranslationSlot(true));
        Run("a hidden translation replaced by accompaniment cannot dispatch", HiddenTranslationDoesNotDispatch);
        Run("a parked translation without a visible replacement remains usable", ParkedTranslationRemainsUsable);
        Run("an untracked offscreen accessory does not turn blank desktop into a control", UntrackedAccessoryIsNotMirrorInput);
        Run("quality duplicate mapping and invocation share the active node", () => DuplicatePopupLauncher(false));
        Run("effects duplicate mapping and invocation share the active node", () => DuplicatePopupLauncher(true));
        Run("popup launcher name is used only when its description is absent", LauncherNameFallback);
        Run("a same-surface menu item cannot replace the launcher", MenuDoesNotReplaceLauncher);
        Run("queued popup action retains its hit snapshot", () => QueuedLauncher(0));
        Run("a newer desktop click cancels a queued popup action", () => QueuedLauncher(1));
        Run("source geometry change cancels a queued popup action", () => QueuedLauncher(2));
        Run("dismissal of More cannot reuse an earlier quality launcher", () => DifferentTransientToggle("更多"));
        Run("dismissal of a playlist cannot reuse an earlier quality launcher", () => DifferentTransientToggle("播放队列"));
        Run("a newer click during native activation cannot publish the old popup", () => CancellationDuringNativeClick(true));
        Run("cancellation during the actual native click cannot publish a popup", () => CancellationDuringNativeClick(false));
        PopupLifecycleRegression.Register(Run);
        InteractionDiagnosticsRegression.Register(Run);
        ProcessIdentityRegression.Register(Run);
        ControlPanelRegression.Register(Run);
        AppearanceRuntimeRegression.Register(Run);
        OperationLogRegression.Register(Run);
        SoftwareSpaceRegression.Register(Run);
        AppearanceSurfacesRegression.Register(Run);
        VividThemeRegression.Register(Run);
        SurfaceMotionRegression.Register(Run);
        BroadThemeRegression.Register(Run);
        QQMusicTintRegression.Register(Run);
        RenderingConflictRegression.Register(Run);
        PlaybackAccentRegression.Register(Run);
        NativeLyricsColorRegression.Register(Run);
        DirectActionRegression.Register(Run);
        DesktopPinRegression.Register(Run);
        Run("software space list items support native double clicks", SemanticDoubleClick);
        Run("generic navigation retains its hit snapshot", () => QueuedNavigation(0));
        Run("generic navigation cancels after another click", () => QueuedNavigation(1));
        Run("generic navigation cancels after source movement", () => QueuedNavigation(2));
        Run("hook exceptions release input and unwind callback state", HookExceptionReleasesInput);
        Run("desktop icon guard never sends synchronous queries on its caller", DesktopIconGuardDoesNotSend);
        Run("desktop file drag never leaks hover to source (left)", () => DesktopFileDragRetainsInput(0x201, 0x202));
        Run("desktop file drag never leaks hover to source (right)", () => DesktopFileDragRetainsInput(0x204, 0x205));
        Run("desktop file drag never leaks hover to source (middle)", () => DesktopFileDragRetainsInput(0x207, 0x208));
        Run("desktop file drag never leaks hover to source (side button)", () => DesktopFileDragRetainsInput(0x20B, 0x20C));
        Run("desktop file drag guard preserves owned seek and native gestures", OwnedPointerGesturesRemainRouted);
        Run("desktop icon cache preserves icons and releases known clear space", DesktopIconCacheRoutesKnownPoints);
        Run("desktop icon cache rejects expired and moved snapshots", DesktopIconCacheRejectsStale);
        Run("desktop icon cache never waits for a scan or publishes a cancelled scan", DesktopIconCacheDoesNotWait);
        Run("desktop icon cache reads real ListView accessibility bounds", DesktopIconCacheReadsListView);
        Run("source ownership mismatch prevents parking and restoration", SourceIdentityMismatch);
        Run("wheel forwarding preserves screen coordinates and reports failure", WheelForwardingReportsFailure);
        // Last: just as in the installed process, shutdown permanently seals the queue.
        Run("shutdown waits for asynchronous accessibility reads and rejects late work", ShutdownReads);
        Console.WriteLine("Controller regressions: " + passed + " passed, " + failed + " failed.");
        if (passed + failed == 0) return 2;
        return failed == 0 ? 0 : 1;
    }

    private static void CommentInvocationUsesActiveLauncher()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle bounds = source.Bounds;
            var oldTarget = new Rectangle(bounds.Left + bounds.Width / 4, bounds.Top + bounds.Height / 2, 50, 30);
            var activeTarget = new Rectangle(bounds.Left + bounds.Width / 8, bounds.Top + bounds.Height * 3 / 4, 50, 30);
            SetField(controller, "qqAccessibilitySnapshot", new AccessibleTreeSnapshot(new[]
            {
                new AccessibleNodeSnapshot("评论999+", "评论", "", 43, false, 6, oldTarget),
                new AccessibleNodeSnapshot("评论999+", "评论", "", 43, false, 5, activeTarget)
            }));
            bool sent = (bool)Invoke(controller, "TryInvokeQQControl", (object)new string[] { "评论", "Comments" });
            Application.DoEvents();
            Assert(sent, "The semantic comment action was not dispatched.");
            Assert(source.Clicks.Count == 1, "Expected one posted button-down message.");
            Point expected = new Point(activeTarget.Left - bounds.Left + activeTarget.Width / 2,
                activeTarget.Top - bounds.Top + activeTarget.Height / 2);
            Assert(source.Clicks[0] == expected,
                "The production invocation clicked the stale player bar instead of the active launcher.");
        }
    }

    private static void HookExceptionReleasesInput()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            // A missing payload deterministically fails inside the real event
            // processor; no global hook or real desktop event is installed.
            IntPtr result = (IntPtr)Invoke(controller, "MouseHookCallback", 0,
                new IntPtr(0x201), IntPtr.Zero);
            Assert(result == IntPtr.Zero, "A failed event must pass to the next hook.");
            Assert((int)GetField(controller, "activeMouseHookCallbacks") == 0,
                "Callback accounting leaked after failure.");
            Assert((int)GetField(controller, "mouseHookStage") == 0,
                "Callback stage was not reset.");
            Assert(GetField(controller, "pendingMouseHookException") is Exception,
                "The callback must retain the failure for deferred diagnostics.");
            Invoke(controller, "MouseHookCallback", -1, IntPtr.Zero, IntPtr.Zero);
            Assert((int)GetField(controller, "activeMouseHookCallbacks") == 0,
                "A callback after the failure did not complete.");
        }
    }

    private static void DesktopIconGuardDoesNotSend()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            bool protectedPoint = (bool)Invoke(controller, "IsDesktopIconAt", source.Handle,
                source.Bounds.Location);
            Assert(source.IconQueries == 0, "The hook-side guard sent LVM_HITTEST synchronously.");
            Assert(protectedPoint, "Unknown icon ownership must retain Explorer input.");
        }
    }

    private static void DesktopFileDragRetainsInput(uint down, uint up)
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            SetField(controller, "volumeControlAreas", new Rectangle[0]);
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Point start = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
            Point end = new Point(start.X + 40, start.Y + 40);
            // Feed the real hook processor without installing a hook or injecting
            // system input. Only the owned offscreen source can receive messages.
            // A null icon snapshot conservatively leaves the press with Explorer.
            DispatchFixturePointer(controller, 0x200, start);
            Application.DoEvents();
            Assert(source.PointerMoves == 1, "Idle hover did not reach the owned source fixture.");
            DispatchFixturePointer(controller, down, start);
            DispatchFixturePointer(controller, 0x200, end);
            Application.DoEvents();
            Assert(source.PointerMoves == 1 && source.Clicks.Count == 0,
                "Explorer-owned file drag forwarded hover into the source player.");
            DispatchFixturePointer(controller, up, end);
            DispatchFixturePointer(controller, 0x200, end);
            Application.DoEvents();
            Assert(source.PointerMoves == 2, "Idle hover did not resume after file drag release.");
        }
    }

    private static void OwnedPointerGesturesRemainRouted()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Point point = new Point(work.Left + 100, work.Top + 100);
            DispatchFixturePointer(controller, 0x201, point);
            SetField(controller, "interactionActive", true);
            SetField(controller, "progressSeekActive", true);
            DispatchFixturePointer(controller, 0x200, point);
            Assert((Point)GetField(controller, "pendingProgressSeekPoint") == point,
                "The desktop drag guard blocked an owned seek gesture.");
            SetField(controller, "progressSeekActive", false);
            SetField(controller, "interactionTarget", source.Handle);
            DispatchFixturePointer(controller, 0x200, point, true);
            Application.DoEvents();
            Assert(source.PointerMoves == 1, "The desktop drag guard blocked owned native pointer delivery.");
            DispatchFixturePointer(controller, 0x202, point, true);
            Assert(!(bool)GetField(controller, "interactionActive"), "Native gesture did not release.");
        }
    }

    internal static void DispatchFixturePointer(WallpaperContext controller, uint message, Point point, bool consumed = false)
    {
        var data = new Native.MSLLHOOKSTRUCT { pt = new Native.POINT { X = point.X, Y = point.Y } };
        IntPtr buffer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Native.MSLLHOOKSTRUCT)));
        try
        {
            IntPtr surface = Native.GetAncestor(Native.WindowFromPoint(data.pt), 2u);
            Assert(surface != IntPtr.Zero, "Fixture needs an existing screen surface for read-only hit testing.");
            SetField(controller, "desktopRootWindow", surface);
            SetField(controller, "lastHoverForwarded", DateTime.MinValue);
            Marshal.StructureToPtr(data, buffer, false);
            Assert((IntPtr)Invoke(controller, "ProcessMouseHookEvent", 0, new IntPtr(message), buffer) == new IntPtr(consumed ? 1 : 0),
                "Pointer event ownership changed.");
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static void MinimizedQQCaptureRestoresPlacement()
    {
        using var source = new TestSourceWindow();
        var controller = CreateController(source);
        Native.ShowWindow(source.Handle, 7);
        Assert(Native.IsIconic(source.Handle), "Fixture did not minimize.");
        Assert((bool)Invoke(controller, "PrepareCaptureSource", source.Handle, null),
            "Minimized QQ capture was not prepared.");
        Assert(!Native.IsIconic(source.Handle), "WGC must receive a restored QQ window before startup.");
        Invoke(controller, "RestoreSourceState", false);
        Assert(Native.IsIconic(source.Handle), "Switching away lost the player's minimized state.");
        Assert((bool)Invoke(controller, "PrepareCaptureSource", source.Handle, null), "Second capture failed");
        Invoke(controller, "RestoreSourceState", true);
        Assert(!Native.IsIconic(source.Handle) && source.Bounds.Left > -31000, "Explicit restore replayed minimized coordinates");
    }

    private static void HiddenCaptureRestoresTray()
    {
        using var source = new TestSourceWindow();
        var controller = CreateController(source);
        SetField(controller, "selectedPlayer", WallpaperPlayer.NetEase);
        Native.ShowWindow(source.Handle, 0);
        Native.GetWindowThreadProcessId(source.Handle, out uint pid);
        var page = new NetEasePage { Window = source.Handle, ProcessId = pid, Hidden = true, HasSongPage = true };
        page.Controls[NetEaseControl.Lyrics] = source.Bounds;
        Assert((bool)Invoke(controller, "PrepareCaptureSource", source.Handle, page), "Hidden lyrics could not attach.");
        Assert(Native.IsWindowVisible(source.Handle), "Fixture was not revealed.");
        Invoke(controller, "RestoreSourceState", false);
        Assert(!Native.IsWindowVisible(source.Handle), "Passive restore exposed a tray-hidden player.");
        Native.ShowWindow(source.Handle, 4);
        Invoke(controller, "CaptureSourceState");
        Invoke(controller, "RestoreSourceState", false);
        Assert(Native.IsWindowVisible(source.Handle), "A visible player was hidden on passive restore.");
    }

    private static void RendererExitsBeforeReady()
    {
        using var source = new TestSourceWindow();
        var controller = CreateController(source);
        SetField(controller, "embedded", false);
        Invoke(controller, "CaptureSourceState");
        var name = "Local\\QMRendererExit-" + Guid.NewGuid().ToString("N");
        using var quit = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        using var timer = new System.Windows.Forms.Timer();
        SetField(controller, "timer", timer);
        SetField(controller, "rendererPath", Application.ExecutablePath);
        string original = Environment.GetEnvironmentVariable("QM_TEST_RENDERER_EXIT_EVENT");
        try
        {
            Environment.SetEnvironmentVariable("QM_TEST_RENDERER_EXIT_EVENT", name);
            var elapsed = Stopwatch.StartNew();
            Invoke(controller, "StartRenderer");
            var child = (Process)GetField(controller, "rendererProcess");
            Invoke(controller, "MaintainWallpaper");
            Assert(elapsed.ElapsedMilliseconds < 1500 && GetField(controller, "rendererReady") != null && child != null,
                "Waiting for the first frame blocked the controller.");
            quit.Set();
            Assert(child.WaitForExit(4000), "The fixture renderer did not exit.");
            Invoke(controller, "MaintainWallpaper");
            Assert(GetField(controller, "rendererReady") == null && GetField(controller, "rendererProcess") == null &&
                !(bool)GetField(controller, "sourceStateCaptured") && (DateTime)GetField(controller, "nextEmbedAttempt") > DateTime.UtcNow,
                "Renderer exit did not promptly release the source and schedule a retry.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("QM_TEST_RENDERER_EXIT_EVENT", original);
            quit.Set();
            if (GetField(controller, "rendererProcess") != null) Invoke(controller, "StopRenderer");
        }
    }

    private static void SourceIdentityMismatch()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            SetField(controller, "qqWindowProcessId", uint.MaxValue);
            Rectangle before = source.Bounds;
            long style = Native.GetWindowLongPtr(source.Handle, -16).ToInt64();
            Assert(!(bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"),
                "A cached HWND belonging to a different PID was parked.");
            Invoke(controller, "RestoreSourceState", false);
            Assert(source.Bounds == before && Native.GetWindowLongPtr(source.Handle, -16).ToInt64() == style,
                "A different process's window was modified.");
        }
    }

    private static void WheelForwardingReportsFailure()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle work = new Rectangle(0, 0, 1000, 800);
            Assert((bool)Invoke(controller, "ForwardWheelToSource", new Point(500, 400), work, (short)-120),
                "Valid wheel delivery failed.");
            Application.DoEvents();
            var expected = new Point(source.Bounds.Left + source.Bounds.Width / 2,
                source.Bounds.Top + source.Bounds.Height / 2);
            Assert(source.Wheels.Count == 1 && source.Wheels[0] == expected && source.WheelDelta == -120,
                "Wheel coordinates or signed delta changed.");
            Assert(!(bool)Invoke(controller, "ForwardWheelToSource", Point.Empty, Rectangle.Empty, (short)120),
                "Invalid mapping was reported as delivered.");
            Assert(!(bool)Invoke(controller, "ForwardWheelToWindow", IntPtr.Zero, Point.Empty, (short)120),
                "Missing popup was reported as delivered.");
            SetField(controller, "qqWindowProcessId", uint.MaxValue);
            Assert(!(bool)Invoke(controller, "ForwardWheelToSource", Point.Empty, work, (short)120),
                "Stale source ownership was reported as delivered.");
            Application.DoEvents();
            Assert(source.Wheels.Count == 1, "A failed wheel route still posted input.");
        }
    }

    private static void ShutdownReads()
    {
        using var started = new ManualResetEvent(false);
        using var release = new ManualResetEvent(false);
        using var late = new ManualResetEvent(false);
        var probe = new LyricsPageProbe(_ => { started.Set(); release.WaitOne(3000); return true; });
        probe.Check(new IntPtr(1));
        if (!started.WaitOne(1500)) throw new Exception("Read did not start");
        try
        {
            probe.Check(IntPtr.Zero);
            if (AccessibilityWork.Current.Shutdown(40))
                throw new Exception("Exit proceeded while the invalidated provider was inside its read");
        }
        finally { release.Set(); }
        if (!AccessibilityWork.Current.Shutdown(2000)) throw new Exception("Read did not drain");
        new LyricsPageProbe(_ => { late.Set(); return true; }).Check(new IntPtr(2));
        if (late.WaitOne(120)) throw new Exception("Late provider started during shutdown");
    }

    private static void DesktopIconCacheRoutesKnownPoints()
    {
        using (var source = new TestSourceWindow())
        using (var other = new TestSourceWindow())
        {
            Rectangle icon = new Rectangle(source.Bounds.Left + 10, source.Bounds.Top + 10, 40, 40);
            Point blank = new Point(icon.Right + 20, icon.Bottom + 20);
            using (var cache = new DesktopIconCache(hwnd => new[] { icon }, false))
            {
                var controller = CreateController(source);
                SetField(controller, "desktopIcons", cache);
                cache.RequestRefresh(source.Handle);
                WaitFor(() => !cache.ProtectsPoint(source.Handle, blank));
                Assert((bool)Invoke(controller, "IsDesktopIconAt", source.Handle, icon.Location), "Icon lost ownership.");
                Assert(!(bool)Invoke(controller, "IsDesktopIconAt", source.Handle, blank), "Clear space was blocked.");
                Assert(cache.ProtectsPoint(other.Handle, blank), "Snapshot accepted a replacement window.");
                cache.Invalidate();
                Assert(cache.ProtectsPoint(source.Handle, blank), "Invalidated data still routed input.");
            }
        }
    }

    private static void DesktopIconCacheRejectsStale()
    {
        using (var source = new TestSourceWindow())
        using (var cache = new DesktopIconCache(hwnd => new Rectangle[0], false))
        {
            Point blank = source.Bounds.Location;
            cache.RequestRefresh(source.Handle);
            WaitFor(() => !cache.ProtectsPoint(source.Handle, blank));
            object snapshot = typeof(DesktopIconCache).GetField("snapshot", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cache);
            var expiry = snapshot.GetType().GetField("Expires", BindingFlags.Instance | BindingFlags.NonPublic);
            expiry.SetValue(snapshot, DateTime.UtcNow.AddSeconds(-1).Ticks);
            Assert(cache.ProtectsPoint(source.Handle, blank), "Expired data still routed input.");
            expiry.SetValue(snapshot, DateTime.UtcNow.AddSeconds(2).Ticks);
            Rectangle bounds = source.Bounds;
            Native.SetWindowPos(source.Handle, IntPtr.Zero, bounds.Left - 10, bounds.Top,
                bounds.Width, bounds.Height, 0x14u);
            Assert(cache.ProtectsPoint(source.Handle, blank), "Moved-window data still routed input.");
        }
    }

    private static void DesktopIconCacheDoesNotWait()
    {
        using (var source = new TestSourceWindow())
        using (var entered = new ManualResetEvent(false))
        using (var release = new ManualResetEvent(false))
        {
            int captures = 0;
            using (var cache = new DesktopIconCache(hwnd =>
            {
                Interlocked.Increment(ref captures);
                entered.Set();
                release.WaitOne(3000);
                return new Rectangle[0];
            }, false))
            {
                try
                {
                    cache.RequestRefresh(source.Handle);
                    Assert(entered.WaitOne(2000), "Background scan did not start.");
                    for (int i = 0; i < 100; i++)
                    {
                        cache.RequestRefresh(source.Handle);
                        Assert(cache.ProtectsPoint(source.Handle, source.Bounds.Location), "Unknown data routed input.");
                    }
                    Assert(captures == 1, "Concurrent scans were queued.");
                    cache.Invalidate();
                }
                finally { release.Set(); }
                WaitFor(() => (int)typeof(DesktopIconCache).GetField("scanning", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cache) == 0);
                Assert(cache.ProtectsPoint(source.Handle, source.Bounds.Location), "Cancelled scan was published.");
            }
        }
    }

    private static void DesktopIconCacheReadsListView()
    {
        using (var source = new TestSourceWindow())
        using (var list = new ListView { View = View.LargeIcon, Size = new Size(400, 400) })
        {
            Native.SetParent(list.Handle, source.Handle);
            list.Items.Add("First fixture icon");
            list.Items.Add("Second fixture icon");
            Rectangle[] icons = DesktopIconCache.Capture(list.Handle);
            Assert(icons != null && icons.Length == 2, "Actual ListView MSAA did not yield both icons.");
            foreach (Rectangle icon in icons)
                Assert(icon.Width > 0 && icon.Height > 0 && source.Bounds.IntersectsWith(icon),
                    "Icon location was not in the fixture's screen space.");
            var hiddenEditor = new NativeWindow();
            try
            {
                hiddenEditor.CreateHandle(new CreateParams { ClassName = "Edit", Parent = list.Handle,
                    Style = 0x40000000, Width = 0, Height = 0 });
                icons = DesktopIconCache.Capture(list.Handle);
                Assert(icons != null && icons.Length == 2, "A hidden editor invalidated the icon snapshot.");
            }
            finally { hiddenEditor.DestroyHandle(); }
        }
    }

    private static void WaitFor(Func<bool> ready)
    {
        var timer = Stopwatch.StartNew();
        while (!ready() && timer.ElapsedMilliseconds < 3000)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Assert(ready(), "Timed out waiting for the background fixture.");
    }

    private static void MissingCommentDoesNotClick()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            SetField(controller, "qqAccessibilitySnapshot",
                new AccessibleTreeSnapshot(new AccessibleNodeSnapshot[0]));
            bool sent = (bool)Invoke(controller, "TryInvokeQQControl", (object)new string[] { "评论", "Comments" });
            Application.DoEvents();
            Assert(!sent && source.Clicks.Count == 0, "A missing launcher must not use a fallback click.");
        }
    }

    private static void AuditStableParking(long state)
    {
        using var source = new TestSourceWindow();
        var controller = CreateController(source);
        SetField(controller, "originalStyle", (long)GetField(controller, "originalStyle") | state);
        Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "initial park");
        source.Styles = source.Positions = source.Sizes = 0;
        for (int i = 0; i < 10; i++)
            Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "repeat park");
        Console.WriteLine($"state={state:X} styles={source.Styles} positions={source.Positions} sizes={source.Sizes}");
        Assert(source.Styles == 0 && source.Positions == 0 && source.Sizes == 0, "Repeated writes at rest");
    }

    private static void AuditMinimizeRecovery()
    {
        using var source = new TestSourceWindow();
        var controller = CreateController(source);
        Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "initial park");
        Native.ShowWindow(source.Handle, 7);
        Assert(Native.IsIconic(source.Handle), "Expected minimized source");
        source.Styles = source.Positions = source.Sizes = 0;
        SetField(controller, "interactionActive", true);
        Assert((bool)Invoke(controller, "MaintainMinimizedSource", 100), "minimize tick fell through");
        Assert(!(bool)GetField(controller, "interactionActive"), "stale interaction retained");
        Invoke(controller, "RefreshInteractiveAreasIfDue");
        Assert((bool)Invoke(controller, "MaintainMinimizedSource", 300) && Native.IsIconic(source.Handle)
            && source.Styles == 0 && source.Positions == 0 && source.Sizes == 0 &&
            (int)GetField(controller, "accessibilityRefreshRunning") == 0, "Touched a minimizing source");
        Assert((bool)Invoke(controller, "MaintainMinimizedSource", 850), "failed to handle minimized source");
        Assert(!Native.IsIconic(source.Handle) && Native.IsWindowVisible(source.Handle), "still minimized");
        source.Styles = source.Positions = source.Sizes = 0;
        Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "repeat park");
        Assert(source.Styles == 0 && source.Positions == 0, "Repeated writes after restore");
    }

    private static void RepeatedParkingPreservesRefreshDeadline()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "Initial parking failed.");
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            SetField(controller, "nextAccessibilityRefresh", deadline);
            for (int tick = 0; tick < 3; tick++)
                Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "Repeated parking failed.");
            Assert((DateTime)GetField(controller, "nextAccessibilityRefresh") == deadline,
                "Routine parking cleared the pending five-second accessibility refresh deadline.");
        }
    }

    private static void SourceMovementInvalidatesCache()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "Initial parking failed.");
            Rectangle bounds = source.Bounds;
            Native.SetWindowPos(source.Handle, IntPtr.Zero, bounds.Left - 10, bounds.Top,
                bounds.Width, bounds.Height, 0x14u);
            SetField(controller, "nextAccessibilityRefresh", DateTime.UtcNow.AddSeconds(5));
            Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "Recovery parking failed.");
            Assert((DateTime)GetField(controller, "nextAccessibilityRefresh") == DateTime.MinValue,
                "Moving the source must invalidate old control mappings.");
        }
    }

    private static void DynamicStyleDoesNotInvalidateCache(long originalState)
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            long originalStyle = (long)GetField(controller, "originalStyle") | originalState;
            SetField(controller, "originalStyle", originalStyle);
            Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "Initial parking failed.");
            long firstStyle = Native.GetWindowLongPtr(source.Handle, -16).ToInt64();
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            SetField(controller, "nextAccessibilityRefresh", deadline);
            Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "Repeated parking failed.");
            long finalStyle = Native.GetWindowLongPtr(source.Handle, -16).ToInt64();
            Assert((DateTime)GetField(controller, "nextAccessibilityRefresh") == deadline,
                "A normalized window state cleared the deadline: original=0x" + originalStyle.ToString("X") +
                ", first=0x" + firstStyle.ToString("X") + ", final=0x" + finalStyle.ToString("X") + ".");
        }
    }

    private static void SourceRecoveryInvalidatesCache()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "Initial parking failed.");
            Native.ShowWindow(source.Handle, 0);
            SetField(controller, "nextAccessibilityRefresh", DateTime.UtcNow.AddSeconds(5));
            Assert((bool)Invoke(controller, "KeepSourceMaximizedBehindDesktop"), "Hidden-source recovery failed.");
            Assert((DateTime)GetField(controller, "nextAccessibilityRefresh") == DateTime.MinValue,
                "Recovering a hidden source must invalidate cached controls.");
        }
    }

    private static WallpaperContext CreateController(TestSourceWindow source)
    {
        // Do not run the application constructor: it would install hooks, start QQ
        // Music, create a tray icon and change the theme. Only our own HWND is used.
        var controller = (WallpaperContext)FormatterServices.GetUninitializedObject(typeof(WallpaperContext));
        GC.SuppressFinalize(controller);
        SetField(controller, "qqWindow", source.Handle);
        Native.GetWindowThreadProcessId(source.Handle, out uint sourcePid);
        SetField(controller, "qqWindowProcessIdSource", source.Handle);
        SetField(controller, "qqWindowProcessId", sourcePid);
        SetField(controller, "enabled", true);
        SetField(controller, "embedded", true);
        SetField(controller, "activeTransientToggleDescriptions", new string[0]);
        SetField(controller, "originalStyle", Native.GetWindowLongPtr(source.Handle, -16).ToInt64() | 0x10000000L);
        SetField(controller, "originalExStyle", Native.GetWindowLongPtr(source.Handle, -20).ToInt64());
        return controller;
    }

    private static void RenamedQualityLauncher()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle quality = LauncherBounds(source, false);
            Rectangle right = new Rectangle(source.Bounds.Right - 48, source.Bounds.Bottom - 131, 24, 24);
            var snapshot = new AccessibleTreeSnapshot(new[]
            {
                Node("伴唱", "切换品质", 5, quality), Node("勃", "伴唱", 3, right)
            });
            PopupLauncherMap map = MapAt(controller, source, snapshot, quality);
            Assert(map != null && map.Action == DesktopSpecialAction.ClickQuality,
                "The HQ display name stole the stable quality description.");
            AssertPopupClick(controller, source, map, quality);
        }
    }

    private static void RightAccompanimentLauncher()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle right = new Rectangle(source.Bounds.Right - 48, source.Bounds.Bottom - 131, 24, 24);
            var snapshot = new AccessibleTreeSnapshot(new[]
            {
                Node("伴唱", "切换品质", 5, LauncherBounds(source, false)), Node("勃", "伴唱", 3, right)
            });
            PopupLauncherMap map = MapAt(controller, source, snapshot, right);
            Assert(map != null && map.Action == DesktopSpecialAction.ClickAccompaniment,
                "The right accompaniment entry lost its identity.");
            AssertPopupClick(controller, source, map, right);
        }
    }

    private static AccessibleTreeSnapshot SharedSlotSnapshot(Rectangle slot, bool translationVisible)
    {
        return new AccessibleTreeSnapshot(new[] {
            new AccessibleNodeSnapshot("", "翻译歌词", "", 43, !translationVisible, 3, slot),
            new AccessibleNodeSnapshot("", "伴唱", "", 43, translationVisible, 3, slot)
        });
    }

    private static void SharedTranslationSlot(bool translationVisible)
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle slot = new Rectangle(source.Bounds.Right - 48, source.Bounds.Bottom - 131, 24, 24);
            var snapshot = SharedSlotSnapshot(slot, translationVisible);
            PopupLauncherMap map = MapAt(controller, source, snapshot, slot);
            Native.GetWindowRect(source.Handle, out var rect);
            var mapped = (Rectangle[])typeof(WallpaperContext).GetMethod("GetMappedControlCandidates",
                BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] {
                    snapshot, rect, new Rectangle(Point.Empty, source.Bounds.Size), true,
                    new[] { "翻译歌词", "Translation lyrics" } });
            SetField(controller, "lyricTranslationControlAreas", mapped);
            bool translation = (bool)Invoke(controller, "IsLyricTranslationPoint", LocalCenter(source, slot));
            var action = DesktopInputPolicy.ResolveSpecialAction(false, false, false, translation,
                map != null && map.Action == DesktopSpecialAction.ClickAccompaniment, false, false, false, false);
            Assert(action == (translationVisible ? DesktopSpecialAction.ClickLyricTranslation : DesktopSpecialAction.ClickAccompaniment),
                "The hidden occupant stole the shared translation/accompaniment slot: " + action);
            Assert(!translationVisible || map == null, "Hidden accompaniment remained an active launcher.");
            if (!translationVisible) AssertPopupClick(controller, source, map, slot);
            else
            {
                Assert((bool)Invoke(controller, "TryInvokeQQControl", (object)new[] { "翻译歌词" }),
                    "Visible translation could not dispatch.");
                Application.DoEvents();
                Assert(source.Clicks.Count == 1 && source.Clicks[0] == LocalCenter(source, slot),
                    "Translation invocation used a different control than hit testing.");
            }
        }
    }

    private static void HiddenTranslationDoesNotDispatch()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            SetField(controller, "qqAccessibilitySnapshot", SharedSlotSnapshot(LauncherBounds(source, false), false));
            bool invoked = (bool)Invoke(controller, "TryInvokeQQControl", (object)new[] { "翻译歌词", "Translation lyrics" });
            Application.DoEvents();
            Assert(!invoked && source.Clicks.Count == 0, "The hidden translation dispatched to accompaniment's shared location.");
        }
    }

    private static void ParkedTranslationRemainsUsable()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle slot = LauncherBounds(source, false);
            var snapshot = new AccessibleTreeSnapshot(new[] {
                new AccessibleNodeSnapshot("", "翻译歌词", "", 43, true, 3, slot) });
            SetField(controller, "qqAccessibilitySnapshot", snapshot);
            Assert(snapshot.GetControlBounds("翻译歌词", source.Bounds, true).Length == 1,
                "Parking alone removed translation's hit bounds.");
            Assert((bool)Invoke(controller, "TryInvokeQQControl", (object)new[] { "翻译歌词" }),
                "Parking alone disabled translation dispatch.");
            Application.DoEvents();
            Assert(source.Clicks.Count == 1, "The hidden fallback did not dispatch exactly once.");
        }
    }

    private static void UntrackedAccessoryIsNotMirrorInput()
    {
        using (var source = new TestSourceWindow())
        using (var accessory = new TestSourceWindow())
        {
            var controller = CreateController(source);
            foreach (var field in typeof(WallpaperContext).GetFields(BindingFlags.NonPublic | BindingFlags.Instance))
                if (field.FieldType == typeof(Rectangle[])) field.SetValue(controller, new Rectangle[0]);
            Native.SetWindowPos(accessory.Handle, IntPtr.Zero, source.Bounds.Left + 400,
                source.Bounds.Top + 200, 414, 360, 0x54u);
            Native.GetWindowRect(source.Handle, out var rect);
            var snapshot = new AccessibleTreeSnapshot(new[] { Node("button", "button", 3,
                new Rectangle(source.Bounds.Left + 10, source.Bounds.Top + 10, 24, 24)) });
            var areas = (Rectangle[])Invoke(controller, "GetQQInteractiveAreas", snapshot, rect,
                new Rectangle(Point.Empty, source.Bounds.Size));
            SetField(controller, "qqInteractiveAreas", areas);
            Assert(!(bool)Invoke(controller, "IsQQInteractionPoint", new Point(600, 350)),
                "An offscreen top-level window projected a fake control onto blank desktop.");
            Assert((bool)Invoke(controller, "IsQQInteractionPoint", new Point(20, 20)),
                "A real source control lost its mirror input area.");
        }
    }

    private static void DuplicatePopupLauncher(bool effects)
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle active = LauncherBounds(source, effects);
            Rectangle old = active; old.Offset(-12, -12);
            string description = effects ? "音效" : "切换品质";
            var snapshot = new AccessibleTreeSnapshot(new[]
            {
                Node(effects ? "剰" : "HQ", description, 6, old),
                Node(effects ? "剰" : "HQ", description, 5, active)
            });
            PopupLauncherMap map = MapAt(controller, source, snapshot, active);
            Assert(map != null && map.Target.Bounds == active, "A deeper stale bar replaced the active launcher.");
            AssertPopupClick(controller, source, map, active);
            source.Clicks.Clear();
            Assert((bool)Invoke(controller, "TryInvokeQQControl", (object)new[] { description }),
                "The alias-based invocation failed.");
            Application.DoEvents();
            Assert(source.Clicks.Count == 1 && source.Clicks[0] == LocalCenter(source, active),
                "Alias-based invocation selected a different duplicate than the hit map.");
        }
    }

    private static void LauncherNameFallback()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle target = LauncherBounds(source, true);
            PopupLauncherMap map = MapAt(controller, source,
                new AccessibleTreeSnapshot(new[] { Node("音效", "", 5, target) }), target);
            Assert(map != null && map.Action == DesktopSpecialAction.ClickSoundEffects,
                "An absent description must allow the semantic name fallback.");
            AssertPopupClick(controller, source, map, target);
            map = MapAt(controller, source,
                new AccessibleTreeSnapshot(new[] { Node("音效", "其他功能", 5, target) }), target);
            Assert(map == null, "A display name overrode a different stable description.");
        }
    }

    private static void MenuDoesNotReplaceLauncher()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle target = LauncherBounds(source, true);
            Rectangle menu = new Rectangle(target.Left - 100, target.Bottom + 1, 80, 20);
            var snapshot = new AccessibleTreeSnapshot(new[]
            {
                Node("剰", "音效", 5, target),
                new AccessibleNodeSnapshot("音效", "音效", "", 12, false, 10, menu)
            });
            PopupLauncherMap map = MapAt(controller, source, snapshot, target);
            AssertPopupClick(controller, source, map, target);
        }
    }

    private static void QueuedLauncher(int change)
    {
        using (var source = new TestSourceWindow())
        using (var dispatchWindow = (Form)Activator.CreateInstance(
            typeof(WallpaperContext).GetNestedType("HiddenWindow", BindingFlags.NonPublic),
            new object[] { (Action)(() => { }) }))
        {
            IntPtr dispatchHandle = dispatchWindow.Handle;
            var controller = CreateController(source);
            SetField(controller, "window", dispatchWindow);
            Rectangle active = LauncherBounds(source, false);
            var snapshot = new AccessibleTreeSnapshot(new[] { Node("伴唱", "切换品质", 5, active) });
            PopupLauncherMap map = MapAt(controller, source, snapshot, active);
            Invoke(controller, "QueueAccessibleControlAction", "Audio quality",
                new Rectangle(Point.Empty, source.Bounds.Size), new[] { "切换品质", "Change quality" }, false, map);
            Rectangle replacement = active; replacement.Offset(-100, -100);
            SetField(controller, "qqAccessibilitySnapshot", new AccessibleTreeSnapshot(new[]
                { Node("HQ", "切换品质", 7, replacement) }));
            if (change == 1) SetField(controller, "desktopClickSequence", 1L);
            if (change == 2)
                Native.SetWindowPos(source.Handle, IntPtr.Zero, source.Bounds.Left - 10,
                    source.Bounds.Top, source.Bounds.Width, source.Bounds.Height, 0x14u);
            Application.DoEvents();
            Assert(change == 0 ? source.Clicks.Count == 1 && source.Clicks[0] == LocalCenter(source, active)
                : source.Clicks.Count == 0, "A queued action used a substituted snapshot or outlived its click/geometry.");
        }
    }

    private static void SemanticDoubleClick()
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            var target = new AccessibleNodeSnapshot("Row", "", "", 34, false, 9,
                new Rectangle(source.Bounds.Left + 30, source.Bounds.Top + 130, 100, 30));
            Assert((bool)Invoke(controller, "PostSemanticClick", target), "First list click failed.");
            SetField(controller, "desktopClickSequence", 1L);
            Assert((bool)Invoke(controller, "PostSemanticClick", target), "Second list click failed.");
            Application.DoEvents();
            Assert(source.Clicks.Count == 1 && source.DoubleClicks == 1, "Two list clicks were not delivered as native click/double-click.");
        }
    }

    private static void QueuedNavigation(int change)
    {
        using (var source = new TestSourceWindow())
        using (var dispatchWindow = (Form)Activator.CreateInstance(
            typeof(WallpaperContext).GetNestedType("HiddenWindow", BindingFlags.NonPublic),
            new object[] { (Action)(() => { }) }))
        {
            IntPtr handle = dispatchWindow.Handle;
            var controller = CreateController(source);
            SetField(controller, "window", dispatchWindow);
            Rectangle active = new Rectangle(source.Bounds.Left + 20, source.Bounds.Top + 130, 160, 40);
            var snapshot = new AccessibleTreeSnapshot(new[] { new AccessibleNodeSnapshot("推荐", "", "", 16, false, 20, active) });
            SetField(controller, "qqAccessibilitySnapshot", snapshot);
            Invoke(controller, "QueueAccessiblePointAction", LocalCenter(source, active), new Rectangle(Point.Empty, source.Bounds.Size));
            SetField(controller, "qqAccessibilitySnapshot", new AccessibleTreeSnapshot(new AccessibleNodeSnapshot[0]));
            if (change == 1) SetField(controller, "desktopClickSequence", 1L);
            if (change == 2) Native.SetWindowPos(source.Handle, IntPtr.Zero, source.Bounds.Left - 10,
                source.Bounds.Top, source.Bounds.Width, source.Bounds.Height, 0x14u);
            Application.DoEvents();
            Assert(change == 0 ? source.Clicks.Count == 1 && source.Clicks[0] == LocalCenter(source, active) : source.Clicks.Count == 0,
                "Generic navigation lost its semantic hit identity or invoked after cancellation.");
            SetField(controller, "exiting", true);
        }
    }

    private static void DifferentTransientToggle(string description)
    {
        using (var source = new TestSourceWindow())
        {
            var controller = CreateController(source);
            Rectangle quality = LauncherBounds(source, false);
            PopupLauncherMap oldMap = MapAt(controller, source,
                new AccessibleTreeSnapshot(new[] { Node("HQ", "切换品质", 5, quality) }), quality);
            Rectangle target = quality; target.Offset(-100, -100);
            SetField(controller, "qqAccessibilitySnapshot", new AccessibleTreeSnapshot(new[]
                { Node(description, description, 5, target) }));
            Assert((bool)Invoke(controller, "TryInvokeTransientToggle", new[] { description }, oldMap),
                "The current transient entry could not be dismissed.");
            Application.DoEvents();
            Assert(source.Clicks.Count == 1 && source.Clicks[0] == LocalCenter(source, target),
                "The previous popup launcher was reused to dismiss a different control.");
        }
    }

    private static void CancellationDuringNativeClick(bool advanceClick)
    {
        TestSourceWindow source = null;
        Exception workerError = null;
        using (var ready = new ManualResetEvent(false))
        using (var clicked = new ManualResetEvent(false))
        using (var dispatchWindow = (Form)Activator.CreateInstance(
            typeof(WallpaperContext).GetNestedType("HiddenWindow", BindingFlags.NonPublic),
            new object[] { (Action)(() => { }) }))
        {
            var worker = new Thread(() =>
            {
                try
                {
                    using (var fixture = new TestSourceWindow())
                    {
                        source = fixture;
                        ready.Set();
                        Application.Run();
                    }
                }
                catch (Exception error) { workerError = error; ready.Set(); }
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            Assert(ready.WaitOne(2000) && source != null && workerError == null,
                "The independent fixture message thread did not start.");
            try
            {
                IntPtr dispatchHandle = dispatchWindow.Handle;
                var controller = CreateController(source);
                SetField(controller, "window", dispatchWindow);
                Rectangle quality = LauncherBounds(source, false);
                PopupLauncherMap map = MapAt(controller, source,
                    new AccessibleTreeSnapshot(new[] { Node("HQ", "切换品质", 5, quality) }), quality);
                source.OnButtonDown = () =>
                {
                    if (advanceClick) SetField(controller, "desktopClickSequence", 1L);
                    Invoke(controller, "CancelPendingQQPopupPresentation");
                    clicked.Set();
                };
                Invoke(controller, "QueueAccessibleControlAction", "Audio quality",
                    new Rectangle(Point.Empty, source.Bounds.Size), new[] { "切换品质" }, true, map);
                Application.DoEvents();
                Assert(clicked.WaitOne(1000), "The real posted button-down was not received.");
                Assert(((string[])GetField(controller, "activeTransientToggleDescriptions")).Length == 0 &&
                    GetField(controller, "activeTransientLauncher") == null,
                    "An action cancelled during its native click published a new transient owner.");
                Invoke(controller, "CancelPendingQQPopupPresentation");
            }
            finally
            {
                Native.PostMessage(source.Handle, 0x8001, IntPtr.Zero, IntPtr.Zero);
                Assert(worker.Join(2000), "The owned fixture thread did not stop.");
            }
        }
    }

    private static AccessibleNodeSnapshot Node(string name, string description, int depth, Rectangle bounds) =>
        new AccessibleNodeSnapshot(name, description, "", 43, false, depth, bounds);

    private static Rectangle LauncherBounds(TestSourceWindow source, bool effects) => effects
        ? new Rectangle(source.Bounds.Right - 143, source.Bounds.Bottom - 56, 41, 35)
        : new Rectangle(source.Bounds.Right - 193, source.Bounds.Bottom - 51, 43, 24);

    private static PopupLauncherMap MapAt(WallpaperContext controller, TestSourceWindow source,
        AccessibleTreeSnapshot snapshot, Rectangle target)
    {
        SetField(controller, "qqAccessibilitySnapshot", snapshot);
        Invoke(controller, "RefreshPopupLauncherMaps", snapshot, source.Handle, source.Bounds,
            new Rectangle(Point.Empty, source.Bounds.Size), Point.Empty);
        return (PopupLauncherMap)Invoke(controller, "GetPopupLauncherAtPoint", LocalCenter(source, target));
    }

    private static Point LocalCenter(TestSourceWindow source, Rectangle target) =>
        new Point(target.Left - source.Bounds.Left + target.Width / 2,
            target.Top - source.Bounds.Top + target.Height / 2);

    private static void AssertPopupClick(WallpaperContext controller, TestSourceWindow source,
        PopupLauncherMap map, Rectangle target)
    {
        Assert(map != null && (bool)Invoke(controller, "TryInvokePopupLauncher", map), "The mapped launcher was not invoked.");
        Application.DoEvents();
        Assert(source.Clicks.Count == 1 && source.Clicks[0] == LocalCenter(source, target),
            "The actual posted click did not use the launcher that supplied the hit bounds.");
    }

    internal static object Invoke(object target, string name, params object[] args)
    {
        return typeof(WallpaperContext).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(target, args);
    }

    internal static void SetField(object target, string name, object value)
    {
        typeof(WallpaperContext).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(target, value);
    }

    private static object GetField(object target, string name)
    {
        return typeof(WallpaperContext).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(target);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Run(string name, Action test)
    {
        if (filter != null && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) return;
        try { test(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception error)
        {
            failed++;
            Console.WriteLine("FAIL " + name + ": " + (error.InnerException ?? error).Message);
        }
    }

    private static void NetEaseHiddenSource()
    {
        using var first = new TestSourceWindow();
        using var second = new TestSourceWindow();
        using var expanded = new ManualResetEvent(false);
        int opens = 0;
        var monitor = new NetEaseMonitor(hwnd =>
        {
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            var page = new NetEasePage { Window = hwnd, ProcessId = pid };
            page.Controls.Add(NetEaseControl.OpenLyrics, new Rectangle(1, 1, 10, 10));
            page.Controls.Add(NetEaseControl.Play, new Rectangle(15, 1, 10, 10));
            return page;
        }, (h, c, current) => { if (!current()) return false; Interlocked.Increment(ref opens); expanded.Set(); return true; });
        try
        {
            monitor.KeepOriginalPage(first.Handle);
            monitor.Request(IntPtr.Zero, true);
            Assert(monitor.Latest(first.Handle) == null, "A hidden window kept an interactive snapshot.");
            monitor.Request(IntPtr.Zero, true);
            monitor.Request(first.Handle, true);
            Assert(SpinWait.SpinUntil(() => monitor.Latest(first.Handle) != null, 2000) && !expanded.WaitOne(150),
                "Returning the same native window unexpectedly expanded lyrics.");
            monitor.Request(IntPtr.Zero, true);
            monitor.Request(second.Handle, true);
            Assert(expanded.WaitOne(2000) && opens == 1, "A different source window did not perform its first expansion.");
        }
        finally { monitor.Reset(); }
    }

    private static void NetEaseStationaryDrag()
    {
        using var source = new TestSourceWindow();
        var bounds = source.Bounds;
        var rail = new Rectangle(bounds.Left + 20, bounds.Top + 80, 200, 3);
        Native.GetWindowThreadProcessId(source.Handle, out uint pid);
        NetEasePage Snapshot(bool visible)
        {
            var page = new NetEasePage { Window = source.Handle, Widget = source.Handle, ProcessId = pid,
                SourceBounds = bounds, HasSongPage = true };
            page.Controls[NetEaseControl.Lyrics] = bounds;
            if (visible) page.Controls[NetEaseControl.Progress] = rail;
            return page;
        }
        var start = Snapshot(true);
        var hidden = Snapshot(false);
        var partial = Snapshot(false);
        partial.Controls.Clear();
        var expanded = Snapshot(true);
        expanded.Controls[NetEaseControl.Progress] = new Rectangle(rail.Left, rail.Top - 3, rail.Width, 8);
        int reads = 0;
        bool accepted = NetEaseInput.CommitDrag(start, rail, bounds, rail.Right + 20,
            h => ++reads == 1 ? hidden : reads == 2 ? partial : expanded, p => true);
        Application.DoEvents();
        Assert(accepted && reads == 3 && source.PointerMoves == 3 && source.Clicks.Count == 1 && source.ButtonUps == 1,
            "Hidden rail did not receive two reveal moves, a target move and one click pair.");
        Assert(source.Clicks[0] == new Point(rail.Right - 1 - bounds.Left, rail.Top + 1 - bounds.Top), "Seek was not clamped to the endpoint.");
        var moved = Snapshot(true);
        moved.Controls[NetEaseControl.Progress] = new Rectangle(rail.X, rail.Y + 4, rail.Width, rail.Height);
        var popup = Snapshot(true);
        popup.Controls[NetEaseControl.QueuePanel] = bounds;
        var other = Snapshot(true);
        other.Widget = IntPtr.Zero;
        var ordinary = Snapshot(false);
        ordinary.HasSongPage = false;
        ordinary.Controls.Clear();
        ordinary.Controls[NetEaseControl.OpenLyrics] = bounds;
        foreach (var stale in new[] { moved, popup, other, ordinary, null })
        {
            reads = 0;
            Assert(!NetEaseInput.CommitDrag(start, rail, bounds, rail.Left, h => ++reads == 1 ? hidden : stale, p => true),
                "Changed or unavailable source accepted a seek.");
        }
        reads = 0;
        Assert(!NetEaseInput.CommitDrag(start, rail, bounds, rail.Left, h => { reads++; return hidden; }, p => reads == 0),
            "Superseded gesture accepted a seek.");
        Application.DoEvents();
        Assert(source.Clicks.Count == 1 && source.ButtonUps == 1, "A stale seek delivered another click.");
        foreach (var result in new[] { DirectActionResult.Delivered, DirectActionResult.Rejected, DirectActionResult.Uncertain })
        {
            int calls = 0;
            bool ok = NetEaseInput.CommitDrag(start, rail, bounds, rail.Right, h => expanded, p => true,
                (id, fraction, valid) => { calls++; Assert(id == pid && fraction == 1 && valid(), "Bad session target."); return result; });
            Application.DoEvents();
            Assert(calls == 1 && ok == (result == DirectActionResult.Delivered) && source.Clicks.Count == 1,
                "A definitive or uncertain session result produced another seek.");
        }
        start.Track = Tuple.Create("Song A", "Artist", "Album");
        expanded.Track = start.Track;
        var changed = Snapshot(true);
        changed.Track = Tuple.Create("Song B", "Artist", "Album");
        var sameTitle = Snapshot(true);
        sameTitle.Track = Tuple.Create("Song A", "Different artist", "Album");
        var ambiguous = Snapshot(true);
        ambiguous.Track = start.Track;
        ambiguous.AmbiguousTrack = true;
        foreach (var invalid in new[] { ordinary, other, moved, popup, changed, sameTitle, ambiguous, Snapshot(true) })
        {
            bool ok = NetEaseInput.CommitDrag(start, rail, bounds, rail.Left, h => invalid, p => true,
                (id, f, valid) => valid() ? DirectActionResult.Delivered : DirectActionResult.Rejected);
            Assert(!ok, "A stale session gesture passed its final check.");
            Assert(!NetEaseInput.CommitDrag(start, rail, bounds, rail.Left, h => invalid, p => true),
                "A stale track received the rail fallback.");
        }
        Assert(NetEaseInput.CommitDrag(start, rail, bounds, rail.Left, h => expanded, p => true,
            (id, f, valid) => DirectActionResult.Unsupported), "Unavailable session failed to use the rail.");
        Application.DoEvents();
        Assert(source.Clicks.Count == 2 && source.ButtonUps == 2, "Unavailable session needs exactly one rail click.");
    }

    private sealed class TestSourceWindow : NativeWindow, IDisposable
    {
        internal int IconQueries;
        internal int PointerMoves;
        internal int DoubleClicks;
        internal int ButtonUps;
        internal readonly List<Point> Wheels = new List<Point>();
        internal short WheelDelta;
        internal readonly List<Point> Clicks = new List<Point>();
        internal Action OnButtonDown;

        internal TestSourceWindow()
        {
            Screen leftmost = Screen.AllScreens[0];
            foreach (Screen screen in Screen.AllScreens)
                if (screen.Bounds.Left < leftmost.Bounds.Left) leftmost = screen;
            Rectangle work = leftmost.WorkingArea;
            Rectangle parked = new Rectangle(work.Left - work.Width - 256, work.Top, work.Width, work.Height);
            foreach (Screen screen in Screen.AllScreens)
                Assert(!screen.Bounds.IntersectsWith(parked), "No safe offscreen parking area for this test.");
            CreateHandle(new CreateParams
            {
                Caption = "MusicWallpaper controller regression fixture",
                X = parked.Left,
                Y = parked.Top,
                Width = work.Width,
                Height = work.Height,
                Style = unchecked((int)0x80000000),
                ExStyle = 0x08000080
            });
            Native.GetWindowThreadProcessId(Handle, out uint processId);
            Assert(processId == (uint)Process.GetCurrentProcess().Id,
                "The fixture must only own windows created by the test process.");
        }

        internal Rectangle Bounds
        {
            get
            {
                Assert(Native.GetWindowRect(Handle, out var rect), "Cannot read the test window bounds.");
                return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            }
        }

        internal int Styles, Positions, Sizes;
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x7d) Styles++;
            if (message.Msg == 0x47) Positions++;
            if (message.Msg == 5) Sizes++;
            if (message.Msg == 0x200) { PointerMoves++; message.Result = IntPtr.Zero; return; }
            if (message.Msg == 0x202) ButtonUps++;
            if (message.Msg == 0x203) { DoubleClicks++; message.Result = IntPtr.Zero; return; }
            if (message.Msg == 0x20A)
            {
                long packed = message.LParam.ToInt64();
                Wheels.Add(new Point((short)(packed & 0xffff), (short)((packed >> 16) & 0xffff)));
                WheelDelta = (short)(message.WParam.ToInt64() >> 16);
                message.Result = IntPtr.Zero;
                return;
            }
            if (message.Msg == 0x1012)
            {
                IconQueries++;
                message.Result = new IntPtr(-1);
                return;
            }
            if (message.Msg == 0x201)
            {
                int packed = message.LParam.ToInt32();
                Clicks.Add(new Point((short)(packed & 0xffff), (short)(packed >> 16)));
                OnButtonDown?.Invoke();
                message.Result = IntPtr.Zero;
                return;
            }
            if (message.Msg == 0x21) { message.Result = new IntPtr(3); return; }
            if (message.Msg == 0x8001) { Application.ExitThread(); message.Result = IntPtr.Zero; return; }
            base.WndProc(ref message);
        }

        public void Dispose() { DestroyHandle(); }
    }
}
