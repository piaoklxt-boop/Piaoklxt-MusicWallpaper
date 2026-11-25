using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Runtime.Serialization;
using System.Windows.Forms;
using QQMusicWallpaper;

namespace ControllerRegression.Tests;

internal static class NetEaseRegression
{
    private static void Require(bool value) { if (!value) throw new Exception("NetEase player regression"); }

    internal static void Register(Action<string, Action> run)
    {
        run("NetEase progress reads the playback property including both endpoints", () =>
        {
            Require(NetEaseAccessibility.TrackPosition("--cache-percent:100%; --track-precent:59.24%") == 59.24 / 100);
            Require(NetEaseAccessibility.TrackPosition("--track-precent:0%; --cache-percent:99%") == 0);
            Require(NetEaseAccessibility.TrackPosition("--track-precent:100%") == 1);
            foreach (var style in new[] { null, "--cache-percent:100%", "--track-precent:15",
                "--track-precent:101%", "--track-precent:-1%", "--track-precent:NaN%", "--track-precent:6%;--track-precent:8%" })
                Require(!NetEaseAccessibility.TrackPosition(style).HasValue);
        });
        run("NetEase selector preserves legacy and unknown settings", () =>
        {
            Require(PlayerWindows.Parse(null) == WallpaperPlayer.QQMusic && PlayerWindows.Parse("other") == WallpaperPlayer.QQMusic);
            Require(PlayerWindows.Parse("NetEase") == WallpaperPlayer.NetEase);
        });
        run("NetEase original window cancels an automatic expansion already in flight", () =>
        {
            using var inAction = new ManualResetEvent(false);
            using var resume = new ManualResetEvent(false);
            using var firstFinished = new ManualResetEvent(false);
            using var nextPlayerOpened = new ManualResetEvent(false);
            var first = new IntPtr(71);
            int calls = 0, delivered = 0;
            var monitor = new NetEaseMonitor(hwnd =>
            {
                var result = new NetEasePage { Window = hwnd };
                result.Controls.Add(NetEaseControl.OpenLyrics, new Rectangle(1, 1, 12, 12));
                result.Controls.Add(NetEaseControl.Play, new Rectangle(16, 1, 12, 12));
                return result;
            }, (hwnd, control, current) =>
            {
                Interlocked.Increment(ref calls);
                if (hwnd == first) { inAction.Set(); resume.WaitOne(2000); }
                bool valid = current();
                if (valid) Interlocked.Increment(ref delivered);
                if (hwnd == first) firstFinished.Set(); else if (valid) nextPlayerOpened.Set();
                return valid;
            });
            try
            {
                monitor.Request(first, true);
                Require(inAction.WaitOne(2000));
                monitor.KeepOriginalPage(first);
                resume.Set();
                Require(firstFinished.WaitOne(2000));
                Require(SpinWait.SpinUntil(() => { monitor.Request(first, true); return monitor.Latest(first) != null; }, 2000));
                Require(calls == 1 && delivered == 0);
                Require(SpinWait.SpinUntil(() => { monitor.Request(new IntPtr(72), true); return nextPlayerOpened.WaitOne(0); }, 2000));
                Require(calls == 2 && delivered == 1);
            }
            finally { resume.Set(); monitor.Reset(); }
        });
        run("NetEase original window command ignores QQ selection and a lost embedded source", () =>
        {
            var controller = (WallpaperContext)FormatterServices.GetUninitializedObject(typeof(WallpaperContext));
            GC.SuppressFinalize(controller);
            using var menu = (MenuItem)Program.Invoke(controller, "BuildPlayerMenu");
            foreach (var player in new[] { WallpaperPlayer.QQMusic, WallpaperPlayer.NetEase })
            {
                Program.SetField(controller, "selectedPlayer", player);
                Program.SetField(controller, "embedded", player == WallpaperPlayer.NetEase);
                typeof(MenuItem).GetMethod("OnPopup", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(menu, new object[] { EventArgs.Empty });
                Require(!menu.MenuItems[4].Enabled);
                Program.Invoke(controller, "ShowNativeNetEaseWindow");
            }
        });
        run("NetEase uses only opaque native button fills including pure white", () =>
        {
            Require(NetEaseAccessibility.ParseFill("rgb(255, 255, 255)").ToArgb() == Color.White.ToArgb());
            Require(NetEaseAccessibility.ParseFill("#ff1533").ToArgb() == Color.FromArgb(255, 21, 51).ToArgb());
            Require(NetEaseAccessibility.ParseFill("rgba(120,5,6,0)").IsEmpty && NetEaseAccessibility.ParseFill("").IsEmpty);
        });
        run("Hidden NetEase capture requires matching visibility, source and lyrics; ordinary hidden pages stay closed", () =>
        {
            var h = new IntPtr(913);
            var page = new NetEasePage { Window = h, HasSongPage = true };
            page.Controls.Add(NetEaseControl.Lyrics, new Rectangle(1, 1, 32, 32));
            Require(page.CanAttach(h, true) && !page.CanAttach(h, false));
            page.Hidden = true;
            Require(page.CanAttach(h, false) && !page.CanAttach(h, true) && !page.CanAttach(new IntPtr(914), false));
            page.HasSongPage = false;
            page.Controls.Clear();
            page.Controls.Add(NetEaseControl.Play, new Rectangle(1, 1, 20, 20));
            page.Controls.Add(NetEaseControl.OpenLyrics, new Rectangle(25, 1, 20, 20));
            Require(!page.CanAttach(h, false));
            int attempts = 0;
            var monitor = new NetEaseMonitor(_ => page, (source, control, current) =>
            {
                Interlocked.Increment(ref attempts);
                return true;
            });
            try
            {
                monitor.Request(h, true);
                Require(SpinWait.SpinUntil(() => monitor.Latest(h) != null, 2000));
                // A subsequent confirmed visible scan can still expand the same song.
                var visible = new NetEasePage { Window = h };
                foreach (var entry in page.Controls) visible.Controls.Add(entry.Key, entry.Value);
                Require(attempts == 0);
                page = visible;
                monitor.StructureHint(h);
                Require(SpinWait.SpinUntil(() => Thread.VolatileRead(ref attempts) == 1, 2000));
            }
            finally { monitor.Reset(); }
        });
        run("NetEase accepts a unique lyrics fill while the toolbar is hidden and rejects ordinary pages", () =>
        {
            var page = new NetEasePage { HasSongPage = true };
            var rect = new Rectangle(10, 10, 20, 20);
            page.Controls.Add(NetEaseControl.Lyrics, rect);
            page.ResolveButtonFill(Color.Crimson, 1);
            Require(page.ButtonFill.ToArgb() == Color.Crimson.ToArgb());
            page.ResolveButtonFill(Color.Blue, 2);
            Require(page.ButtonFill.IsEmpty);
            page.Controls.Add(NetEaseControl.Play, rect);
            page.ButtonFill = Color.Red; page.ResolveButtonFill(Color.Blue, 1);
            Require(page.ButtonFill.ToArgb() == Color.Red.ToArgb());
            page.HasSongPage = false; page.ResolveButtonFill(Color.Blue, 1);
            Require(page.ButtonFill.IsEmpty);
            Require(NetEaseAccessibility.ParseButtonBackground("#102030", "none", "1.0").ToArgb() == Color.FromArgb(16, 32, 48).ToArgb());
            Require(NetEaseAccessibility.ParseButtonBackground("#102030", "linear-gradient(red, blue)", "1").IsEmpty);
            Require(NetEaseAccessibility.ParseButtonBackground("#102030", "none", "0.4").IsEmpty);
            Require(NetEaseAccessibility.ParseButtonBackground("#102030", "", "").IsEmpty);
        });
        run("Queued global transport targets the rendered source and drops commands on suspension", () =>
        {
            using var source = new Form();
            var hwnd = source.Handle;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            foreach (var player in new[] { WallpaperPlayer.NetEase, WallpaperPlayer.QQMusic })
            {
                var controller = (WallpaperContext)FormatterServices.GetUninitializedObject(typeof(WallpaperContext));
                GC.SuppressFinalize(controller);
                Program.SetField(controller, "selectedPlayer", player);
                Program.SetField(controller, "enabled", true);
                Program.SetField(controller, "embedded", true);
                Program.SetField(controller, "playbackKeysEnabled", true);
                Program.SetField(controller, "qqWindow", hwnd);
                Program.SetField(controller, "qqWindowProcessIdSource", hwnd);
                Program.SetField(controller, "qqWindowProcessId", pid);
                Program.SetField(controller, "pendingPlaybackKeys", new System.Collections.Generic.Queue<Action>());
                using var arrived = new ManualResetEvent(false);
                using var release = new ManualResetEvent(false);
                using var finished = new ManualResetEvent(false);
                var commands = new System.Collections.Generic.List<MediaSessionCommand>();
                bool identity = true, stillCurrent = true;
                Func<WallpaperPlayer, uint, MediaSessionCommand, Func<bool>, DirectActionResult> media =
                    (target, owner, command, current) =>
                    {
                        identity &= target == player && owner == pid && current();
                        commands.Add(command);
                        if (command == MediaSessionCommand.Next)
                        {
                            arrived.Set(); release.WaitOne(2000); stillCurrent = current(); finished.Set();
                        }
                        return DirectActionResult.Delivered;
                    };
                Program.SetField(controller, "shortcutMedia", media);
                foreach (var key in new[] { Keys.Space, Keys.A, Keys.D, Keys.Space })
                    Program.Invoke(controller, "QueuePlaybackShortcut", key);
                try { Require(arrived.WaitOne(2000)); Program.SetField(controller, "suspended", true); }
                finally { release.Set(); }
                Require(finished.WaitOne(2000));
                Require(SpinWait.SpinUntil(() => !(bool)typeof(WallpaperContext).GetField("processingPlaybackKeys",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(controller), 2000));
                Require(identity && !stillCurrent && commands.Count == 3 && commands[0] == MediaSessionCommand.Toggle &&
                    commands[1] == MediaSessionCommand.Previous && commands[2] == MediaSessionCommand.Next);
            }
        });
        run("Registered playback shortcuts reject conflicts atomically and persist editor choices", () =>
        {
            using var owner = new Form();
            using var rival = new Form();
            var sent = new System.Collections.Generic.List<Keys>();
            var hotkeys = new PlaybackHotkeys(owner.Handle, sent.Add);
            var custom = new[] { Keys.Control | Keys.Alt | Keys.F6, Keys.Control | Keys.Alt | Keys.F7,
                Keys.Control | Keys.Alt | Keys.F8, Keys.Control | Keys.Alt | Keys.F9, Keys.Control | Keys.Alt | Keys.F10 };
            var conflict = Keys.Control | Keys.Alt | Keys.F11;
            bool blocker = Native.RegisterHotKey(rival.Handle, 201, 0x4003, (uint)Keys.F11);
            try
            {
                Require(blocker && hotkeys.Configure(custom, true) == null);
                Require(!Native.RegisterHotKey(rival.Handle, 202, 0x4003, (uint)Keys.F6));
                Require(hotkeys.Receive(0x3000, new IntPtr(((int)Keys.F6 << 16) | 3)) && sent.Count == 1 && sent[0] == Keys.Space);
                var changed = (Keys[])custom.Clone();
                changed[0] = conflict;
                Require(hotkeys.Configure(changed, true) != null && hotkeys.Active(0) == custom[0]);
                changed[0] = custom[1];
                Require(hotkeys.Configure(changed, true) != null && hotkeys.Active(1) == custom[1]);
                using var panel = new ControlPanelForm(new ThemePreferences { Shortcuts = custom }, new ExplorerAppearanceSettings());
                var roundTrip = PlaybackHotkeys.Read(panel.ReadTheme().Serialize());
                for (int i = 0; i < custom.Length; i++) Require(roundTrip[i] == custom[i]);
                var automatic = new Keys[5];
                hotkeys.Configure(automatic, false);
                Require(!hotkeys.Receive(0x3000, new IntPtr(((int)Keys.F6 << 16) | 3)));
                hotkeys.Clear();
                Require(Native.RegisterHotKey(rival.Handle, 202, 0x4003, (uint)Keys.F6));
            }
            finally { hotkeys.Clear(); Native.UnregisterHotKey(rival.Handle, 201); Native.UnregisterHotKey(rival.Handle, 202); }
        });
        run("NetEase follows the album resource's lyrics-side color and both native gradient edges", () =>
        {
            const string header = "V:0.3|M:f0b818;f0b818|L:e8b000;abcd00|R:3060b0;0011ff";
            var sample = NetEaseCoverPalette.FromHeader(header, true);
            var right = Color.FromArgb(48, 96, 176);
            var left = Color.FromArgb(232, 176, 0);
            Require(sample.Color == right && sample.GradientEnd == left);
            Require(NetEaseCoverPalette.FromHeader(header, false).Color == Color.FromArgb(0, 17, 255));
            using var field = ThemePaletteColors.CreateField(ThemePalette.MonochromeGradient, 0, right, ThemeTone.Original, left);
            Require(field.GetPixel(0, 0) == left && field.GetPixel(63, 39) == right);
            Require(NetEaseCoverPalette.FromHeader("M:aaaaaa;aaaaaa", true) == null &&
                NetEaseCoverPalette.FromHeader(header+"|R:ffffff;ffffff", true) == null &&
                NetEaseCoverPalette.CoverUri("https://example.org/album.jpg") == null);
        });
        run("Switching players updates single-color guidance on an open control panel", () =>
        {
            foreach (var palette in new[] { ThemePalette.Artwork, ThemePalette.MonochromeGradient })
            {
                using var form = new ControlPanelForm(new ThemePreferences { Palette = palette }, new ExplorerAppearanceSettings());
                var hint = (Label)typeof(ControlPanelForm).GetField("paletteHint",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(form);
                form.SetPlayer(WallpaperPlayer.QQMusic);
                string qq = hint.Text;
                form.SetPlayer(WallpaperPlayer.NetEase);
                Require(hint.Text.Contains("专辑封面配色") && hint.Text.Contains("上次确认"));
                var source = (ComboBox)form.Controls.Find("ThemeColorSource", true)[0];
                source.SelectedIndex = (int)ThemeColorSource.QQMusic;
                Require(hint.Text == qq && form.ReadTheme().ColorPlayer(WallpaperPlayer.NetEase) == WallpaperPlayer.QQMusic);
                source.SelectedIndex = (int)ThemeColorSource.NetEase;
                form.SetPlayer(WallpaperPlayer.QQMusic);
                Require(hint.Text.Contains("专辑封面配色") && form.ReadTheme().ColorPlayer(WallpaperPlayer.QQMusic) == WallpaperPlayer.NetEase);
                source.SelectedIndex = (int)ThemeColorSource.CurrentPlayer;
                form.SetPlayer(WallpaperPlayer.QQMusic);
                Require(hint.Text == qq);
            }
        });
        run("NetEase rejects stale plugin properties and keeps its cache independent of QQ", () =>
        {
            var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            long stamp = (now.Ticks - 621355968000000000L) / TimeSpan.TicksPerSecond;
            Require(NetEaseAccessibility.ParsePluginFill(stamp + ":000000", now).ToArgb() == Color.Black.ToArgb());
            Require(NetEaseAccessibility.ParsePluginFill((stamp - 8) + ":ff0000", now).IsEmpty);
            Require(NetEaseAccessibility.ParsePluginFill((stamp + 8) + ":ff0000", now).IsEmpty);
            Require(NetEaseAccessibility.ParsePluginFill(stamp + ":red", now).IsEmpty);
            var qq = PlaybackAccent.LastSampledColor;
            PlaybackAccent.NetEase.ConfigureCache(null);
            try
            {
                PlaybackAccent.NetEase.RememberColor(Color.Red);
                Require(PlaybackAccent.LastSampledColor == qq && PlaybackAccent.NetEase.LastSampledColor.ToArgb() == Color.Red.ToArgb());
            }
            finally { PlaybackAccent.NetEase.ConfigureCache(null); }
        });
        run("NetEase lyrics and timeline map from parked bounds to desktop", () =>
        {
            var p = new NetEasePage { HasSongPage = true, SourceBounds = new Rectangle(-2200, 0, 1800, 1000) };
            Require(!p.IsLyrics);
            p.Controls.Add(NetEaseControl.Lyrics, new Rectangle(-1400, 220, 720, 510));
            p.Controls.Add(NetEaseControl.Progress, new Rectangle(-2200, 920, 1800, 4));
            Require(p.IsLyrics && p.Project(NetEaseControl.Progress, new Rectangle(25, 10, 900, 500)) == new Rectangle(25, 470, 900, 2));
        });
        run("NetEase scrolled comments cannot restart the renderer from a minimized source", () =>
        {
            var viewport = new Rectangle(-32000, -32000, 1057, 752);
            Require(!NetEasePage.LyricsVisibleIn(viewport, new Rectangle(-31460, -32514, 431, 434)));
            Require(NetEasePage.LyricsVisibleIn(viewport, new Rectangle(-31460, -31800, 431, 434)));
            Require(!NetEasePage.LyricsVisibleIn(viewport, new Rectangle(-31460, -32430, 431, 434)));
        });
        run("NetEase hands a verified cover-only style picker back to the native player", () =>
        {
            var page = new NetEasePage { HasSongPage = true, StyleHasBackdrop = true };
            var area = new Rectangle(40, 20, 120, 180);
            page.Controls[NetEaseControl.StylePanel] = area;
            Require(!page.NeedsNativeStyleWindow);
            page.StyleOptions.Add(new NetEaseChoice(4, area));
            Require(page.NeedsNativeStyleWindow);
            page.Controls[NetEaseControl.Lyrics] = area;
            Require(!page.NeedsNativeStyleWindow);
            page.Controls.Remove(NetEaseControl.Lyrics);
            page.Minimized = true;
            Require(!page.NeedsNativeStyleWindow);
            page.Minimized = false;
            page.StyleHasBackdrop = false;
            Require(!page.NeedsNativeStyleWindow);
        });
        run("Native comments wait through the old lyrics snapshot and release after navigation", () =>
        {
            var controller = (WallpaperContext)FormatterServices.GetUninitializedObject(typeof(WallpaperContext));
            GC.SuppressFinalize(controller);
            var source = new IntPtr(91);
            Program.SetField(controller, "nativeNavigationAction", NetEaseControl.Comments);
            Program.SetField(controller, "nativeNavigationWindow", source);
            Program.SetField(controller, "nativeNavigationDeadline", DateTime.UtcNow.AddSeconds(4));
            var old = new NetEasePage { HasSongPage = true };
            old.Controls.Add(NetEaseControl.Lyrics, new Rectangle(1, 1, 40, 40));
            Require((bool)Program.Invoke(controller, "WaitingForNativePage", source, old));
            var comments = new NetEasePage { HasSongPage = true };
            comments.Controls.Add(NetEaseControl.CommentsArea, new Rectangle(1, 1, 40, 40));
            Require(!(bool)Program.Invoke(controller, "WaitingForNativePage", source, comments));
            Require(!(bool)Program.Invoke(controller, "WaitingForNativePage", source, old));
            Program.SetField(controller, "nativeNavigationWindow", source);
            Program.SetField(controller, "nativeNavigationDeadline", DateTime.UtcNow.AddSeconds(-1));
            Require(!(bool)Program.Invoke(controller, "WaitingForNativePage", source, old));
        });
        run("NetEase collapse waits for the original library and releases on return or source switch", () =>
        {
            var controller = (WallpaperContext)FormatterServices.GetUninitializedObject(typeof(WallpaperContext));
            GC.SuppressFinalize(controller);
            var source = new IntPtr(92);
            Program.SetField(controller, "nativeNavigationAction", NetEaseControl.CollapseLyrics);
            Program.SetField(controller, "nativeNavigationWindow", source);
            Program.SetField(controller, "nativeNavigationDeadline", DateTime.UtcNow.AddSeconds(5));
            var page = new NetEasePage { HasSongPage = true };
            page.Controls.Add(NetEaseControl.OpenLyrics, new Rectangle(1, 1, 12, 12));
            Require((bool)Program.Invoke(controller, "WaitingForNativePage", source, page));
            page.HasSongPage = false;
            Require(!(bool)Program.Invoke(controller, "WaitingForNativePage", source, page));
            Program.SetField(controller, "nativeNavigationWindow", source);
            Require(!(bool)Program.Invoke(controller, "WaitingForNativePage", new IntPtr(93), null));
        });
        run("NetEase lyric time action rejects a changed timestamp, control or popup", () =>
        {
            var area = new Rectangle(0, 0, 900, 600);
            NetEasePage Page()
            {
                var p = new NetEasePage { Window = new IntPtr(5), Widget = new IntPtr(8), ProcessId = 12,
                    SourceBounds = area, HasSongPage = true, LyricTimeId = 23, LyricTimeSeconds = 120 };
                p.Controls[NetEaseControl.Lyrics] = new Rectangle(30, 50, 420, 300);
                p.Controls[NetEaseControl.LyricTime] = new Rectangle(420, 130, 62, 20);
                return p;
            }
            var previous = Page();
            var live = Page();
            var point = new Point(445, 141);
            previous.Track = live.Track = Tuple.Create("Song A", "Artist", "Album");
            Require(live.MatchesLyricTime(previous, point, area));
            live.Track = Tuple.Create("Song B", "Artist", "Album");
            Require(!live.MatchesLyricTime(previous, point, area));
            live.Track = previous.Track;
            Require(!live.MatchesLyricTime(previous, new Point(100, 141), area));
            live.LyricTimeSeconds++;
            Require(!live.MatchesLyricTime(previous, point, area));
            live = Page(); live.LyricTimeId++;
            Require(!live.MatchesLyricTime(previous, point, area));
            live = Page(); live.Controls[NetEaseControl.QualityPanel] = area;
            Require(!live.MatchesLyricTime(previous, point, area));
            live = Page(); live.Controls[NetEaseControl.LyricTime] = new Rectangle(421, 130, 62, 20);
            Require(!live.MatchesLyricTime(previous, point, area));
        });
        run("NetEase order picker only requests supported native modes", () =>
        {
            foreach (string mode in new[] { "列表循环", "单曲循环", "随机播放", "顺序播放" })
            {
                Require(NetEaseAccessibility.IsStandardOrder(mode));
                Require(!NetEaseAccessibility.SetOrder(IntPtr.Zero, mode, () => false));
            }
            Require(!NetEaseAccessibility.SetOrder(IntPtr.Zero, "心动模式", () => throw new Exception("Unexpected access")));
        });
        run("NetEase queue double-click requires consecutive clicks on the same source and row", () =>
        {
            var controller = (WallpaperContext)FormatterServices.GetUninitializedObject(typeof(WallpaperContext));
            GC.SuppressFinalize(controller);
            bool Click(int window, uint row, long sequence, int x) => (bool)Program.Invoke(controller,
                "IsQueueDoubleClick", new IntPtr(window), row, sequence, new Point(x, 30));
            Require(!Click(1, 7, 1, 30) && !Click(1, 8, 2, 30) && Click(1, 8, 3, 30));
            Require(!Click(1, 8, 4, 30) && !Click(1, 8, 6, 30) && !Click(2, 8, 7, 30));
            Require(!Click(2, 8, 8, 300) && Click(2, 8, 9, 300));
        });
        run("NetEase slows polling only for consecutive bare lyrics in the same source geometry", () =>
        {
            var bounds = new Rectangle(-2176, 0, 1920, 1032);
            NetEasePage Bare()
            {
                var result = new NetEasePage { Window = new IntPtr(21), Widget = new IntPtr(22),
                    ProcessId = 23, HasSongPage = true, SourceBounds = bounds };
                result.Controls.Add(NetEaseControl.Lyrics, bounds);
                return result;
            }
            var previous = Bare();
            var current = Bare();
            Require(!NetEaseMonitor.CanSlowRefresh(null, current) && NetEaseMonitor.CanSlowRefresh(previous, current));
            foreach (var item in new[] { NetEaseControl.Progress, NetEaseControl.Play, NetEaseControl.StylePanel, NetEaseControl.LyricTime })
            {
                current.Controls.Add(item, bounds);
                Require(!NetEaseMonitor.CanSlowRefresh(previous, current) && !NetEaseMonitor.CanSlowRefresh(current, previous));
                current.Controls.Remove(item);
            }
            current.Minimized = true;
            Require(!NetEaseMonitor.CanSlowRefresh(previous, current));
            current.Minimized = false;
            current.SourceBounds = new Rectangle(0, 0, 1920, 1032);
            Require(!NetEaseMonitor.CanSlowRefresh(previous, current));
            current.SourceBounds = bounds;
            current.Widget = new IntPtr(24);
            Require(!NetEaseMonitor.CanSlowRefresh(previous, current));
        });
        run("NetEase keeps capture through one incomplete page but releases a settled ordinary view", () =>
        {
            var window = new IntPtr(40);
            int reads = 0, changes = 0;
            var monitor = new NetEaseMonitor(hwnd =>
            {
                int n = Interlocked.Increment(ref reads);
                var result = new NetEasePage { Window = hwnd };
                if (n == 1 || n == 3)
                {
                    result.HasSongPage = true;
                    result.Controls.Add(NetEaseControl.Lyrics, new Rectangle(1, 1, 10, 10));
                }
                return result;
            }, (h, c, f) => false);
            monitor.PageChanged += () => Interlocked.Increment(ref changes);
            try
            {
                monitor.Request(window, false);
                Require(SpinWait.SpinUntil(() => Thread.VolatileRead(ref changes) == 1, 2000));
                monitor.LyricScrollHint(window);
                // The read counter advances before the worker publishes recovered input bounds.
                Require(SpinWait.SpinUntil(() => Thread.VolatileRead(ref reads) == 3 &&
                    monitor.Latest(window)?.IsLyrics == true, 2000));
                Require(changes == 1);
                monitor.LyricScrollHint(window);
                Require(SpinWait.SpinUntil(() => Thread.VolatileRead(ref changes) == 2, 2000));
                Require(reads == 5 && monitor.Latest(window)?.IsLyrics == false);
            }
            finally { monitor.Reset(); }
        });
        run("NetEase separates missing lyric subtrees from confirmed navigation", () =>
        {
            var window = new IntPtr(47);
            var lyrics = new NetEasePage { Window = window, HasSongPage = true };
            lyrics.Controls[NetEaseControl.Lyrics] = new Rectangle(10, 10, 100, 40);
            var partial = new NetEasePage { Window = window, HasSongPage = true, MissedSubtree = true };
            var missingList = new NetEasePage { Window = window, HasSongPage = true };
            var comments = new NetEasePage { Window = window, HasSongPage = true };
            comments.Controls[NetEaseControl.CommentsArea] = new Rectangle(10, 10, 100, 40);
            int reads = 0, checks = 0;
            var monitor = new NetEaseMonitor(h => {
                int pass = Interlocked.Increment(ref reads);
                return pass == 1 ? lyrics : pass <= 3 ? partial : pass <= 5 ? missingList : comments;
            }, (h, c, valid) => false, last => Interlocked.Increment(ref checks) == 1 && last == lyrics);
            try
            {
                monitor.Request(window, false);
                Require(SpinWait.SpinUntil(() => monitor.Latest(window) == lyrics, 2000));
                monitor.LyricScrollHint(window);
                Require(SpinWait.SpinUntil(() => Thread.VolatileRead(ref checks) == 1, 2000));
                Require(monitor.KeepExistingCapture(window, out var input) && input == null);
                monitor.LyricScrollHint(window);
                Require(SpinWait.SpinUntil(() => Thread.VolatileRead(ref checks) == 2, 2000));
                Require(monitor.KeepExistingCapture(window, out input) && input == null);
                typeof(NetEaseMonitor).GetField("lastLyricsCheck", System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance).SetValue(monitor, -16000L);
                Require(!monitor.KeepExistingCapture(window, out input) && input == null);
                monitor.LyricScrollHint(window);
                Require(SpinWait.SpinUntil(() => monitor.Latest(window) == comments, 2000));
                Require(!monitor.KeepExistingCapture(window, out input) && input == comments && checks == 2);
            }
            finally { monitor.Reset(); }
        });
        run("NetEase keeps a verified renderer through expired controls without reusing them for input", () =>
        {
            var window = new IntPtr(47);
            var lyrics = new NetEasePage { Window = window, HasSongPage = true };
            lyrics.Controls[NetEaseControl.Lyrics] = new Rectangle(10, 10, 100, 40);
            var ordinary = new NetEasePage { Window = window };
            ordinary.Controls[NetEaseControl.OpenLyrics] = new Rectangle(0, 0, 10, 10);
            int reads = 0, verified = 0;
            var monitor = new NetEaseMonitor(h => {
                int pass = Interlocked.Increment(ref reads);
                return pass == 1 ? lyrics : pass == 2 ? null : ordinary;
            }, (h, c, valid) => false, previous => { Interlocked.Increment(ref verified); return previous == lyrics; });
            try
            {
                monitor.Request(window, false);
                Require(SpinWait.SpinUntil(() => monitor.Latest(window) == lyrics, 2000));
                const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                typeof(NetEaseMonitor).GetField("completed", fields).SetValue(monitor, -4000L);
                Require(monitor.Latest(window) == null && monitor.KeepExistingCapture(window, out var stale) && stale == null);
                typeof(NetEaseMonitor).GetField("lastLyricsCheck", fields).SetValue(monitor, -16000L);
                Require(!monitor.KeepExistingCapture(window, out _));
                monitor.LyricScrollHint(window);
                Require(SpinWait.SpinUntil(() => monitor.KeepExistingCapture(window, out _), 2000));
                Require(verified == 1 && monitor.Latest(window) == null && !monitor.KeepExistingCapture(new IntPtr(48), out _));
                monitor.LyricScrollHint(window);
                Require(SpinWait.SpinUntil(() => monitor.Latest(window) == ordinary, 2000));
                Require(!monitor.KeepExistingCapture(window, out var observed) && observed == ordinary);
                monitor.Reset();
                Require(!monitor.KeepExistingCapture(window, out _));
            }
            finally { monitor.Reset(); }
        });
        run("NetEase rechecks an ordinary page after a structure event races a lyrics read", () =>
        {
            var source = new IntPtr(119);
            var lyric = new NetEasePage { Window = source, HasSongPage = true };
            lyric.Controls.Add(NetEaseControl.Lyrics, new Rectangle(0, 0, 100, 100));
            var ordinary = new NetEasePage { Window = source };
            ordinary.Controls.Add(NetEaseControl.OpenLyrics, new Rectangle(0, 0, 20, 20));
            using var entered = new ManualResetEvent(false);
            using var release = new ManualResetEvent(false);
            int reads = 0, changes = 0;
            var monitor = new NetEaseMonitor(h =>
            {
                int pass = Interlocked.Increment(ref reads);
                if (pass == 2) { entered.Set(); release.WaitOne(2000); }
                return pass < 3 ? lyric : ordinary;
            }, (h, c, f) => false);
            monitor.PageChanged += () => Interlocked.Increment(ref changes);
            try
            {
                monitor.Request(source, false);
                Require(SpinWait.SpinUntil(() => monitor.Latest(source)?.IsLyrics == true, 1200));
                monitor.StructureHint(source);
                Require(entered.WaitOne(1200));
                for (int i = 0; i < 40; i++) monitor.StructureHint(source);
                release.Set();
                Require(SpinWait.SpinUntil(() => monitor.Latest(source)?.IsLyrics == false, 1100));
                Thread.Sleep(550);
                Require(reads == 3 && changes == 2);
            }
            finally { release.Set(); monitor.Reset(); }
        });
        run("NetEase single hover survives an in-flight read and a late native toolbar", () =>
        {
            using var sampling = new ManualResetEvent(false);
            using var release = new ManualResetEvent(false);
            int reads = 0;
            var window = new IntPtr(36);
            var monitor = new NetEaseMonitor(hwnd =>
            {
                int index = Interlocked.Increment(ref reads);
                var result = new NetEasePage { Window = hwnd, HasSongPage = true };
                result.Controls.Add(NetEaseControl.Lyrics, new Rectangle(10, 10, 20, 20));
                if (index == 2) { sampling.Set(); release.WaitOne(2000); }
                if (index >= 4) result.Controls.Add(NetEaseControl.Play, new Rectangle(30, 10, 10, 10));
                return result;
            }, (h, c, f) => false);
            try
            {
                monitor.Request(window, false);
                Require(SpinWait.SpinUntil(() => monitor.Latest(window) != null, 2000));
                monitor.StructureHint(window);
                Require(sampling.WaitOne(2000));
                for (int i = 0; i < 8; i++) monitor.ToolbarHint(window);
                release.Set();
                Require(SpinWait.SpinUntil(() => monitor.Latest(window)?.Controls.ContainsKey(NetEaseControl.Play) == true, 2000));
                Require(reads == 4);
            }
            finally { release.Set(); monitor.Reset(); }
        });
        run("NetEase leaves a hidden toolbar idle after one confirmation", () =>
        {
            var window = new IntPtr(38);
            int reads = 0;
            var monitor = new NetEaseMonitor(hwnd =>
            {
                Interlocked.Increment(ref reads);
                var result = new NetEasePage { Window = hwnd, HasSongPage = true };
                result.Controls.Add(NetEaseControl.Lyrics, new Rectangle(10, 10, 20, 20));
                return result;
            }, (h, c, f) => false);
            try
            {
                monitor.Request(window, false);
                Require(SpinWait.SpinUntil(() => monitor.Latest(window) != null, 2000));
                monitor.ToolbarHint(window);
                Require(SpinWait.SpinUntil(() => Thread.VolatileRead(ref reads) == 3, 2000));
                Thread.Sleep(300);
                Require(Thread.VolatileRead(ref reads) == 3);
            }
            finally { monitor.Reset(); }
        });
        run("NetEase scroll schedules a trailing read while the original scan is busy", () =>
        {
            using var entered = new ManualResetEvent(false);
            using var release = new ManualResetEvent(false);
            using var trailing = new ManualResetEvent(false);
            int count = 0;
            var monitor = new NetEaseMonitor(hwnd =>
            {
                if (Interlocked.Increment(ref count) == 1) { entered.Set(); release.WaitOne(2000); }
                else trailing.Set();
                return new NetEasePage { Window = hwnd };
            }, (h, action, current) => false);
            var source = new IntPtr(99);
            monitor.Request(source, false);
            Require(entered.WaitOne(2000));
            for (int i = 0; i < 8; i++) monitor.LyricScrollHint(source);
            release.Set();
            Require(trailing.WaitOne(2000) && count == 2);
            monitor.Reset();
        });
        run("NetEase accepts exactly one live row inside its clipped panel", () =>
        {
            var page = new NetEasePage { SourceBounds = new Rectangle(-900, 0, 900, 600) };
            var work = new Rectangle(0, 0, 900, 600);
            var inside = new Point(130, 140);
            var row = new NetEaseChoice(42, new Rectangle(-800, 100, 80, 50));
            page.QueueRows.Add(row);
            Require(page.ChoiceAt(NetEaseControl.QueuePanel, inside, work)?.Id == 42);
            Require(page.ChoiceAt(NetEaseControl.QualityPanel, inside, work) == null);
            Require(page.ChoiceAt(NetEaseControl.QueuePanel, new Point(130, 151), work) == null);
            page.QueueRows.Add(new NetEaseChoice(17, row.Bounds));
            Require(page.ChoiceAt(NetEaseControl.QueuePanel, inside, work) == null);
            Require(!AccessoryWindowCoordinator.IsNetEaseMenu(IntPtr.Zero, IntPtr.Zero));
        });
        run("NetEase style panel owns its options independently of playback and queue", () =>
        {
            var work = new Rectangle(0, 0, 900, 600);
            var page = new NetEasePage { SourceBounds = work };
            var tile = new Rectangle(550, 220, 90, 60);
            page.Controls[NetEaseControl.StylePanel] = new Rectangle(500, 0, 400, 600);
            page.StyleOptions.Add(new NetEaseChoice(73, tile));
            page.QueueRows.Add(new NetEaseChoice(12, tile));
            Require(page.HasPopup && page.ChoiceAt(NetEaseControl.StylePanel, Center(tile), work)?.Id == 73);
            Require(page.ChoiceAt(NetEaseControl.StylePanel, new Point(550, 281), work) == null);
            Require(page.ChoiceAt(NetEaseControl.Style, Center(tile), work) == null);
            page.StyleOptions.Add(new NetEaseChoice(74, tile));
            Require(page.ChoiceAt(NetEaseControl.StylePanel, Center(tile), work) == null);
        });
        run("NetEase ignores a scan that completes after switching source", () =>
        {
            using var started = new ManualResetEvent(false);
            using var release = new ManualResetEvent(false);
            using var ended = new ManualResetEvent(false);
            int calls = 0;
            var monitor = new NetEaseMonitor(h => {
                started.Set(); release.WaitOne(2000); var result = new NetEasePage { Window = h };
                result.Controls.Add(NetEaseControl.OpenLyrics, new Rectangle(1, 1, 10, 10));
                result.Controls.Add(NetEaseControl.Play, new Rectangle(30, 1, 10, 10));
                ended.Set(); return result;
            }, (h, action, current) => { Interlocked.Increment(ref calls); return true; });
            var old = new IntPtr(21);
            monitor.Request(old, true); Require(started.WaitOne(2000));
            monitor.Reset(); release.Set(); Require(ended.WaitOne(2000));
            Require(monitor.Latest(old) == null && calls == 0);
        });
    }

    private static WallpaperContext ControllerFor(NetEasePage page)
    {
        var controller = (WallpaperContext)FormatterServices.GetUninitializedObject(typeof(WallpaperContext));
        GC.SuppressFinalize(controller);
        var monitor = new NetEaseMonitor(_ => page, (h, c, f) => false);
        monitor.Request(page.Window, false);
        for (int i = 0; i < 25 && monitor.Latest(page.Window) == null; i++) Thread.Sleep(15);
        Program.SetField(controller, "qqWindow", page.Window);
        Program.SetField(controller, "qqWindowProcessIdSource", page.Window);
        Program.SetField(controller, "qqWindowProcessId", page.ProcessId);
        Program.SetField(controller, "enabled", true);
        Program.SetField(controller, "embedded", true);
        Program.SetField(controller, "selectedPlayer", WallpaperPlayer.NetEase);
        Program.SetField(controller, "netEase", monitor);
        return controller;
    }

    private static Point Center(Rectangle bounds)
    { return new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2); }

    private static int MenuCheck(NetEasePage page, NetEaseControl launcher)
    {
        var work = Screen.PrimaryScreen.WorkingArea;
        var anchor = page.Project(launcher, work);
        if (!page.IsLyrics || anchor.IsEmpty || page.Minimized) return 4;
        var controller = ControllerFor(page);
        var coordinator = new AccessoryWindowCoordinator(() => page.Window, () => 0,
            m => { }, new InteractionDiagnostics());
        Program.SetField(controller, "accessories", coordinator);
        bool click(WallpaperContext current, Point point) =>
            (bool)Program.Invoke(current, "RouteNetEase", 0x0201u, point, work, (short)0);
        if (!click(controller, Center(anchor))) return 5;
        if (launcher == NetEaseControl.More)
        {
            try
            {
                for (int i = 0; i < 40 && coordinator.Surfaces.Length == 0; i++) Thread.Sleep(100);
                var surfaces = coordinator.Surfaces;
                if (surfaces.Length != 1 || !AccessoryWindowCoordinator.IsNetEaseMenu(surfaces[0].Window, page.Window) ||
                    !work.Contains(surfaces[0].Bounds)) return 6;
                click(controller, new Point(work.Left + 12, work.Top + 12));
                for (int i = 0; i < 20 && Native.IsWindowVisible(surfaces[0].Window); i++) Thread.Sleep(80);
                if (Native.IsWindowVisible(surfaces[0].Window)) return 7;
                Console.WriteLine("More menu opened from desktop, verified source ownership and placement, dismissed.");
                return 0;
            }
            finally { coordinator.CancelPendingQQPopupPresentation(); coordinator.DismissNetEaseMenus(page.Window); }
        }
        var panel = launcher == NetEaseControl.Quality ? NetEaseControl.QualityPanel :
            launcher == NetEaseControl.Style ? NetEaseControl.StylePanel : NetEaseControl.QueuePanel;
        NetEasePage open = null;
        for (int i = 0; i < 18; i++)
        {
            Thread.Sleep(120);
            open = NetEaseAccessibility.Read(page.Window);
            if (open != null && open.Controls.ContainsKey(panel) &&
                (panel != NetEaseControl.StylePanel || open.StyleHasBackdrop && open.StyleOptions.Count > 0 &&
                    open.Controls.ContainsKey(NetEaseControl.StyleScroll))) break;
        }
        if (open == null || !open.Controls.ContainsKey(panel)) return 8;
        var controls = ControllerFor(open);
        var options = panel == NetEaseControl.QualityPanel ? open.QualityOptions :
            panel == NetEaseControl.StylePanel ? open.StyleOptions : open.QueueRows;
        try
        {
            if (options.Count == 0 || panel == NetEaseControl.QueuePanel && !open.QueueHasBackdrop ||
                panel == NetEaseControl.StylePanel && (!open.StyleHasBackdrop || !open.Controls.ContainsKey(NetEaseControl.StyleScroll))) return 9;
            if (panel == NetEaseControl.StylePanel && NetEaseInput.Seek(open, .5, () => true)) return 14;
            var pos = Center(open.Project(options[0].Bounds, work));
            if (NetEaseAccessibility.SelectChoice(page.Window, panel, 0, pos, work, () => true)) return 10;
            var viewport = open.Project(panel == NetEaseControl.QueuePanel ? NetEaseControl.QueueScroll :
                panel == NetEaseControl.StylePanel ? NetEaseControl.StyleScroll : panel, work);
            if (!(bool)Program.Invoke(controls, "RouteNetEase", 0x020au, Center(viewport), work, (short)-120)) return 11;
            bool scrolled = panel != NetEaseControl.StylePanel;
            Thread.Sleep(220);
            for (int i = 0; !scrolled && i < 6; i++)
            {
                var moved = NetEaseAccessibility.Read(page.Window);
                scrolled = moved != null && moved.StyleOptions.Exists(item => options.Exists(
                    prior => prior.Id == item.Id && prior.Bounds.Top != item.Bounds.Top));
                if (!scrolled) Thread.Sleep(80);
            }
            Program.Invoke(controls, "RouteNetEase", 0x020au, Center(viewport), work, (short)120);
            if (!scrolled) return 13;
            Console.WriteLine("Desktop opened {0}; verified {1} visible options, rejected stale identity, routed native wheel.", panel, options.Count);
        }
        finally
        {
            var outside = new Point(work.Left + 12, work.Top + 12);
            if (!open.Project(panel, work).Contains(outside)) click(controls, outside);
        }
        for (int i = 0; i < 14; i++)
        {
            Thread.Sleep(150);
            var after = NetEaseAccessibility.Read(page.Window);
            if (after != null && after.IsLyrics && !after.Controls.ContainsKey(panel))
            { Console.WriteLine("Desktop backdrop dismissal returned to lyrics."); return 0; }
        }
        return 12;
    }

    private static int LyricTimeCheck(NetEasePage page, int duration)
    {
        if (!page.Playing.HasValue || !page.PositionFraction.HasValue || duration <= 0 || !page.IsLyrics) return 4;
        double originalPosition = page.PositionFraction.Value;
        bool originalPlaying = page.Playing.Value;
        var work = Screen.PrimaryScreen.WorkingArea;
        var list = page.Project(NetEaseControl.Lyrics, work);
        var ctl = ControllerFor(page);
        short delta = originalPosition < .25 ? (short)-120 : (short)120;
        NetEasePage selected = null;
        bool landed = false, restored = false;
        void RevealTransport()
        {
            var play = page.Project(NetEaseControl.Play, work);
            if (!play.IsEmpty) NetEaseInput.Post(page, Center(play), work, 0x0200, IntPtr.Zero);
            Thread.Sleep(150);
        }
        try
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (!(bool)Program.Invoke(ctl, "RouteNetEase", 0x020Au, Center(list), work, delta)) break;
                Thread.Sleep(160);
                var candidate = NetEaseAccessibility.Read(page.Window);
                if (candidate != null && candidate.Controls.ContainsKey(NetEaseControl.LyricTime) &&
                    Math.Abs(candidate.LyricTimeSeconds - duration * originalPosition) > 3)
                { selected = candidate; break; }
            }
            if (selected == null) return 5;
            Thread.Sleep(250);
            selected = NetEaseAccessibility.Read(page.Window);
            if (selected == null || !selected.Controls.ContainsKey(NetEaseControl.LyricTime)) return 5;
            int seconds = selected.LyricTimeSeconds;
            var pos = Center(selected.Project(NetEaseControl.LyricTime, work));
            if (!(bool)Program.Invoke(ControllerFor(selected), "RouteNetEase", 0x0201u, pos, work, (short)0)) return 6;
            Thread.Sleep(550);
            RevealTransport();
            var after = NetEaseAccessibility.Read(page.Window);
            landed = after?.Playing == true && after.PositionFraction.HasValue &&
                Math.Abs(after.PositionFraction.Value * duration - seconds) < 1.8;
            Console.WriteLine("Native lyric button seconds={0}, observed seconds={1:F1}, playing={2}", seconds,
                after?.PositionFraction * duration, after?.Playing);
        }
        finally
        {
            RevealTransport();
            var live = NetEaseAccessibility.Read(page.Window);
            if (live?.Playing.HasValue == true && live.Playing.Value != originalPlaying)
                NetEaseAccessibility.Invoke(page.Window, NetEaseControl.Play, () => PlayerWindows.IsNetEase(page.Window, page.ProcessId));
            live = NetEaseAccessibility.Read(page.Window);
            if (NetEaseInput.Seek(live, originalPosition, () => PlayerWindows.IsNetEase(page.Window, page.ProcessId)))
            {
                Thread.Sleep(220);
                var end = NetEaseAccessibility.Read(page.Window);
                restored = end?.Playing == originalPlaying && end.PositionFraction.HasValue &&
                    Math.Abs(end.PositionFraction.Value - originalPosition) < .02;
            }
            Console.WriteLine("Original playback and position restored=" + restored);
        }
        return landed && restored ? 0 : 7;
    }

    private static int CollapseCheck(NetEasePage original)
    {
        var work = Screen.PrimaryScreen.WorkingArea;
        if (!original.IsLyrics || !work.IntersectsWith(original.SourceBounds) || original.HasPopup) return 4;
        var ctl = ControllerFor(original);
        using var dispatch = (Form)Activator.CreateInstance(typeof(WallpaperContext).GetNestedType("HiddenWindow",
            System.Reflection.BindingFlags.NonPublic), new object[] { (Action)(() => { }) });
        _ = dispatch.Handle;
        Program.SetField(ctl, "window", dispatch);
        Program.Invoke(ctl, "CaptureSourceState");
        bool restoredLyrics = false;
        try
        {
            var bounds = original.SourceBounds;
            if (!Native.SetWindowPos(original.Window, IntPtr.Zero, work.Left - bounds.Width - 200, bounds.Top,
                bounds.Width, bounds.Height, 0x14)) return 5;
            Thread.Sleep(180);
            var parked = NetEaseAccessibility.Read(original.Window);
            if (parked == null || parked.SourceBounds.IntersectsWith(work) || !parked.Controls.ContainsKey(NetEaseControl.CollapseLyrics)) return 6;
            var monitor = new NetEaseMonitor(_ => parked, (h, action, current) => false);
            monitor.Request(parked.Window, false);
            for (int i = 0; i < 25 && monitor.Latest(parked.Window) == null; i++) Thread.Sleep(15);
            Program.SetField(ctl, "netEase", monitor);
            if (!(bool)Program.Invoke(ctl, "RouteNetEase", 0x0201u, Center(parked.Project(NetEaseControl.CollapseLyrics, work)), work, (short)0)) return 7;
            Application.DoEvents();
            var timeout = Stopwatch.StartNew();
            while (timeout.ElapsedMilliseconds < 6000)
            {
                var live = NetEaseAccessibility.Read(original.Window);
                if (live != null && !live.HasSongPage && live.Controls.ContainsKey(NetEaseControl.OpenLyrics) &&
                    live.SourceBounds.IntersectsWith(work) && Native.IsWindowVisible(original.Window) &&
                    !(bool)Program.Invoke(ctl, "WaitingForNativePage", original.Window, live))
                {
                    Console.WriteLine("Desktop collapse restored the parked native window and reached its ordinary page.");
                    break;
                }
                Thread.Sleep(125);
            }
            if (timeout.ElapsedMilliseconds >= 6000) return 8;
        }
        finally
        {
            Program.Invoke(ctl, "RestoreSourceState", true);
            var live = NetEaseAccessibility.Read(original.Window);
            if (live?.IsLyrics == true) restoredLyrics = true;
            else if (NetEaseAccessibility.Invoke(original.Window, NetEaseControl.OpenLyrics, () => true))
            {
                for (int i = 0; i < 20; i++)
                {
                    Thread.Sleep(125);
                    if (NetEaseAccessibility.Read(original.Window)?.IsLyrics == true) { restoredLyrics = true; break; }
                }
            }
            Console.WriteLine("Original lyrics restored=" + restoredLyrics);
        }
        return restoredLyrics ? 0 : 9;
    }

    private static int OrderPickerCheck(NetEasePage page, string requested)
    {
        if (!page.Controls.ContainsKey(NetEaseControl.Order) || !NetEaseAccessibility.IsStandardOrder(requested)) return 4;
        var ctl = ControllerFor(page);
        using var dispatch = (Form)Activator.CreateInstance(typeof(WallpaperContext).GetNestedType("HiddenWindow",
            System.Reflection.BindingFlags.NonPublic), new object[] { (Action)(() => { }) });
        using var picker = new PlaybackModeOverlayForm();
        using var notification = new NotifyIcon();
        var handle = dispatch.Handle;
        Program.SetField(ctl, "window", dispatch);
        Program.SetField(ctl, "tray", notification);
        Program.SetField(ctl, "playbackModeOverlay", picker);
        picker.ModeRequested += mode => Program.Invoke(ctl, "QueueSetPlaybackMode", mode);
        var work = Screen.PrimaryScreen.WorkingArea;
        if (!(bool)Program.Invoke(ctl, "RouteNetEase", 0x0201u, Center(page.Project(NetEaseControl.Order, work)), work, (short)0)) return 5;
        Application.DoEvents();
        if (!picker.Visible) return 6;
        foreach (Control layout in picker.Controls)
            foreach (Control control in layout.Controls)
                if (control is Button button && (string)button.Tag == requested) button.PerformClick();
        if (picker.Visible) return 7;
        var end = Stopwatch.StartNew();
        while (end.ElapsedMilliseconds < 4800)
        {
            Thread.Sleep(110);
            Application.DoEvents();
            if (NetEaseAccessibility.Read(page.Window)?.OrderMode == requested)
            { Console.WriteLine("Native mode confirmed after selecting the desktop button: " + requested); return 0; }
        }
        return 8;
    }

    private static int DragCheck(NetEasePage page, bool hold = false)
    {
        if (page.PositionFraction == null || !page.IsLyrics || page.Minimized) return 4;
        if (hold && page.Playing != false) return 4;
        double before = page.PositionFraction.Value;
        double goal = before > .5 ? before - .12 : before + .12;
        var controller = ControllerFor(page);
        var work = Screen.PrimaryScreen.WorkingArea;
        var rail = page.Project(NetEaseControl.Progress, work);
        var start = new Point(rail.Left + (int)(before * (rail.Width - 1)), rail.Top + rail.Height / 2);
        var end = new Point(rail.Left + (int)(goal * (rail.Width - 1)), start.Y);
        if (!(bool)Program.Invoke(controller, "RouteNetEase", 0x0201u, start, work, (short)0)) return 5;
        Program.DispatchFixturePointer(controller, 0x0200, end);
        var during = NetEaseAccessibility.Read(page.Window);
        if (!during.PositionFraction.HasValue || Math.Abs(during.PositionFraction.Value - before) > .035) return 6;
        if (hold)
        {
            var monitor = new NetEaseMonitor();
            Program.SetField(controller, "netEase", monitor);
            for (int i = 0; i < 9; i++) { monitor.Request(page.Window, false); Thread.Sleep(750); }
            var idle = monitor.Latest(page.Window);
            Console.WriteLine("Stationary drag: native toolbar hidden=" + (idle?.IsLyrics == true && !idle.Controls.ContainsKey(NetEaseControl.Progress)));
            if (idle == null || !idle.IsLyrics || idle.Controls.ContainsKey(NetEaseControl.Progress)) return 8;
        }
        Program.DispatchFixturePointer(controller, 0x0202, end, true);
        bool committed = false, restored = false;
        try
        {
            for (int i = 0; i < 15; i++)
            {
                Thread.Sleep(100);
                var after = NetEaseAccessibility.Read(page.Window);
                if (after?.PositionFraction != null && Math.Abs(after.PositionFraction.Value - goal) < .035)
                {
                    committed = true;
                    Console.WriteLine("Drag start={0:F3} moving={1:F3} target={2:F3} released={3:F3}", before, during.PositionFraction, goal, after.PositionFraction);
                    break;
                }
            }
        }
        finally
        {
            int originalX = rail.Left + (int)Math.Round(before * (rail.Width - 1));
            bool posted = NetEaseInput.CommitDrag(page, rail, work, originalX, NetEaseAccessibility.Read,
                live => PlayerWindows.IsNetEase(live.Window, page.ProcessId));
            for (int i = 0; posted && i < 16 && !restored; i++)
            {
                Thread.Sleep(120);
                var after = NetEaseAccessibility.Read(page.Window);
                restored = after?.PositionFraction != null && Math.Abs(after.PositionFraction.Value - before) < .002 &&
                    after.Playing == page.Playing;
                if (!restored && after?.IsLyrics == true && !after.Controls.ContainsKey(NetEaseControl.Progress))
                    NetEaseInput.Post(after, start, work, 0x0200, IntPtr.Zero);
            }
            Console.WriteLine("Original position restored=" + restored);
        }
        return committed && restored ? 0 : 7;
    }

    private static int SwitchedTrackSeekCheck(NetEasePage original)
    {
        if (!original.IsLyrics || original.Track == null || original.Playing != false || original.OrderMode != "列表循环" ||
            !original.PositionFraction.HasValue) return 4;
        var work = Screen.PrimaryScreen.WorkingArea;
        var rail = original.Project(NetEaseControl.Progress, work);
        if (rail.Width < 2) return 4;
        bool owned() => PlayerWindows.IsNetEase(original.Window, original.ProcessId);
        NetEasePage wait(Func<NetEasePage, bool> match)
        {
            for (int i = 0; i < 20 && owned(); i++)
            {
                var page = NetEaseAccessibility.Read(original.Window);
                if (page?.IsLyrics == true)
                {
                    if (match(page)) return page;
                    if (!page.Controls.ContainsKey(NetEaseControl.Play))
                    {
                        var point = new Point(work.Left + work.Width / 2 + (i % 2) * 12, work.Bottom - 25);
                        NetEaseInput.Post(page, point, work, 0x0200, IntPtr.Zero);
                    }
                }
                Thread.Sleep(100);
            }
            throw new InvalidOperationException("Timed out while verifying a native song change.");
        }
        void pauseIfPlaying(NetEasePage page)
        {
            if (page.Playing == true && !NetEaseAccessibility.Invoke(page.Window, NetEaseControl.Play, owned))
                throw new InvalidOperationException("Could not pause the selected track.");
        }
        var controller = ControllerFor(original);
        var start = new Point(rail.Left + (int)Math.Round((rail.Width - 1) * original.PositionFraction.Value), rail.Top + rail.Height / 2);
        var end = new Point(rail.Left + (int)Math.Round((rail.Width - 1) * .72), start.Y);
        if (!(bool)Program.Invoke(controller, "RouteNetEase", 0x0201u, start, work, (short)0)) return 5;
        Program.DispatchFixturePointer(controller, 0x0200, end);
        Tuple<string, string, string> nextTrack = null;
        bool safe = false;
        if (!NetEaseAccessibility.Invoke(original.Window, NetEaseControl.Next, owned)) return 5;
        try
        {
            var next = wait(p => p.Track != null && !p.SameTrack(original) && p.Playing.HasValue);
            nextTrack = next.Track;
            pauseIfPlaying(next);
            next = wait(p => Equals(p.Track, nextTrack) && p.Playing == false && p.PositionFraction.HasValue);
            double before = next.PositionFraction.Value;
            Program.DispatchFixturePointer(controller, 0x0202, end, true);
            safe = true;
            var after = next;
            for (int i = 0; i < 12 && safe; i++)
            {
                Thread.Sleep(180);
                after = wait(p => Equals(p.Track, nextTrack) && p.PositionFraction.HasValue);
                safe = after.Playing == false && Math.Abs(after.PositionFraction.Value - before) <= .002;
            }
            Console.WriteLine("Real controller release on changed song: before={0}, after={1}", before, after.PositionFraction);
            if (!safe) NetEaseInput.Seek(after, before, owned);
        }
        finally
        {
            var current = wait(p => p.Track != null && p.Controls.ContainsKey(NetEaseControl.Previous));
            if (!current.SameTrack(original))
            {
                if ((nextTrack != null && !Equals(current.Track, nextTrack)) ||
                    !NetEaseAccessibility.Invoke(original.Window, NetEaseControl.Previous, owned))
                    throw new InvalidOperationException("Cannot return to original song.");
            }
            var back = wait(p => p.SameTrack(original) && p.Playing.HasValue);
            pauseIfPlaying(back);
            back = wait(p => p.SameTrack(original) && p.Playing == false && p.PositionFraction.HasValue);
            if (!NetEaseInput.Seek(back, original.PositionFraction.Value, owned)) throw new InvalidOperationException("Cannot restore original song position.");
            wait(p => p.SameTrack(original) && p.Playing == false &&
                p.OrderMode == original.OrderMode && p.PositionFraction.HasValue &&
                Math.Abs(p.PositionFraction.Value - original.PositionFraction.Value) <= .002);
            Console.WriteLine("Original song, pause, order and position restored.");
        }
        return safe ? 0 : 7;
    }

    private static int NativeVolumeCheck(NetEasePage page)
    {
        var work = Screen.PrimaryScreen.WorkingArea;
        var anchor = page.Project(NetEaseControl.Volume, work);
        Func<bool> current = () => PlayerWindows.IsNetEase(page.Window, page.ProcessId);
        if (anchor.IsEmpty || !page.IsLyrics || NetEaseAccessibility.ApplyVolume(page, current, null, out float start) !=
            DirectActionResult.Delivered || !AudioSessionVolume.TryGet(page.ProcessId, out float mixer)) return 4;
        var ctl = ControllerFor(page);
        const System.Reflection.BindingFlags instance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var dispatcher = typeof(WallpaperContext).GetNestedType("HiddenWindow", System.Reflection.BindingFlags.NonPublic);
        using (var form = (Form)Activator.CreateInstance(dispatcher, new object[] { (Action)(() => { }) }))
        using (var overlay = new VolumeOverlayForm())
        {
            var handle = form.Handle;
            Program.SetField(ctl, "window", form);
            Program.SetField(ctl, "volumeOverlay", overlay);
            var callback = typeof(WallpaperContext).GetMethod("OnVolumeRequested", instance);
            overlay.VolumeRequested += (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), ctl, callback);
            bool idle() => !(bool)typeof(WallpaperContext).GetField("volumeBusy", instance).GetValue(ctl);
            bool wait(Func<bool> condition)
            {
                var elapsed = Stopwatch.StartNew();
                do { Application.DoEvents(); if (condition()) return true; Thread.Sleep(12); }
                while (elapsed.ElapsedMilliseconds < 12000);
                return false;
            }
            void check(float expected)
            {
                if (!wait(() => idle() && overlay.Visible && overlay.AccessibleName == "网易云音量") ||
                    NetEaseAccessibility.ApplyVolume(page, current, null, out float read) != DirectActionResult.Delivered ||
                    Math.Abs(read - expected) > .005f || !AudioSessionVolume.TryGet(page.ProcessId, out float now) ||
                    Math.Abs(now - mixer) > .001f) throw new InvalidOperationException("Unexpected native or Windows volume at " + expected);
            }
            try
            {
                if (!(bool)Program.Invoke(ctl, "RouteNetEase", 0x0201u, Center(anchor), work, (short)0)) return 5;
                check(start);
                short wheel = start <= .75f ? (short)120 : (short)-120;
                if (!(bool)Program.Invoke(ctl, "RouteNetEase", 0x020Au, Center(anchor), work, wheel)) return 6;
                check(start + wheel / 120f * .05f);
                var pointer = typeof(VolumeOverlayForm).GetMethod("SetFromPointer", instance);
                foreach (int y in new[] { 95, 62, 59 }) pointer.Invoke(overlay, new object[] { y });
                check(.68f);
                Console.WriteLine("Desktop native volume: start={0} wheel={1} drag=0.68 Windows={2}", start, start + wheel / 120f * .05f, mixer);
            }
            finally
            {
                Program.Invoke(ctl, "ResetNetEaseVolume");
                if (!wait(idle) || NetEaseAccessibility.ApplyVolume(page, current, _ => start, out float back) !=
                    DirectActionResult.Delivered || Math.Abs(back - start) > .005f)
                    throw new InvalidOperationException("Could not restore original volume.");
                Console.WriteLine("Restored native volume=" + start);
            }
        }
        return 0;
    }

    internal static int Probe(string[] args)
    {
        var source = PlayerWindows.NetEaseMain();
        if (source == IntPtr.Zero) { Console.WriteLine("No selected NetEase main window"); return 2; }
        var watch = Stopwatch.StartNew();
        var page = NetEaseAccessibility.Read(source);
        if (page == null) { Console.WriteLine("No stable accessibility snapshot"); return 3; }
        Console.WriteLine("Lyrics={0} controls={1} fill={2} elapsedMs={3}", page.IsLyrics,
            string.Join(",", Array.ConvertAll(new System.Collections.Generic.List<NetEaseControl>(page.Controls.Keys).ToArray(), c => c.ToString())),
            page.ButtonFill.IsEmpty ? "unavailable" : page.ButtonFill.ToArgb().ToString("X8"), watch.ElapsedMilliseconds);
        if (page.QueueRows.Count > 0) Console.WriteLine("Queue rows={0} verified backdrop={1}", page.QueueRows.Count, page.QueueHasBackdrop);
        Console.WriteLine("ButtonPlaying={0} Order={1} Position={2}", page.Playing, page.OrderMode, page.PositionFraction);
        if (args.Length == 3 && args[1] == "lyric-time-check" && int.TryParse(args[2], out int duration))
            return LyricTimeCheck(page, duration);
        if (args.Length == 3 && args[1] == "order-picker") return OrderPickerCheck(page, args[2]);
        if (args.Length == 3 && args[1] == "queue-play")
        {
            if (!int.TryParse(args[2], out int index) || index < 0 || index >= page.QueueRows.Count) return 4;
            var work = Screen.PrimaryScreen.WorkingArea;
            var point = Center(page.Project(page.QueueRows[index].Bounds, work));
            var ctl = ControllerFor(page);
            for (long click = 1; click <= 2; click++)
            {
                Program.SetField(ctl, "desktopClickSequence", click);
                if (!(bool)Program.Invoke(ctl, "RouteNetEase", 0x0201u, point, work, (short)0)) return 5;
                Thread.Sleep(85);
            }
            Thread.Sleep(950);
            return 0;
        }
        if (args.Length == 3 && args[1] == "restore-position")
        {
            double value = double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
            return NetEaseInput.Seek(page, value, () => PlayerWindows.IsNetEase(source, page.ProcessId)) ? 0 : 4;
        }
        if (args.Length > 1 && (args[1] == "scroll-up" || args[1] == "scroll-down"))
        {
            if (!page.IsLyrics || !page.Controls.TryGetValue(NetEaseControl.Lyrics, out Rectangle lyrics)) return 4;
            var center = new Point(lyrics.Left + lyrics.Width / 2, lyrics.Top + lyrics.Height / 2);
            int delta = args[1] == "scroll-up" ? 120 : -120;
            bool sent = NetEaseInput.Post(page, center, page.SourceBounds, 0x020A, new IntPtr((long)(ushort)delta << 16));
            Console.WriteLine("Wheel posted=" + sent); return sent ? 0 : 5;
        }
        if (args.Length > 1 && args[1] == "queue-check") return MenuCheck(page, NetEaseControl.Playlist);
        if (args.Length > 1 && args[1] == "collapse-check") return CollapseCheck(page);
        if (args.Length > 1 && args[1] == "style-check") return MenuCheck(page, NetEaseControl.Style);
        if (args.Length > 1 && args[1] == "quality-check") return MenuCheck(page, NetEaseControl.Quality);
        if (args.Length > 1 && args[1] == "more-check") return MenuCheck(page, NetEaseControl.More);
        if (args.Length > 1 && args[1] == "drag-check") return DragCheck(page);
        if (args.Length > 1 && args[1] == "held-drag-check") return DragCheck(page, true);
        if (args.Length > 1 && args[1] == "seek-check")
        {
            if (!page.IsLyrics || !page.PositionFraction.HasValue || !page.Playing.HasValue) return 4;
            double previous = page.PositionFraction.Value;
            double goal = previous > .55 ? previous - .12 : previous + .12;
            bool queued = NetEaseInput.Seek(page, goal, () => PlayerWindows.IsNetEase(source, page.ProcessId));
            Thread.Sleep(350);
            var applied = NetEaseAccessibility.Read(source)?.PositionFraction;
            Console.WriteLine("Seek delivered={0} requested={1:F3} observed={2:F3}", queued, goal, applied);
            var restore = NetEaseAccessibility.Read(source);
            if (applied.HasValue && Math.Abs(applied.Value - goal) < .035 &&
                NetEaseInput.Seek(restore, previous, () => PlayerWindows.IsNetEase(source, page.ProcessId)))
            {
                Thread.Sleep(350);
                var restored = NetEaseAccessibility.Read(source)?.PositionFraction;
                Console.WriteLine("Seek restored={0}", restored.HasValue && Math.Abs(restored.Value - previous) < .035);
                return restored.HasValue && Math.Abs(restored.Value - previous) < .035 ? 0 : 6;
            }
            return 5;
        }
        if (args.Length == 2 && args[1] == "switched-track-seek-check") return SwitchedTrackSeekCheck(page);
        if (args.Length == 2 && args[1] == "native-volume-check") return NativeVolumeCheck(page);
        if (args.Length > 1 && args[1] == "volume-check")
        {
            if (!AudioSessionVolume.TryGet(page.ProcessId, out float original)) return 4;
            float delta = original > .5f ? -.02f : .02f;
            if (!AudioSessionVolume.TryAdjust(page.ProcessId, delta, out float applied)) return 5;
            try
            {
                bool changed = AudioSessionVolume.TryGet(page.ProcessId, out float value) && Math.Abs(value - applied) < .005f;
                Console.WriteLine("Selected audio session changed=" + changed); return changed ? 0 : 6;
            }
            finally
            {
                AudioSessionVolume.TrySet(page.ProcessId, original, out float restored);
                Console.WriteLine("Volume restored=" + (AudioSessionVolume.TryGet(page.ProcessId, out float value) && Math.Abs(value - original) < .005f));
            }
        }
        if (args.Length > 1 && Enum.TryParse(args[1], out NetEaseControl control))
            Console.WriteLine("Native action delivered=" + NetEaseAccessibility.Invoke(source, control, () => PlayerWindows.IsNetEase(source, page.ProcessId)));
        Console.WriteLine("Transport=" + MediaSessionCommands.ReadPlaybackState(WallpaperPlayer.NetEase));
        Console.WriteLine("Audio session=" + AudioSessionVolume.TryGet(page.ProcessId, out float volume));
        return 0;
    }
}
