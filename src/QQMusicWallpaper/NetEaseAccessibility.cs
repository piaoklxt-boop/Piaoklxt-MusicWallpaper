using Accessibility;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;

namespace QQMusicWallpaper;

internal enum NetEaseControl { None, OpenLyrics, Lyrics, Previous, Play, Next, Progress, Order, Volume, Playlist, QueuePanel, QueueScroll, Quality, More, QualityPanel, Comments, CommentsArea, LyricTime, Style, StylePanel, StyleScroll, CollapseLyrics }

internal sealed class NetEaseChoice
{
    internal readonly uint Id;
    internal readonly Rectangle Bounds;
    internal NetEaseChoice(uint id, Rectangle bounds) { Id = id; Bounds = bounds; }
}

// Immutable after capture. Only rectangles and values leave the scanning worker.
internal sealed class NetEasePage
{
    internal IntPtr Window, Widget;
    internal uint ProcessId;
    internal Tuple<string, string, string> Track;
    internal bool AmbiguousTrack;

    internal bool SameTrack(NetEasePage other)
    {
        return other != null && !AmbiguousTrack && !other.AmbiguousTrack && Equals(Track, other.Track);
    }
    internal Rectangle SourceBounds, SongViewport;
    internal bool HasSongPage, Minimized, Hidden;
    internal bool MissedSubtree;
    internal int[] LyricsPath;
    internal int SongDepth;
    internal bool CanAttach(IntPtr source, bool visible) => Window == source && IsLyrics && Hidden == !visible;
    internal readonly Dictionary<NetEaseControl, Rectangle> Controls = new Dictionary<NetEaseControl, Rectangle>();
    internal Color ButtonFill;
    internal Uri AlbumCover;
    internal bool UseDomainColors;
    internal bool? Playing;
    internal string OrderMode;
    internal double? PositionFraction;
    internal uint LyricTimeId;
    internal int LyricTimeSeconds;
    internal readonly List<NetEaseChoice> QueueRows = new List<NetEaseChoice>();
    internal readonly List<NetEaseChoice> QualityOptions = new List<NetEaseChoice>();
    internal readonly List<NetEaseChoice> StyleOptions = new List<NetEaseChoice>();
    internal bool StyleHasBackdrop;
    internal bool HasPopup => Controls.ContainsKey(NetEaseControl.QueuePanel) || Controls.ContainsKey(NetEaseControl.QualityPanel) ||
        Controls.ContainsKey(NetEaseControl.StylePanel);

    internal NetEaseChoice ChoiceAt(NetEaseControl panel, Point point, Rectangle work)
    {
        var choices = panel == NetEaseControl.QueuePanel ? QueueRows :
            panel == NetEaseControl.QualityPanel ? QualityOptions : panel == NetEaseControl.StylePanel ? StyleOptions : null;
        if (choices == null) return null;
        NetEaseChoice selected = null;
        foreach (var candidate in choices)
        {
            if (!Project(candidate.Bounds, work).Contains(point)) continue;
            if (selected != null) return null;
            selected = candidate;
        }
        return selected;
    }
    internal bool QueueHasBackdrop;
    internal bool IsLyrics { get { return HasSongPage && Controls.ContainsKey(NetEaseControl.Lyrics); } }

    internal void ResolveButtonFill(Color pluginFill, int pluginFields)
    {
        if (!IsLyrics) { ButtonFill = Color.Empty; return; }
        if (!Controls.ContainsKey(NetEaseControl.Play)) ButtonFill = Color.Empty;
        if (ButtonFill.IsEmpty && pluginFields == 1) ButtonFill = pluginFill;
    }

    internal bool NeedsNativeStyleWindow => HasSongPage && !IsLyrics && !Minimized && StyleHasBackdrop &&
        Controls.ContainsKey(NetEaseControl.StylePanel) && StyleOptions.Count != 0;

    internal static bool LyricsVisibleIn(Rectangle viewport, Rectangle lyrics)
    {
        var visible = Rectangle.Intersect(viewport, lyrics);
        return visible.Width > 0 && visible.Height > 0 && (long)visible.Height * 4 >= Math.Min(lyrics.Height, viewport.Height);
    }

    internal bool MatchesSeekWindow(NetEasePage start)
    {
        return start != null && start.IsLyrics && !start.Minimized && !Minimized &&
            !start.HasPopup && !HasPopup && Window == start.Window && Widget == start.Widget &&
            ProcessId == start.ProcessId && SourceBounds == start.SourceBounds;
    }

    internal bool MatchesLyricTime(NetEasePage previous, Point point, Rectangle work)
    {
        return SameTrack(previous) && previous.IsLyrics && IsLyrics && !Minimized && !previous.Minimized &&
            Window == previous.Window && Widget == previous.Widget && ProcessId == previous.ProcessId &&
            SourceBounds == previous.SourceBounds && LyricTimeId != 0 && LyricTimeId == previous.LyricTimeId &&
            LyricTimeSeconds == previous.LyricTimeSeconds && !HasPopup && Controls.TryGetValue(NetEaseControl.LyricTime, out var live) &&
            previous.Controls.TryGetValue(NetEaseControl.LyricTime, out var old) && old == live && Project(live, work).Contains(point);
    }

    internal Rectangle Project(NetEaseControl control, Rectangle work)
    {
        return Controls.TryGetValue(control, out Rectangle area) ? Project(area, work) : Rectangle.Empty;
    }

    internal Rectangle Project(Rectangle area, Rectangle work)
    {
        if (SourceBounds.Width <= 0 || SourceBounds.Height <= 0) return Rectangle.Empty;
        area.Intersect(SourceBounds);
        if (area.Width <= 0 || area.Height <= 0) return Rectangle.Empty;
        return Rectangle.FromLTRB(
            work.Left + (int)((long)(area.Left - SourceBounds.Left) * work.Width / SourceBounds.Width),
            work.Top + (int)((long)(area.Top - SourceBounds.Top) * work.Height / SourceBounds.Height),
            work.Left + (int)((long)(area.Right - SourceBounds.Left) * work.Width / SourceBounds.Width),
            work.Top + (int)((long)(area.Bottom - SourceBounds.Top) * work.Height / SourceBounds.Height));
    }
}

internal static class NetEaseAccessibility
{
    [ComImport, Guid("1814ceeb-49e2-407f-af99-fa755a7d2607"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleDom
    {
        [PreserveSig] int NodeInfo([MarshalAs(UnmanagedType.BStr)] out string name, out short space,
            [MarshalAs(UnmanagedType.BStr)] out string value, out uint children, out uint unique, out ushort type);
        [PreserveSig] int Attributes(ushort max, IntPtr names, IntPtr spaces, IntPtr values, out ushort count);
        [PreserveSig] int NamedAttributes(ushort count,
            [In, MarshalAs(UnmanagedType.LPArray, ArraySubType=UnmanagedType.BStr, SizeParamIndex=0)] string[] names,
            [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex=0)] short[] spaces,
            [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType=UnmanagedType.BStr, SizeParamIndex=0)] string[] values);
        [PreserveSig] int Styles(ushort max, byte alternate, IntPtr names, IntPtr values, out ushort count);
        [PreserveSig] int NamedStyles(ushort count, byte alternate,
            [In, MarshalAs(UnmanagedType.LPArray, ArraySubType=UnmanagedType.BStr, SizeParamIndex=0)] string[] names,
            [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType=UnmanagedType.BStr, SizeParamIndex=0)] string[] values);
    }
    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IComServices
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object result);
    }
    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(IntPtr window, uint objectId, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out object accessible);

    private static readonly string[] attributes = { "id", "data-testid", "aria-label", "role", "src" };
    private static readonly short[] namespaces = new short[5];
    private static readonly string[] background = { "background-color", "background-image", "opacity" };

    internal static NetEasePage Read(IntPtr window)
    { return new Scan().Run(window); }

    internal static DirectActionResult ApplyVolume(NetEasePage origin, Func<bool> current, Func<float, float> change, out float level)
    {
        level = 0;
        bool attempted = false, focused = false, revealed = false, confirmed = false;
        try
        {
            for (int pass = 0; pass < 5; pass++)
            {
                if (pass != 0) System.Threading.Thread.Sleep(100);
                if (!current()) return DirectActionResult.Rejected;
                confirmed = false;
                var scan = new Scan(true);
                var page = scan.Run(origin.Window);
                if (!current()) return DirectActionResult.Rejected;
                if (page == null) continue;
                if (page.Window != origin.Window || page.Widget != origin.Widget || page.ProcessId != origin.ProcessId ||
                    page.SourceBounds != origin.SourceBounds || page.Minimized || page.HasPopup) return DirectActionResult.Rejected;
                if (!page.IsLyrics)
                {
                    if (page.Controls.ContainsKey(NetEaseControl.OpenLyrics) || page.Controls.ContainsKey(NetEaseControl.CommentsArea))
                        return DirectActionResult.Rejected;
                    continue;
                }
                if (scan.AmbiguousVolume) return DirectActionResult.Rejected;
                confirmed = page.Controls.ContainsKey(NetEaseControl.Volume);
                var slider = scan.VolumeSlider;
                if (slider != null && TryReadVolume(slider, out level))
                {
                    if (change == null) return DirectActionResult.Delivered;
                    float target = Math.Max(0f, Math.Min(1f, change(level)));
                    target = (float)Math.Round(target, 2, MidpointRounding.AwayFromZero);
                    if (float.IsNaN(target) || !current()) return DirectActionResult.Rejected;
                    if (Math.Abs(target - level) < .005f) return DirectActionResult.Delivered;
                    attempted = true;
                    slider.set_accValue(0, target.ToString("0.00", CultureInfo.InvariantCulture));
                    for (int i = 0; i < 3; i++)
                    {
                        if (TryReadVolume(slider, out level) && Math.Abs(target - level) < .005f)
                            return DirectActionResult.Delivered;
                        System.Threading.Thread.Sleep(35);
                    }
                    return DirectActionResult.Uncertain;
                }
                if (!focused && scan.Actions.TryGetValue(NetEaseControl.Volume, out var button))
                {
                    // Focus reveals the native slider. The button's default action toggles mute.
                    button.accSelect(1, 0);
                    focused = true;
                }
                else if (!focused && !revealed && origin.Controls.TryGetValue(NetEaseControl.Volume, out var anchor))
                {
                    var center = new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2);
                    NetEaseInput.Post(page, center, origin.SourceBounds, 0x0200, IntPtr.Zero);
                    revealed = true;
                }
            }
        }
        catch (COMException) { }
        catch (ArgumentException) { }
        if (attempted) return DirectActionResult.Uncertain;
        return confirmed && current() ? DirectActionResult.Unsupported : DirectActionResult.Rejected;
    }

    private static bool TryReadVolume(IAccessible slider, out float level)
    {
        return float.TryParse(slider.get_accValue(0), NumberStyles.Float, CultureInfo.InvariantCulture, out level) &&
            level >= 0 && level <= 1;
    }

    internal static bool Invoke(IntPtr window, NetEaseControl control, Func<bool> current)
    {
        return Invoke(window, control, current, NetEaseControl.None);
    }

    internal static bool Invoke(IntPtr window, NetEaseControl control, Func<bool> current, NetEaseControl requiredPanel)
    {
        var scan = new Scan();
        NetEasePage page = scan.Run(window);
        if (page == null || page.Hidden || !current() || !Native.IsWindowVisible(window) || !PlayerWindows.IsNetEase(window, page.ProcessId) ||
            !page.Controls.ContainsKey(control) || !scan.Actions.TryGetValue(control, out IAccessible target)) return false;
        if (control == NetEaseControl.OpenLyrics ? page.HasSongPage : !page.IsLyrics) return false;
        if (requiredPanel != NetEaseControl.None && !page.Controls.ContainsKey(requiredPanel)) return false;
        if (requiredPanel == NetEaseControl.None && page.HasPopup) return false;
        target.accDoDefaultAction(0);
        return true;
    }

    internal static bool PlayFromLyricTime(NetEasePage previous, Point point, Rectangle work, Func<bool> current)
    {
        if (!current()) return false;
        var scan = new Scan();
        var live = scan.Run(previous.Window);
        if (live == null || !live.MatchesLyricTime(previous, point, work) ||
            !scan.Actions.TryGetValue(NetEaseControl.LyricTime, out var button) || !current()) return false;
        button.accDoDefaultAction(0);
        return true;
    }

    internal static bool IsStandardOrder(string value)
    { return value == "列表循环" || value == "单曲循环" || value == "随机播放" || value == "顺序播放"; }

    internal static bool SetOrder(IntPtr window, string requested, Func<bool> current)
    {
        if (!IsStandardOrder(requested)) return false;
        var seen = new HashSet<string>();
        var deadline = Stopwatch.StartNew();
        string last = null;
        while (current() && deadline.ElapsedMilliseconds < 3500)
        {
            var scan = new Scan();
            var page = scan.Run(window);
            if (page == null || !page.IsLyrics || page.Minimized || !IsStandardOrder(page.OrderMode) ||
                page.HasPopup ||
                !scan.Actions.TryGetValue(NetEaseControl.Order, out var button) || !current()) return false;
            if (page.OrderMode == requested) return true;
            if (page.OrderMode != last)
            {
                if (seen.Count == 3 || !seen.Add(page.OrderMode)) return false;
                last = page.OrderMode;
                button.accDoDefaultAction(0);
            }
            // A delayed update must never cause the same state to be advanced twice.
            System.Threading.Thread.Sleep(65);
        }
        return false;
    }

    internal static bool SelectChoice(IntPtr window, NetEaseControl panel, uint expectedId, Point point, Rectangle work, Func<bool> current, bool playRow = false)
    {
        var scan = new Scan();
        var page = scan.Run(window);
        if (page == null || !page.IsLyrics || !current() || !PlayerWindows.IsNetEase(window, page.ProcessId)) return false;
        var choice = page.ChoiceAt(panel, point, work);
        if (page.Controls.ContainsKey(NetEaseControl.StylePanel) && panel != NetEaseControl.StylePanel) return false;
        if (expectedId == 0 || choice == null || choice.Id != expectedId || !page.Project(panel, work).Contains(point) ||
            !scan.ChoiceActions.TryGetValue(expectedId, out var action) || !current()) return false;
        if (playRow)
        {
            if (panel != NetEaseControl.QueuePanel) return false;
            return NetEaseInput.DoubleClickRow(page, point, work, () =>
                current() && Scan.HitsRowBody(action, expectedId, page, point, work));
        }
        action.accDoDefaultAction(0);
        return true;
    }

    internal static double? TrackPosition(string style)
    {
        // Spelling is the player's own property. The separate cache percentage is buffered audio.
        if (string.IsNullOrEmpty(style)) return null;
        double? position = null;
        foreach (string declaration in style.Split(';'))
        {
            int colon = declaration.IndexOf(':');
            if (colon < 0 || declaration.Substring(0, colon).Trim() != "--track-precent") continue;
            string value = declaration.Substring(colon + 1).Trim();
            if (position.HasValue || !value.EndsWith("%", StringComparison.Ordinal) ||
                !double.TryParse(value.Substring(0, value.Length - 1), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out double percent) || !(percent >= 0 && percent <= 100)) return null;
            position = percent / 100;
        }
        return position;
    }

    internal static Color ParseFill(string css)
    {
        if (string.IsNullOrEmpty(css)) return Color.Empty;
        css = css.Trim();
        if (css.Length == 7 && css[0] == '#' && int.TryParse(css.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            return Color.FromArgb(unchecked((int)0xff000000) | rgb);
        bool alpha = css.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase);
        if ((!alpha && !css.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase)) || !css.EndsWith(")")) return Color.Empty;
        int start = alpha ? 5 : 4;
        string[] parts = css.Substring(start, css.Length - start - 1).Split(',');
        if (parts.Length != (alpha ? 4 : 3)) return Color.Empty;
        if (alpha && (!double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double opacity) || opacity != 1)) return Color.Empty;
        if (!byte.TryParse(parts[0], out byte r) || !byte.TryParse(parts[1], out byte g) || !byte.TryParse(parts[2], out byte b)) return Color.Empty;
        return Color.FromArgb(r, g, b);
    }

    internal static Color ParseButtonBackground(string color, string image, string opacity)
    {
        return image == "none" && double.TryParse(opacity, NumberStyles.Float, CultureInfo.InvariantCulture, out var alpha) && alpha == 1
            ? ParseFill(color) : Color.Empty;
    }

    internal static Color ParsePluginFill(string property, DateTime utcNow)
    {
        if (string.IsNullOrEmpty(property) || property.Length > 22) return Color.Empty;
        int colon = property.IndexOf(':');
        if (colon <= 0 || colon + 7 != property.Length ||
            !long.TryParse(property.Substring(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out long timestamp)) return Color.Empty;
        long now = (utcNow.Ticks - 621355968000000000L) / TimeSpan.TicksPerSecond;
        if (timestamp < now - 6 || timestamp > now + 1) return Color.Empty;
        return ParseFill("#" + property.Substring(colon + 1));
    }

    internal static bool VerifyLyrics(NetEasePage prior) => Scan.VerifyLyrics(prior);

    private sealed class Scan
    {
        private readonly bool volumeRequested;
        private int volumeCandidates;
        private IAccessible volumeSlider;
        internal bool AmbiguousVolume => volumeCandidates > 1;
        internal IAccessible VolumeSlider => volumeCandidates == 1 ? volumeSlider : null;
        internal Scan() { }
        internal Scan(bool volumeRequested) { this.volumeRequested = volumeRequested; }
        private readonly NetEasePage page = new NetEasePage();
        internal readonly Dictionary<NetEaseControl, IAccessible> Actions = new Dictionary<NetEaseControl, IAccessible>();
        private readonly HashSet<NetEaseControl> duplicates = new HashSet<NetEaseControl>();
        internal readonly Dictionary<uint, IAccessible> ChoiceActions = new Dictionary<uint, IAccessible>();
        private static readonly string[] qualityNames = { "沉浸环绕声", "超清母带", "高清臻音", "高解析度无损", "无损", "极高", "较高", "标准" };
        private Color pluginFill;
        private int coverCount;
        private int pluginFields;
        private readonly int[] path = new int[24];
        private int songDepth;
        private int visited;
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private bool expired;

        internal NetEasePage Run(IntPtr window)
        {
            if (!PlayerWindows.IsNetEase(window, 0) || !Native.GetWindowRect(window, out var before)) return null;
            page.Window = window;
            page.Minimized = Native.IsIconic(window);
            page.Hidden = !Native.IsWindowVisible(window);
            Native.GetWindowThreadProcessId(window, out page.ProcessId);
            page.SourceBounds = Rectangle.FromLTRB(before.Left, before.Top, before.Right, before.Bottom);
            page.Widget = PlayerWindows.BrowserWidget(window);
            Guid iid = typeof(IAccessible).GUID;
            if (page.Widget == IntPtr.Zero || AccessibleObjectFromWindow(page.Widget, unchecked((uint)-4), ref iid, out object obj) != 0 ||
                !(obj is IAccessible root)) return null;
            Visit(root, 0, false, false, false);
            if (expired || page.Hidden == Native.IsWindowVisible(window) || !PlayerWindows.IsNetEase(window, page.ProcessId) || !Native.GetWindowRect(window, out var after) ||
                before.Left != after.Left || before.Top != after.Top || before.Right != after.Right || before.Bottom != after.Bottom) return null;
            page.ResolveButtonFill(pluginFill, pluginFields);
            return page;
        }

        // Replay only the last verified child path. Never reuse a COM object or old hit rectangle.
        internal static bool VerifyLyrics(NetEasePage prior)
        {
            if (prior?.LyricsPath == null || !PlayerWindows.IsNetEase(prior.Window, prior.ProcessId) ||
                !Native.IsWindowVisible(prior.Window) || Native.IsIconic(prior.Window) ||
                PlayerWindows.BrowserWidget(prior.Window) != prior.Widget) return false;
            try
            {
                Guid iid = typeof(IAccessible).GUID;
                if (AccessibleObjectFromWindow(prior.Widget, unchecked((uint)-4), ref iid, out object root) != 0) return false;
                var node = root as IAccessible;
                Rectangle viewport = Rectangle.Empty;
                for (int depth = 0; depth <= prior.LyricsPath.Length; depth++)
                {
                    if (node == null) return false;
                    if (depth == prior.SongDepth)
                    {
                        if (Attribute(node, "id") != "page_pc_songplay") return false;
                        node.accLocation(out int sx, out int sy, out int sw, out int sh, 0);
                        viewport = new Rectangle(sx, sy, sw, sh);
                    }
                    if (depth == prior.LyricsPath.Length) break;
                    node = node.get_accChild(prior.LyricsPath[depth]) as IAccessible;
                }
                if (Attribute(node, "id") != "mod_pc_lyric_record" || Attribute(node, "data-testid") != "tid_lyricdisplay_list" ||
                    !Native.GetWindowRect(prior.Window, out var bounds)) return false;
                node.accLocation(out int x, out int y, out int w, out int h, 0);
                viewport.Intersect(Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
                return NetEasePage.LyricsVisibleIn(viewport, new Rectangle(x, y, w, h)) &&
                    PlayerWindows.IsNetEase(prior.Window, prior.ProcessId) && Native.IsWindowVisible(prior.Window);
            }
            catch (COMException) { return false; }
            catch (ArgumentException) { return false; }
        }

        private static ISimpleDom Dom(IAccessible node)
        {
            var dom = node as ISimpleDom;
            if (dom != null) return dom;
            var services = node as IComServices;
            if (services == null) return null;
            var id = typeof(ISimpleDom).GUID;
            return services.QueryService(ref id, ref id, out object value) == 0 ? value as ISimpleDom : null;
        }

        private void Visit(IAccessible node, int depth, bool song, bool bar, bool order)
        {
            if (node == null || expired || depth > 22 || (!song && !bar && depth > 10)) return;
            if (++visited > 2600 || watch.ElapsedMilliseconds > 1800) { expired = true; return; }
            ISimpleDom dom = Dom(node);
            if (dom != null)
            {
                var values = new string[attributes.Length];
                dom.NamedAttributes((ushort)attributes.Length, attributes, namespaces, values);
                string id = values[0], test = values[1], aria = values[2];
                if (song && values[4] == "/pub/public/assets/img/vinyl/disc.png" &&
                    node.accParent is IAccessible disc && disc.accChildCount == 2 && HasVinylContainer(node))
                {
                    // The other image in this record control is the playing album cover.
                    var sleeve = disc.get_accChild(2) as IAccessible;
                    var image = sleeve?.accChildCount == 1 ? sleeve.get_accChild(1) as IAccessible : null;
                    if (image != null && Convert.ToInt32(image.get_accRole(0)) == 40)
                    {
                        var uri = NetEaseCoverPalette.CoverUri(Attribute(image, "src"));
                        if (uri != null) page.AlbumCover = ++coverCount == 1 ? uri : null;
                    }
                }
                // The home feed, side bar, comments and individual lyric lines may contain thousands of nodes.
                if (song && test == "tid_vinyl_commentarea")
                {
                    Add(NetEaseControl.CommentsArea, node);
                    return;
                }
                if (id == "page_pc_main_tab" || id == "page_pc_main_nav" ||
                    test == "tid_vinylcover_container" || test == "tid_scroll_container") return;
                if ((test == "tid_displaymode_entry_btn" && node.get_accDefaultAction(0) == "open" ||
                    test == "tid_vinyl_unfold_btn" && node.get_accDefaultAction(0) == "press") && HasVinylContainer(node))
                {
                    Add(test == "tid_vinyl_unfold_btn" ? NetEaseControl.CollapseLyrics : NetEaseControl.Style, node);
                    return;
                }
                if (aria == "音量调节")
                {
                    if (volumeRequested) ReadVolume(node, 0);
                    return;
                }
                if (id == "page_pc_songplay_style_card_choose")
                {
                    Add(NetEaseControl.StylePanel, node);
                    if (page.Controls.TryGetValue(NetEaseControl.StylePanel, out var panel))
                    {
                        page.StyleHasBackdrop = HasDialogBackdrop(node, panel);
                        ReadStyle(node, panel, 0, false);
                    }
                    return;
                }
                if (id == "page_pc_playlist")
                {
                    Add(NetEaseControl.QueuePanel, node);
                    if (page.Controls.TryGetValue(NetEaseControl.QueuePanel, out var panel))
                    {
                        page.QueueHasBackdrop = HasDialogBackdrop(node, panel);
                        ReadQueue(node, panel, 0, false);
                    }
                    return;
                }
                if (values[3] == "dialog" && !bar && !song)
                {
                    var options = new List<NetEaseChoice>();
                    node.accLocation(out int x, out int y, out int width, out int height, 0);
                    bool surround = false, master = false;
                    ReadQuality(node, new Rectangle(x, y, width, height), 0, options, ref surround, ref master);
                    if (surround && master && options.Count > 0)
                    {
                        Add(NetEaseControl.QualityPanel, node);
                        if (page.Controls.ContainsKey(NetEaseControl.QualityPanel)) page.QualityOptions.AddRange(options);
                        return;
                    }
                }
                if (id == "page_pc_songplay")
                {
                    song = true;
                    page.HasSongPage = true;
                    songDepth = depth;
                    string metadata = Attribute(node, "data-log");
                    page.UseDomainColors = metadata != null && metadata.Length <= 4096 &&
                        System.Text.RegularExpressions.Regex.IsMatch(metadata, @"""effectid""\s*:\s*""?10441003""?\s*[,}]");
                    node.accLocation(out int x, out int y, out int width, out int height, 0);
                    page.SongViewport = new Rectangle(x, y, width, height);
                }
                if (song && id == "musicwallpaper-lyrics-button-fill-v1")
                {
                    if (node.get_accName(0) == "MusicWallpaper 歌词播放键填充色" &&
                        Convert.ToInt32(node.get_accRole(0)) == 42 && (Convert.ToInt32(node.get_accState(0)) & 0x40) != 0)
                    {
                        pluginFields++;
                        pluginFill = ParsePluginFill(node.get_accValue(0), DateTime.UtcNow);
                    }
                    return;
                }
                if (song && test == "tid_tracktitle_artist") ReadTrack(node);
                bar |= id == "page_pc_mini_bar";
                if (song && id == "mod_pc_lyric_record" && test == "tid_lyricdisplay_list")
                {
                    if (Add(NetEaseControl.Lyrics, node))
                    {
                        page.LyricsPath = new int[depth];
                        Array.Copy(path, page.LyricsPath, depth);
                        page.SongDepth = songDepth;
                    }
                    return;
                }
                if (song && !bar && aria == "play" && values[3] == "img")
                    ReadLyricTime(node);
                if (bar)
                {
                    NetEaseControl control = NetEaseControl.None;
                    switch (test)
                    {
                        case "tid_btn_pc_minibar_vinyl": control = NetEaseControl.OpenLyrics; break;
                        case "tid_playbar_prev_btn": control = NetEaseControl.Previous; break;
                        case "tid_playbar_next_btn": control = NetEaseControl.Next; break;
                        case "tid_playbar_more_btn": if (node.get_accDefaultAction(0) == "open") control = NetEaseControl.More; break;
                        case "tid_playbar_soundquality":
                            if (node.accChildCount == 1 && node.get_accChild(1) is IAccessible quality &&
                                Convert.ToInt32(quality.get_accRole(0)) == 57 && quality.get_accDefaultAction(0) == "open")
                                Add(NetEaseControl.Quality, quality);
                            return;
                        case "tid_playbar_comment_btn": if (node.get_accDefaultAction(0) == "press") control = NetEaseControl.Comments; break;
                        case "tid_playbar_playlist_btn": control = NetEaseControl.Playlist; break;
                        case "tid_playbar_volume_btn": control = NetEaseControl.Volume; break;
                        case "tid_playbar_play_btn": if (id == "btn_pc_minibar_play") control = NetEaseControl.Play; break;
                        case "tid_playmode_btn": order = true; break;
                    }
                    if (aria == "播放进度调节") control = NetEaseControl.Progress;
                    if (order && node.get_accDefaultAction(0) == "press") control = NetEaseControl.Order;
                    if (control != NetEaseControl.None)
                    {
                        Add(control, node);
                        if (control == NetEaseControl.Progress) ReadProgress(node);
                        if (control == NetEaseControl.Order || control == NetEaseControl.Play) ReadGlyph(node, control, 0);
                        if (control == NetEaseControl.Play)
                        {
                            var style = new string[background.Length];
                            if (dom.NamedStyles((ushort)background.Length, 0, background, style) == 0)
                                page.ButtonFill = ParseButtonBackground(style[0], style[1], style[2]);

                        }
                        return;
                    }
                }
            }
            int children = node.accChildCount;
            for (int index = 1; index <= children && !expired; index++)
            {
                path[depth] = index;
                try { Visit(node.get_accChild(index) as IAccessible, depth + 1, song, bar, order); }
                catch (COMException) { page.MissedSubtree = true; }
                catch (ArgumentException) { page.MissedSubtree = true; }
            }
        }

        private static string Attribute(IAccessible node, string name)
        {
            var values = new string[1];
            var dom = Dom(node);
            return dom != null && dom.NamedAttributes(1, new[] { name }, namespaces, values) == 0 ? values[0] : null;
        }

        private static string SingleTitle(IAccessible group, bool stopAtList)
        {
            string value = null;
            int count = group.accChildCount;
            if (count < 1 || count > 12) return null;
            for (int i = 1; i <= count; i++)
            {
                var child = group.get_accChild(i) as IAccessible;
                if (child == null) continue;
                int role = Convert.ToInt32(child.get_accRole(0));
                if (stopAtList && role == 33) break;
                if (role != 20) continue;
                string title = Attribute(child, "title");
                if (string.IsNullOrEmpty(title)) continue;
                if (title.Length > 512 || value != null) return null;
                value = title;
            }
            return value;
        }

        private void ReadTrack(IAccessible artist)
        {
            // The page's analytics song ID can remain unchanged across real song switches.
            if (!(artist.accParent is IAccessible list) || Convert.ToInt32(list.get_accRole(0)) != 33 ||
                !(list.accParent is IAccessible section)) return;
            string title = SingleTitle(section, true), artists = SingleTitle(artist, false);
            if (title == null || artists == null) return;
            string album = null;
            int count = list.accChildCount;
            if (count > 12) return;
            for (int i = 1; i <= count; i++)
            {
                var row = list.get_accChild(i) as IAccessible;
                if (row != null && Attribute(row, "data-testid") == "tid_tracktitle_album")
                    album = SingleTitle(row, false);
            }
            var track = Tuple.Create(title, artists, album);
            if (page.Track != null && !page.Track.Equals(track)) page.AmbiguousTrack = true;
            page.Track = track;
        }

        private void ReadVolume(IAccessible node, int depth)
        {
            if (node == null || depth > 5 || expired) return;
            if (++visited > 2600 || watch.ElapsedMilliseconds > 1800) { expired = true; return; }
            if (Convert.ToInt32(node.get_accRole(0)) == 51)
            {
                var dom = Dom(node);
                if (dom == null || dom.NodeInfo(out string tag, out _, out _, out _, out _, out _) != 0 || tag != "input") return;
                string[] keys = { "type", "min", "max", "step", "aria-orientation" };
                var values = new string[keys.Length];
                if (dom.NamedAttributes((ushort)keys.Length, keys, new short[keys.Length], values) != 0 ||
                    values[0] != "range" || values[1] != "0" || values[2] != "1" || values[3] != "0.01" || values[4] != "vertical") return;
                node.accLocation(out int x, out int y, out int w, out int h, 0);
                if (w <= 0 || h <= 0 || !page.SourceBounds.IntersectsWith(new Rectangle(x, y, w, h)) ||
                    (Convert.ToInt32(node.get_accState(0)) & 0x8041) != 0) return;
                volumeCandidates++;
                volumeSlider = node;
                return;
            }
            int count = node.accChildCount;
            for (int i = 1; i <= count && !expired; i++)
                ReadVolume(node.get_accChild(i) as IAccessible, depth + 1);
        }

        private static uint DomId(IAccessible node)
        {
            var dom = node == null ? null : Dom(node);
            return dom != null && dom.NodeInfo(out _, out _, out _, out _, out uint id, out _) == 0 ? id : 0;
        }

        private void ReadLyricTime(IAccessible glyph)
        {
            if (!Actions.TryGetValue(NetEaseControl.Lyrics, out var list) ||
                !(glyph.accParent is IAccessible button) || button.accChildCount != 2 ||
                button.get_accDefaultAction(0) != "click" || !(button.accParent is IAccessible group)) return;
            uint groupId = DomId(group);
            var listParent = list.accParent as IAccessible;
            if (groupId == 0 || (groupId != DomId(listParent) && groupId != DomId(listParent?.accParent as IAccessible))) return;
            for (int i = 1; i <= 2; i++)
            {
                if (!(button.get_accChild(i) is IAccessible label) || Convert.ToInt32(label.get_accRole(0)) != 41 ||
                    !DesktopInputPolicy.TryParseTimestamp(label.get_accName(0), out int seconds)) continue;
                uint id = DomId(button);
                if (id == 0) return;
                Add(NetEaseControl.LyricTime, button);
                page.LyricTimeId = id;
                page.LyricTimeSeconds = seconds;
                return;
            }
        }

        private static bool HasVinylContainer(IAccessible button)
        {
            var ancestor = button.accParent as IAccessible;
            for (int i = 0; i < 7 && ancestor != null; i++, ancestor = ancestor.accParent as IAccessible)
            {
                var value = new string[1];
                if (Dom(ancestor)?.NamedAttributes(1, new[] { "id" }, new short[1], value) == 0 &&
                    value[0] == "vinyl-page-container") return true;
            }
            return false;
        }

        private void ReadStyle(IAccessible node, Rectangle clip, int depth, bool catalog)
        {
            if (node == null || expired || depth > 6) return;
            if (++visited > 2600 || watch.ElapsedMilliseconds > 1800) { expired = true; return; }
            var dom = Dom(node);
            if (dom == null || dom.NodeInfo(out string tag, out _, out _, out _, out _, out _) != 0) return;
            var fields = new string[2];
            dom.NamedAttributes(2, new[] { "id", "data-testid" }, new short[2], fields);
            node.accLocation(out int x, out int y, out int w, out int h, 0);
            var visible = Rectangle.Intersect(clip, new Rectangle(x, y, w, h));
            if (visible.Width <= 0 || visible.Height <= 0) return;
            if (fields[0] == "effect-wrapper")
            {
                clip = visible;
                Add(NetEaseControl.StyleScroll, node);
            }
            if (fields[1] == "tid_scroll_container" && page.Controls.ContainsKey(NetEaseControl.StyleScroll)) catalog = true;
            // Only the panel's category tiles and catalog preview cards own selection.
            // Nested images can also claim a click, so register the one outer action.
            if (tag == "div" && (depth == 1 || catalog) && node.get_accDefaultAction(0) == "click")
            {
                if (HasPreviewImage(node, 0)) AddChoice(node, visible, page.StyleOptions);
                return;
            }
            for (int i = 1; i <= node.accChildCount && !expired; i++)
            {
                try { ReadStyle(node.get_accChild(i) as IAccessible, clip, depth + 1, catalog); }
                catch (COMException) { }
                catch (ArgumentException) { }
            }
        }

        private static bool HasPreviewImage(IAccessible node, int depth)
        {
            for (int i = 1; i <= Math.Min(8, node.accChildCount); i++)
            {
                if (!(node.get_accChild(i) is IAccessible child)) continue;
                var dom = Dom(child);
                if (dom == null || dom.NodeInfo(out string tag, out _, out _, out _, out _, out _) != 0) continue;
                if (tag == "img" || (depth == 0 && HasPreviewImage(child, 1))) return true;
            }
            return false;
        }

        private bool HasDialogBackdrop(IAccessible node, Rectangle panel)
        {
            bool dialog = false;
            for (int i = 0; i < 7 && node != null; i++, node = node.accParent as IAccessible)
            {
                var dom = Dom(node);
                if (dom == null) continue;
                var role = new string[1];
                dom.NamedAttributes(1, new[] { "role" }, new short[1], role);
                if (role[0] == "dialog") dialog = true;
                if (!dialog || node.get_accDefaultAction(0) != "click") continue;
                node.accLocation(out int x, out int y, out int w, out int h, 0);
                var cover = new Rectangle(x, y, w, h);
                if (cover.Contains(panel) && cover.Contains(new Point(page.SourceBounds.Left + page.SourceBounds.Width / 2,
                    page.SourceBounds.Top + page.SourceBounds.Height / 2)) && cover.Width >= page.SourceBounds.Width - 2 &&
                    cover.Height >= page.SourceBounds.Height - 2) return true;
            }
            return false;
        }

        internal static bool HitsRowBody(IAccessible row, uint expectedId, NetEasePage page, Point point, Rectangle work)
        {
            if (work.Width <= 0 || work.Height <= 0) return false;
            int x = page.SourceBounds.Left + (int)((long)(point.X - work.Left) * page.SourceBounds.Width / work.Width);
            int y = page.SourceBounds.Top + (int)((long)(point.Y - work.Top) * page.SourceBounds.Height / work.Height);
            object hit = row.accHitTest(x, y);
            if (hit is int childId && childId != 0) return false;
            var node = hit is int ? row : hit as IAccessible;
            for (int depth = 0; node != null && depth < 12; depth++, node = node.accParent as IAccessible)
            {
                var dom = Dom(node);
                if (dom == null || dom.NodeInfo(out _, out _, out _, out _, out uint id, out _) != 0) return false;
                if (id == expectedId)
                {
                    node.accLocation(out int left, out int top, out int width, out int height, 0);
                    return new Rectangle(left, top, width, height).Contains(x, y);
                }
                string action = node.get_accDefaultAction(0);
                if (!string.IsNullOrEmpty(action) && action != "click ancestor") return false;
            }
            return false;
        }

        private void ReadQueue(IAccessible node, Rectangle clip, int depth, bool list)
        {
            if (node == null || depth > 10 || expired) return;
            if (++visited > 2600 || watch.ElapsedMilliseconds > 1800) { expired = true; return; }
            var dom = Dom(node);
            if (dom != null)
            {
                var label = new string[1];
                dom.NamedAttributes(1, new[] { "data-testid" }, new short[1], label);
                if (label[0] == "tid_playlistcontent_scroll")
                {
                    list = true;
                    Add(NetEaseControl.QueueScroll, node);
                    if (!page.Controls.TryGetValue(NetEaseControl.QueueScroll, out var area)) return;
                    clip.Intersect(area);
                }
                if (label[0] == "tid_table_viewer_row")
                {
                    if (!list || node.get_accDefaultAction(0) != "click") return;
                    node.accLocation(out int x, out int y, out int width, out int height, 0);
                    var row = Rectangle.Intersect(clip, new Rectangle(x, y, width, height));
                    AddChoice(node, row, page.QueueRows);
                    return;
                }
            }
            int count = node.accChildCount;
            for (int index = 1; index <= count && !expired; index++)
            {
                try { ReadQueue(node.get_accChild(index) as IAccessible, clip, depth + 1, list); }
                catch (COMException) { }
                catch (ArgumentException) { }
            }
        }

        private void AddChoice(IAccessible node, Rectangle bounds, List<NetEaseChoice> choices)
        {
            if (bounds.Width < 1 || bounds.Height < 1) return;
            var dom = Dom(node);
            if (dom == null || dom.NodeInfo(out _, out _, out _, out _, out uint identity, out _) != 0 ||
                identity == 0 || ChoiceActions.ContainsKey(identity)) return;
            choices.Add(new NetEaseChoice(identity, bounds));
            ChoiceActions.Add(identity, node);
        }

        private void ReadQuality(IAccessible node, Rectangle clip, int depth, List<NetEaseChoice> choices, ref bool surround, ref bool master)
        {
            if (node == null || depth > 7 || expired) return;
            if (++visited > 2600 || watch.ElapsedMilliseconds > 1800) { expired = true; return; }
            var dom = Dom(node);
            if (dom == null) return;
            var attrs = new string[3];
            dom.NamedAttributes(3, new[] { "aria-label", "data-testid", "role" }, new short[3], attrs);
            if (attrs[1] == "tid_playlistcontent_scroll" || attrs[1] == "tid_vinyl_commentarea" || attrs[1] == "tid_scroll_container") return;
            if (attrs[2] == "img")
            {
                surround |= attrs[0] == "surround_audio";
                master |= attrs[0] == "master";
                return;
            }
            int role = Convert.ToInt32(node.get_accRole(0));
            node.accLocation(out int x, out int y, out int width, out int height, 0);
            if (role == 18) clip.Intersect(new Rectangle(x, y, width, height)); // The native scrolling pane clips its rows.
            if (role == 41)
            {
                string name = node.get_accName(0) ?? "";
                if (!Array.Exists(qualityNames, item => name.StartsWith(item, StringComparison.Ordinal))) return;
                var row = node.accParent as IAccessible;
                if (row == null || row.get_accDefaultAction(0) != "click") return;
                row.accLocation(out x, out y, out width, out height, 0);
                AddChoice(row, Rectangle.Intersect(clip, new Rectangle(x, y, width, height)), choices);
                return;
            }
            int count = node.accChildCount;
            for (int i = 1; i <= count && !expired; i++)
            {
                try { ReadQuality(node.get_accChild(i) as IAccessible, clip, depth + 1, choices, ref surround, ref master); }
                catch (COMException) { }
                catch (ArgumentException) { }
            }
        }

        private void ReadGlyph(IAccessible node, NetEaseControl control, int depth)
        {
            if (depth > 3 || node == null) return;
            var dom = Dom(node);
            if (dom == null) return;
            string[] values = new string[2];
            dom.NamedAttributes(2, new[] { "aria-label", "title" }, new short[2], values);
            if (control == NetEaseControl.Play)
            {
                if (values[0] == "pause") { page.Playing = true; return; }
                if (values[0] == "play") { page.Playing = false; return; }
            }
            else
            {
                switch (values[1])
                {
                    case "列表循环": case "单曲循环": case "随机播放": case "顺序播放": case "心动模式":
                        page.OrderMode = values[1]; return;
                }
            }
            for (int i = 1; i <= Math.Min(node.accChildCount, 6); i++)
                ReadGlyph(node.get_accChild(i) as IAccessible, control, depth + 1);
        }

        private void ReadProgress(IAccessible node)
        {
            // Prefer the slider's numeric and CSS values before inspecting a filled child track.
            var dom = Dom(node);
            if (dom == null) return;
            string[] values = new string[4];
            dom.NamedAttributes(4, new[] { "aria-valuenow", "aria-valuemin", "aria-valuemax", "style" }, namespaces, values);
            if (double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double now) &&
                double.TryParse(values[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double max))
            {
                double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double min);
                if (max > min && now >= min && now <= max) { page.PositionFraction = (now - min) / (max - min); return; }
            }
            page.PositionFraction = TrackPosition(values[3]);
            if (page.PositionFraction.HasValue || !page.Controls.TryGetValue(NetEaseControl.Progress, out Rectangle track)) return;
            double? fraction = null;
            for (int i = 1; i <= Math.Min(node.accChildCount, 8); i++)
            {
                var child = node.get_accChild(i) as IAccessible;
                if (child == null) continue;
                child.accLocation(out int x, out int y, out int w, out int h, 0);
                if (x != track.X || y != track.Y || h != track.Height || w <= 0 || w >= track.Width) continue;
                if (fraction.HasValue) return;
                fraction = (double)w / track.Width;
            }
            page.PositionFraction = fraction;
        }

        private bool Add(NetEaseControl control, IAccessible node)
        {
            node.accLocation(out int x, out int y, out int width, out int height, 0);
            var rect = new Rectangle(x, y, width, height);
            if (control == NetEaseControl.Lyrics && !NetEasePage.LyricsVisibleIn(page.SongViewport, rect)) return false;
            if (control == NetEaseControl.CommentsArea && !page.SongViewport.IntersectsWith(rect)) return false;
            if (width <= 0 || height <= 0 || (!page.Minimized && !page.SourceBounds.IntersectsWith(rect)) || duplicates.Contains(control)) return false;
            if (page.Controls.ContainsKey(control))
            { duplicates.Add(control); page.Controls.Remove(control); Actions.Remove(control); return false; }
            page.Controls.Add(control, rect);
            Actions.Add(control, node);
            return true;
        }
    }
}
