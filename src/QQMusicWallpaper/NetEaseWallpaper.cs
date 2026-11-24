using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace QQMusicWallpaper;

internal sealed partial class WallpaperContext
{
    private volatile WallpaperPlayer selectedPlayer;
    private readonly NetEaseMonitor netEase = new NetEaseMonitor();

    private readonly NetEasePageEvents netEaseEvents;
    private long lastSeekHover;
    private IntPtr lastQueueWindow;
    private uint lastQueueId;
    private long lastQueueSequence;
    private int lastQueueTick;
    private Point lastQueuePoint;
    private NetEasePage orderPickerPage;
    private int orderRequest;
    private int playerGeneration;
    private IntPtr nativeNavigationWindow;
    private NetEaseControl nativeNavigationAction;
    private DateTime nativeNavigationDeadline;

    private void OnNetEasePageChanged()
    {
        try
        {
            window.BeginInvoke((Action)delegate
            {
                if (!exiting && enabled && !suspended && selectedPlayer == WallpaperPlayer.NetEase)
                    MaintainWallpaper();
            });
        }
        catch (InvalidOperationException) { }
    }

    private MenuItem BuildPlayerMenu()
    {
        var menu = new MenuItem(L10n.Text("壁纸播放器", "Wallpaper player"));
        var qq = menu.MenuItems.Add("QQ 音乐", delegate { SelectPlayer(WallpaperPlayer.QQMusic); });
        var cloud = menu.MenuItems.Add("网易云音乐", delegate { SelectPlayer(WallpaperPlayer.NetEase); });
        qq.RadioCheck = cloud.RadioCheck = true;
        var status = new MenuItem { Enabled = false };
        menu.MenuItems.Add("-");
        menu.MenuItems.Add(status);
        var showSource = menu.MenuItems.Add(L10n.Text("打开网易云原窗口", "Show the NetEase window"), delegate
        {
            ShowNativeNetEaseWindow();
        });
        menu.MenuItems.Add("以无障碍模式打开网易云音乐", delegate
        {
            try
            {
                if (PlayerWindows.LaunchAccessible()) return;
                tray.ShowBalloonTip(3500, "网易云音乐", "请先正常退出网易云，再从此处打开。若尚未安装，请先安装 Windows 客户端。", ToolTipIcon.Info);
            }
            catch (Exception error) { RuntimeLog.Write("NetEase launch: " + error.GetType().Name); }
        });
        menu.Popup += delegate
        {
            qq.Checked = selectedPlayer == WallpaperPlayer.QQMusic;
            cloud.Checked = !qq.Checked;
            var source = NativeNetEaseTarget();
            showSource.Enabled = source != IntPtr.Zero;
            if (qq.Checked) status.Text = embedded ? "QQ 音乐壁纸已连接" : "等待 QQ 音乐壁纸";
            else if (!enabled || suspended) status.Text = "网易云壁纸已暂停";
            else if (embedded) status.Text = "网易云歌词壁纸已连接";
            else if (source == IntPtr.Zero) status.Text = "等待打开网易云音乐";
            else if (!Native.IsWindowVisible(source)) status.Text = "网易云原窗口已隐藏";
            else status.Text = "等待歌曲详情页（需启用客户端无障碍）";
        };
        return menu;
    }

    private DateTime netEasePresentationGrace;

    private IntPtr NativeNetEaseTarget()
    {
        if (selectedPlayer != WallpaperPlayer.NetEase) return IntPtr.Zero;
        if (!embedded) return PlayerWindows.FindNetEaseMain(true);
        return IsCurrentSourceWindow() && PlayerWindows.IsNetEase(qqWindow, qqWindowProcessId) ? qqWindow : IntPtr.Zero;
    }

    private void ShowNativeNetEaseWindow()
    {
        var source = NativeNetEaseTarget();
        if (source == IntPtr.Zero) return;
        if (embedded) PresentSourceWindow();
        else
        {
            netEase.KeepOriginalPage(source);
            if (Native.IsIconic(source)) Native.ShowWindow(source, 9);
            else if (!Native.IsWindowVisible(source)) Native.ShowWindow(source, 5);
        }
        if (!Native.SetForegroundWindow(source))
        {
            if (embedded) netEasePresentationGrace = DateTime.UtcNow.AddSeconds(3);
            tray.ShowBalloonTip(2500, "网易云音乐", "点击任务栏上的网易云音乐即可操作原窗口。", ToolTipIcon.Info);
        }
    }

    private void SelectPlayer(WallpaperPlayer player)
    {
        if (player == selectedPlayer) return;
        Interlocked.Increment(ref playerGeneration);
        Interlocked.Increment(ref desktopClickSequence);
        if (accessories != null)
        {
            CancelPendingQQPopupPresentation();
            accessories.DismissNetEaseMenus(qqWindow);
        }
        DisableWallpaper(showQQ: false);
        nativeNavigationWindow = IntPtr.Zero;
        orderPickerPage = null;
        netEaseEvents.Bind(IntPtr.Zero);
        netEase.Reset();
        ClearPlayerControls();
        qqWindow = qqWindowProcessIdSource = IntPtr.Zero;
        qqWindowProcessId = 0;
        sourceStateCaptured = false;
        sourcePresented = false;
        nextEmbedAttempt = nextLaunchAttempt = nextAccessibilityRefresh = DateTime.MinValue;
        volumeOverlay?.Hide();
        playbackModeOverlay?.Hide();
        selectedPlayer = player;
        controlPanel?.SetPlayer(player);
        settings.Set("WallpaperPlayer", player.ToString());
        settings.Save();
        themeContext?.RequestPlayer(player, netEase);
        RuntimeLog.Write("Selected wallpaper player: " + player);
        MaintainWallpaper();
    }

    private void ClearPlayerControls()
    {
        Rectangle[] empty = new Rectangle[0];
        qqInteractiveAreas = volumeControlAreas = playbackModeControlAreas = commentControlAreas = empty;
        lyricTranslationControlAreas = accompanimentControlAreas = playerStyleControlAreas = empty;
        qualityControlAreas = soundEffectsControlAreas = playlistControlAreas = progressControlAreas = empty;
        qqAccessibilitySnapshot = new AccessibleTreeSnapshot(new AccessibleNodeSnapshot[0]);
        mediaControlAreas = new MediaControlArea[0];
        lyricTimestampAreas = new TimestampControlArea[0];
        popupLauncherMaps = new PopupLauncherMap[0];
        activeTransientToggleDescriptions = new string[0];
        activeTransientLauncher = null;
        activeTransientPopupPersistent = false;
        commentControlMap = null;
        playbackTotalSeconds = bottomControlCorrectionX = bottomControlCorrectionY = 0;
    }

    private bool NetEaseCurrent(NetEasePage page)
    {
        return page != null && !page.Minimized && page.IsLyrics && enabled && embedded && !suspended && !exiting &&
            selectedPlayer == WallpaperPlayer.NetEase && page.Window == qqWindow && page.ProcessId == qqWindowProcessId &&
            IsCurrentSourceWindow() && Native.GetWindowRect(qqWindow, out var r) &&
            page.SourceBounds == Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    private void ForwardNetEaseHover(Point point, Rectangle work)
    {
        var page = netEase.Latest(qqWindow);
        if (!NetEaseCurrent(page)) return;
        if (NetEaseInput.Post(page, point, work, WmMouseMove, IntPtr.Zero)) netEase.ToolbarHint(page.Window);
    }

    private bool RouteNetEase(uint message, Point point, Rectangle work, short wheel)
    {
        var page = netEase.Latest(qqWindow);
        if (message == WmMouseWheel) lastQueueWindow = IntPtr.Zero;
        if (!NetEaseCurrent(page)) return false;
        if (message == WmLButtonDown && accessories != null && accessories.Surfaces.Length != 0)
        {
            var coordinator = accessories;
            ThreadPool.QueueUserWorkItem(_ => coordinator.DismissNetEaseMenus(page.Window));
            return page.Project(NetEaseControl.More, work).Contains(point);
        }
        var style = page.Project(NetEaseControl.StylePanel, work);
        if (!style.IsEmpty)
        {
            if (message == WmMouseWheel && page.Project(NetEaseControl.StyleScroll, work).Contains(point))
            {
                if (!NetEaseInput.Post(page, point, work, WmMouseWheel, new IntPtr((long)(ushort)wheel << 16))) return false;
                netEase.StructureHint(page.Window);
                return true;
            }
            if (message != WmLButtonDown) return false;
            if (style.Contains(point)) return QueueNetEaseChoice(page, NetEaseControl.StylePanel, point, work);
            if (page.StyleHasBackdrop) QueueNetEaseDismiss(page, NetEaseControl.StylePanel, point, work);
            return page.Project(NetEaseControl.Style, work).Contains(point);
        }
        var quality = page.Project(NetEaseControl.QualityPanel, work);
        if (!quality.IsEmpty)
        {
            if (message == WmMouseWheel && quality.Contains(point))
                return NetEaseInput.Post(page, point, work, WmMouseWheel, new IntPtr((long)(ushort)wheel << 16));
            if (message != WmLButtonDown) return false;
            if (quality.Contains(point)) return QueueNetEaseChoice(page, NetEaseControl.QualityPanel, point, work);
            QueueNetEaseQualityDismiss(page);
            return page.Project(NetEaseControl.Quality, work).Contains(point);
        }
        var queue = page.Project(NetEaseControl.QueuePanel, work);
        if (!queue.IsEmpty)
        {
            if (message == WmMouseWheel && page.Project(NetEaseControl.QueueScroll, work).Contains(point))
                return NetEaseInput.Post(page, point, work, WmMouseWheel, new IntPtr((long)(ushort)wheel << 16));
            if (message == WmLButtonDown && queue.Contains(point))
                return QueueNetEaseChoice(page, NetEaseControl.QueuePanel, point, work);
            if (message == WmLButtonDown && page.QueueHasBackdrop)
            {
                QueueNetEaseDismiss(page, NetEaseControl.QueuePanel, point, work);
                return page.Project(NetEaseControl.Playlist, work).Contains(point);
            }
            return false;
        }
        if (message == WmMouseWheel)
        {
            if (page.Project(NetEaseControl.Volume, work).Contains(point))
            {
                QueueNetEaseVolume(page, work, wheel);
                return true;
            }
            if (!page.Project(NetEaseControl.Lyrics, work).Contains(point) ||
                !NetEaseInput.Post(page, point, work, WmMouseWheel, new IntPtr((long)(ushort)wheel << 16))) return false;
            netEase.LyricScrollHint(page.Window);
            return true;
        }
        if (message != WmLButtonDown) return false;
        if (page.Project(NetEaseControl.LyricTime, work).Contains(point))
        {
            long click = Interlocked.Read(ref desktopClickSequence);
            int generation = playerGeneration;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { NetEaseAccessibility.PlayFromLyricTime(page, point, work, () => generation == playerGeneration &&
                    click == Interlocked.Read(ref desktopClickSequence) && NetEaseCurrent(page)); }
                catch (Exception error) { RuntimeLog.Write("NetEase lyric timestamp: " + error.GetType().Name); }
            });
            return true;
        }
        Rectangle timeline = page.Project(NetEaseControl.Progress, work);
        if (!timeline.IsEmpty)
        {
            var hit = timeline;
            hit.Inflate(0, 5);
            if (hit.Contains(point))
            {
                activeProgressTimeline = timeline;
                pendingProgressSeekPoint = point;
                progressSeekActive = interactionActive = true;
                interactionTarget = page.Window;
                interactionStarted = DateTime.UtcNow;
                QueueShowProgressPreview(timeline, point.X);
                return true;
            }
        }
        foreach (var control in page.Controls.Keys)
        {
            if (!page.Project(control, work).Contains(point)) continue;
            if (control == NetEaseControl.Order && NetEaseAccessibility.IsStandardOrder(page.OrderMode) &&
                (Control.ModifierKeys & Keys.Shift) == Keys.None)
            {
                long sequence = Interlocked.Read(ref desktopClickSequence);
                window.BeginInvoke((Action)delegate
                {
                    if (sequence != Interlocked.Read(ref desktopClickSequence) || !NetEaseCurrent(page)) return;
                    orderPickerPage = page;
                    playbackModeOverlay.ShowModes(page.Project(control, work), page.OrderMode);
                });
                return true;
            }
            if (control == NetEaseControl.Comments || control == NetEaseControl.CollapseLyrics)
            {
                OpenNetEaseNativePage(page, control);
                return true;
            }
            if (control == NetEaseControl.Volume) { QueueNetEaseVolume(page, work, 0); return true; }
            if (control == NetEaseControl.Play || control == NetEaseControl.Previous || control == NetEaseControl.Next || control == NetEaseControl.Order || control == NetEaseControl.Playlist ||
                control == NetEaseControl.More || control == NetEaseControl.Quality || control == NetEaseControl.Style)
            {
                QueueNetEaseButton(page, control, work);
                return true;
            }
        }
        return false;
    }

    private void OpenNetEaseNativePage(NetEasePage page, NetEaseControl action)
    {
        int generation = playerGeneration;
        long click = Interlocked.Read(ref desktopClickSequence);
        window.BeginInvoke((Action)delegate
        {
            if (generation != playerGeneration || click != Interlocked.Read(ref desktopClickSequence) || !NetEaseCurrent(page)) return;
            nativeNavigationWindow = page.Window;
            nativeNavigationAction = action;
            nativeNavigationDeadline = DateTime.UtcNow.AddSeconds(5);
            DisableWallpaper(showQQ: true);
            // Let the original window own the ordinary page, including its keyboard focus.
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    NetEaseAccessibility.Invoke(page.Window, action, () => !exiting && generation == playerGeneration &&
                        click == Interlocked.Read(ref desktopClickSequence) && PlayerWindows.IsNetEase(page.Window, page.ProcessId));
                }
                catch (Exception error) { RuntimeLog.Write("NetEase native navigation: " + error.GetType().Name); }
            });
        });
    }

    private bool WaitingForNativePage(IntPtr source, NetEasePage page)
    {
        if (nativeNavigationWindow == IntPtr.Zero) return false;
        if (nativeNavigationWindow == source && DateTime.UtcNow < nativeNavigationDeadline)
        {
            if (page == null || page.IsLyrics) return true;
            if (nativeNavigationAction == NetEaseControl.Comments && !page.Controls.ContainsKey(NetEaseControl.CommentsArea)) return true;
            if (nativeNavigationAction == NetEaseControl.CollapseLyrics &&
                (page.HasSongPage || !page.Controls.ContainsKey(NetEaseControl.OpenLyrics))) return true;
        }
        nativeNavigationWindow = IntPtr.Zero;
        return false;
    }

    private bool IsQueueDoubleClick(IntPtr source, uint id, long click, Point point)
    {
        int now = Environment.TickCount;
        var slop = SystemInformation.DoubleClickSize;
        bool twice = lastQueueWindow == source && lastQueueId == id && lastQueueSequence + 1 == click &&
            unchecked((uint)(now - lastQueueTick)) <= SystemInformation.DoubleClickTime &&
            Math.Abs(lastQueuePoint.X - point.X) <= slop.Width / 2 && Math.Abs(lastQueuePoint.Y - point.Y) <= slop.Height / 2;
        lastQueueWindow = twice ? IntPtr.Zero : source;
        lastQueueId = id;
        lastQueueSequence = click;
        lastQueuePoint = point;
        lastQueueTick = now;
        return twice;
    }

    private bool QueueNetEaseChoice(NetEasePage page, NetEaseControl panel, Point point, Rectangle work)
    {
        var choice = page.ChoiceAt(panel, point, work);
        if (choice == null) return false;
        long click = Interlocked.Read(ref desktopClickSequence);
        int generation = playerGeneration;
        bool playRow = panel == NetEaseControl.QueuePanel && IsQueueDoubleClick(page.Window, choice.Id, click, point);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { NetEaseAccessibility.SelectChoice(page.Window, panel, choice.Id, point, work, () =>
                generation == playerGeneration && click == Interlocked.Read(ref desktopClickSequence) && NetEaseCurrent(page), playRow); }
            catch (Exception error) { RuntimeLog.Write("NetEase selected option: " + error.GetType().Name); }
        });
        return true;
    }

    private void QueueNetEaseQualityDismiss(NetEasePage page)
    {
        int generation = playerGeneration;
        long click = Interlocked.Read(ref desktopClickSequence);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                NetEaseAccessibility.Invoke(page.Window, NetEaseControl.Quality,
                    () => generation == playerGeneration && click == Interlocked.Read(ref desktopClickSequence) && NetEaseCurrent(page),
                    NetEaseControl.QualityPanel);
            }
            catch (Exception error) { RuntimeLog.Write("NetEase quality dismissal: " + error.GetType().Name); }
        });
    }

    private void QueueNetEaseDismiss(NetEasePage page, NetEaseControl panel, Point point, Rectangle work)
    {
        int generation = playerGeneration;
        long sequence = Interlocked.Read(ref desktopClickSequence);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var live = NetEaseAccessibility.Read(page.Window);
                if (generation != playerGeneration || sequence != Interlocked.Read(ref desktopClickSequence) || !NetEaseCurrent(live) ||
                    live.SourceBounds != page.SourceBounds || !(panel == NetEaseControl.StylePanel ? live.StyleHasBackdrop : live.QueueHasBackdrop) ||
                    !live.Controls.ContainsKey(panel) || live.Project(panel, work).Contains(point)) return;
                if (NetEaseInput.Post(live, point, work, WmLButtonDown, new IntPtr(1)))
                    NetEaseInput.Post(live, point, work, WmLButtonUp, IntPtr.Zero);
            }
            catch (Exception error) { RuntimeLog.Write("NetEase panel dismissal: " + error.GetType().Name); }
        });
    }

    private void KeepNetEaseTimelineVisible(Point point, Rectangle work)
    {
        long now = Environment.TickCount;
        if (unchecked((uint)(now - lastSeekHover)) < 120) return;
        lastSeekHover = now;
        var page = netEase.Latest(qqWindow);
        if (!NetEaseCurrent(page)) return;
        int x = Math.Max(activeProgressTimeline.Left, Math.Min(activeProgressTimeline.Right - 1, point.X));
        NetEaseInput.Post(page, new Point(x, activeProgressTimeline.Top), work, WmMouseMove, IntPtr.Zero);
    }

    private void QueueNetEaseSeek(Point pointer, Rectangle timeline)
    {
        var page = netEase.Latest(qqWindow);
        if (!NetEaseCurrent(page) || timeline.Width <= 1) return;
        double fraction = (double)Math.Max(0, Math.Min(pointer.X - timeline.Left, timeline.Width - 1)) / (timeline.Width - 1);
        long sequence = Interlocked.Read(ref desktopClickSequence);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var live = NetEaseAccessibility.Read(page.Window);
                if (NetEaseCurrent(live) && !live.Controls.ContainsKey(NetEaseControl.Progress) &&
                    sequence == Interlocked.Read(ref desktopClickSequence))
                {
                    // A long stationary drag may outlast the native toolbar.
                    // Reveal the previously verified rail, then resolve it again.
                    int x = Math.Max(timeline.Left, Math.Min(timeline.Right - 1, pointer.X));
                    NetEaseInput.Post(live, new Point(x, timeline.Top), Screen.PrimaryScreen.WorkingArea, WmMouseMove, IntPtr.Zero);
                    Thread.Sleep(100);
                    live = NetEaseAccessibility.Read(page.Window);
                }
                NetEaseInput.Seek(live, fraction, () => NetEaseCurrent(live) &&
                    sequence == Interlocked.Read(ref desktopClickSequence));
            }
            catch (Exception error) { RuntimeLog.Write("NetEase seek: " + error.GetType().Name); }
        });
    }

    private void QueueNetEaseButton(NetEasePage page, NetEaseControl control, Rectangle work)
    {
        int generation = playerGeneration;
        long click = Interlocked.Read(ref desktopClickSequence);
        int ordered = control == NetEaseControl.Order ? Interlocked.Increment(ref orderRequest) : 0;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                if (generation != playerGeneration || !NetEaseCurrent(page)) return;
                if (control == NetEaseControl.Order)
                {
                    lock (netEase)
                        NetEaseAccessibility.Invoke(page.Window, control, () => generation == playerGeneration &&
                            ordered == Interlocked.CompareExchange(ref orderRequest, 0, 0) && NetEaseCurrent(page));
                    return;
                }
                if (control == NetEaseControl.Play || control == NetEaseControl.Previous || control == NetEaseControl.Next)
                {
                    var command = control == NetEaseControl.Play ? MediaSessionCommand.Toggle :
                        control == NetEaseControl.Previous ? MediaSessionCommand.Previous : MediaSessionCommand.Next;
                    if (MediaSessionCommands.Execute(WallpaperPlayer.NetEase, page.ProcessId, command, 0) != DirectActionResult.Unsupported) return;
                }
                Func<bool> current = () => generation == playerGeneration && NetEaseCurrent(page);
                if (control != NetEaseControl.More)
                {
                    if (NetEaseAccessibility.Invoke(page.Window, control, () => click == Interlocked.Read(ref desktopClickSequence) && current()))
                        netEase.StructureHint(page.Window);
                    return;
                }
                var coordinator = Accessories;
                var request = coordinator.BeginQQPopupPresentation(click, current, page.Project(control, work));
                if (request == null) return;
                var before = coordinator.GetVisibleQQTopLevelWindows();
                if (NetEaseAccessibility.Invoke(page.Window, control, () => coordinator.IsQQPopupPresentationCurrent(request)))
                    coordinator.QueuePresentQQPopup(request, before, work, "NetEase more");
                else coordinator.Finish(request, InteractionOutcome.DispatchFailed);
            }
            catch (Exception error) { RuntimeLog.Write("NetEase button: " + error.GetType().Name); }
        });
    }

    private void QueueNetEaseOrder(string requestedMode)
    {
        var page = orderPickerPage;
        orderPickerPage = null;
        if (!NetEaseCurrent(page) || !NetEaseAccessibility.IsStandardOrder(requestedMode)) return;
        int generation = playerGeneration;
        int request = Interlocked.Increment(ref orderRequest);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            Func<bool> current = () => generation == playerGeneration && request == Interlocked.CompareExchange(ref orderRequest, 0, 0) && NetEaseCurrent(page);
            try
            {
                lock (netEase)
                {
                    if (!current()) return;
                    var anchor = page.Controls[NetEaseControl.Order];
                    NetEaseInput.Post(page, new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2),
                        page.SourceBounds, WmMouseMove, IntPtr.Zero);
                    Thread.Sleep(100);
                    bool applied = NetEaseAccessibility.SetOrder(page.Window, requestedMode, current);
                    RuntimeLog.Write("NetEase playback order confirmed=" + applied);
                    if (!applied && current()) window.BeginInvoke((Action)delegate
                    {
                        if (current()) tray.ShowBalloonTip(2200, "网易云音乐", "未能确认所选播放顺序，请查看播放器当前模式。", ToolTipIcon.Info);
                    });
                }
            }
            catch (Exception error) { RuntimeLog.Write("NetEase playback order: " + error.GetType().Name); }
        });
    }

    private void QueueNetEaseVolume(NetEasePage page, Rectangle work, short wheel)
    {
        window.BeginInvoke((Action)delegate
        {
            if (!NetEaseCurrent(page)) return;
            float level;
            bool found = wheel == 0 ? AudioSessionVolume.TryGet(page.ProcessId, out level)
                : AudioSessionVolume.TryAdjust(page.ProcessId, wheel / 120f * .05f, out level);
            if (found) volumeOverlay.ShowLevel(page.Project(NetEaseControl.Volume, work), level);
        });
    }
}
