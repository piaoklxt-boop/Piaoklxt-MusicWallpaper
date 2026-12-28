using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using ThemeChange = QQMusicWallpaper.ThemeChange;

namespace QQMusicWallpaperThemeSync
{
    internal static class Program
    {
        private static Mutex instance;
        internal static void RunWorker(string root)
        {
            bool created;
            instance = new Mutex(true, @"Local\PiaoklxtMusicWallpaper.ThemeSync", out created);
            if (!created) return;
            try
            {
                Application.EnableVisualStyles();
                Application.Run(new ThemeContext(root));
            }
            finally { instance.ReleaseMutex(); instance.Dispose(); }
        }
        [STAThread]
        private static void Main(string[] args)
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            if (args.Length > 0 && args[0] == "--sample")
            {
                Color c; double light;
                if (!Sampler.TrySample(out c, out light)) Environment.Exit(2);
                Console.WriteLine("#{0:X2}{1:X2}{2:X2} brightness={3:F2}", c.R, c.G, c.B, light);
                return;
            }
            if (args.Length > 0 && args[0] == "--apply-once")
            {
                Color c; double light;
                if (!Sampler.TrySample(out c, out light)) Environment.Exit(2);
                ThemeRegistry.Backup(Path.Combine(root, "theme-original.reg.txt"));
                ThemeRegistry.Apply(c, null, false, false);
                Console.WriteLine("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                return;
            }
            if (args.Length > 0 && args[0] == "--restore")
            {
                ThemeRegistry.Restore(Path.Combine(root, "theme-original.reg.txt"));
                return;
            }
            bool created;
            instance = new Mutex(true, @"Local\PiaoklxtMusicWallpaper.ThemeSync", out created);
            if (!created) return;
            try
            {
                Application.EnableVisualStyles();
                Application.Run(new ThemeContext(root));
            }
            finally { instance.ReleaseMutex(); instance.Dispose(); }
        }
    }

    internal sealed class ThemeContext : ApplicationContext
    {
        private readonly string settingsPath;
        private readonly string backupPath;
        private readonly NotifyIcon tray;
        private readonly Control dispatcher;
        private readonly MenuItem accentItem;
        private readonly MenuItem brightnessItem;
        private readonly MenuItem shellItem;
        private readonly MenuItem appsItem;
        private readonly System.Threading.Timer timer;
        private readonly object updateLock = new object();
        private readonly Action<Color, bool?, bool, bool> applyRegistry = ThemeRegistry.Apply;
        private QQMusicWallpaper.WallpaperPlayer currentPlayer, samplePlayer;
        private QQMusicWallpaper.NetEaseMonitor sampleMonitor;
        private QQMusicWallpaper.NetEaseMonitor netEase;
        private QQMusicWallpaper.ThemeSamples samples = Sampler.CreateSamples();
        private bool shuttingDown;
        private bool enabled;
        private bool matchBrightness;
        private bool colorizeShell;
        private bool darkApps;
        private QQMusicWallpaper.ThemePalette palette;
        private QQMusicWallpaper.ThemePreferences officePreferences;
        private QQMusicWallpaper.ExplorerAppearanceSettings explorerPreferences;
        private readonly QQMusicWallpaper.AppearanceSurfaces surfaces;
        private bool wallpaperSessionActive;
        private Color lastColor = Color.Empty;
        private bool? lastLight;

        public ThemeContext(string root) : this(root, null, true)
        {
        }

        public ThemeContext(string root, bool showTray) : this(root, null, showTray)
        {
        }

        public ThemeContext(string root, ContextMenu hostMenu) : this(root, hostMenu, hostMenu == null)
        {
        }

        private ThemeContext(string root, ContextMenu hostMenu, bool showTray)
        {
            dispatcher = new Control();
            var dispatcherHandle = dispatcher.Handle;
            settingsPath = Path.Combine(root, "theme-sync.ini");
            backupPath = Path.Combine(root, "theme-original.reg.txt");
            QQMusicWallpaper.PlaybackAccent.ConfigureCache(Path.Combine(root, "lyrics-playback-color.ini"));
            QQMusicWallpaper.PlaybackAccent.NetEase.ConfigureCache(Path.Combine(root, "netease-album-cover-color.ini"));
            ReadSettings();
            explorerPreferences = QQMusicWallpaper.ExplorerAppearanceSettings.Load(QQMusicWallpaper.ExplorerAppearanceSettings.SettingsPath);
            surfaces = new QQMusicWallpaper.AppearanceSurfaces();
            // A backup can survive an abnormal termination. Restore it before a
            // new wallpaper session snapshots the user's current color choices.
            if (File.Exists(backupPath)) ThemeRegistry.Restore(backupPath);
            wallpaperSessionActive = showTray || hostMenu != null;
            var menu = hostMenu ?? new ContextMenu();
            accentItem = menu.MenuItems.Add("随 QQ 音乐桌面同步系统主题色", (s, e) => ToggleAccent());
            brightnessItem = menu.MenuItems.Add("同时切换系统明暗", (s, e) => ToggleBrightness());
            shellItem = menu.MenuItems.Add("任务栏与开始菜单跟随系统强调色", (s, e) => ToggleShell());
            appsItem = menu.MenuItems.Add("文件资源管理器等使用深色", (s, e) => ToggleApps());
            menu.MenuItems.Add("立即读取歌词配色", (s, e) => UpdateColor(true));
            if (showTray && hostMenu == null)
            {
                menu.MenuItems.Add("退出主题同步", (s, e) =>
                {
                    Shutdown();
                    ExitThread();
                });
                string iconPath = Path.Combine(root, "QQMusicThemeSync.ico");
                tray = new NotifyIcon { Icon = File.Exists(iconPath) ? new Icon(iconPath) : SystemIcons.Application,
                    Text = "QQ 音乐 · 系统主题同步", ContextMenu = menu, Visible = true };
                tray.DoubleClick += (s, e) => ToggleAccent();
            }
            // A 10-second poll made song changes visibly lag behind the wallpaper.
            // One sample takes ~0.1 s on this PC; only meaningful color changes
            // write registry values, so polling more often doesn't spam updates.
            // Sampling and system theme broadcasts must not block the wallpaper
            // controller's UI thread: its low-level mouse hook runs there.
            timer = new System.Threading.Timer(s => UpdateColor(false), null, 1500, 1500);
            UpdateMenu();
            if (enabled)
            {
                if (wallpaperSessionActive) ThemeRegistry.Backup(backupPath);
                UpdateColor(true);
            }
        }

        private void Post(Action action)
        {
            if (shuttingDown || dispatcher.IsDisposed || !dispatcher.IsHandleCreated) return;
            dispatcher.BeginInvoke(action);
        }

        public void RequestToggleAccent() { Post(ToggleAccent); }
        public void RequestToggleBrightness() { Post(ToggleBrightness); }
        public void RequestToggleShell() { Post(ToggleShell); }
        public void RequestToggleApps() { Post(ToggleApps); }
        public void RequestUpdateColor() { Post(() => UpdateColor(true)); }
        public void RequestPlayer(QQMusicWallpaper.WallpaperPlayer player, QQMusicWallpaper.NetEaseMonitor monitor)
        {
            Post(() =>
            {
                lock (updateLock)
                {
                    netEase = monitor;
                    currentPlayer = player;
                    SelectSampleSource();
                    lastColor = Color.Empty;
                    lastLight = null;
                    RefreshSurfaces();
                    UpdateColor(true);
                }
            });
        }

        private void SelectSampleSource()
        {
            var source = officePreferences.ColorPlayer(currentPlayer);
            var monitor = source == QQMusicWallpaper.WallpaperPlayer.NetEase && currentPlayer == source ? netEase : null;
            if (samplePlayer == source && sampleMonitor == monitor) return;
            samples.Dispose();
            samplePlayer = source;
            sampleMonitor = monitor;
            samples = source == QQMusicWallpaper.WallpaperPlayer.QQMusic ? Sampler.CreateSamples() :
                new QQMusicWallpaper.ThemeSamples(() =>
                {
                    var page = monitor != null ? monitor.Current :
                        QQMusicWallpaper.NetEaseAccessibility.Read(QQMusicWallpaper.PlayerWindows.NetEaseMain());
                    if (page == null || !page.IsLyrics || page.AlbumCover == null) return null;
                    var result = QQMusicWallpaper.NetEaseCoverPalette.Read(page.AlbumCover, page.UseDomainColors);
                    var live = monitor != null ? monitor.Current :
                        QQMusicWallpaper.NetEaseAccessibility.Read(QQMusicWallpaper.PlayerWindows.NetEaseMain());
                    return result != null && live?.IsLyrics == true && live.Window == page.Window && live.AlbumCover == page.AlbumCover &&
                        live.UseDomainColors == page.UseDomainColors ? result : null;
                }, sample => QQMusicWallpaper.PlaybackAccent.NetEase.AcceptGradient(sample.Color, sample.GradientEnd));
        }

        public void RequestBeginWallpaperSession() { Post(BeginWallpaperSession); }
        public void RequestEndWallpaperSession() { Post(EndWallpaperSession); }

        public void RequestApply(QQMusicWallpaper.ThemePreferences preferences, QQMusicWallpaper.ExplorerAppearanceSettings explorer, Action<string> completed)
        {
            QQMusicWallpaper.OperationLog.Record(QQMusicWallpaper.OperationKind.SettingsApply, "theme-queued");
            Post(() =>
            {
                QQMusicWallpaper.OperationLog.Record(QQMusicWallpaper.OperationKind.SettingsApply, "theme-started");
                string error = null;
                try
                {
                    lock (updateLock)
                    {
                        bool wasEnabled = enabled;
                        if (wasEnabled && !preferences.Enabled) ThemeRegistry.Restore(backupPath);
                        if (wasEnabled && colorizeShell && !preferences.ColorizeShell) ThemeRegistry.RestoreShell(backupPath);
                        if (wasEnabled && (darkApps || matchBrightness) && !preferences.DarkApps && !preferences.MatchBrightness)
                            ThemeRegistry.RestoreApplicationBrightness(backupPath);
                        enabled = preferences.Enabled;
                        matchBrightness = preferences.MatchBrightness;
                        colorizeShell = preferences.ColorizeShell;
                        darkApps = preferences.DarkApps;
                        palette = preferences.Palette;
                        officePreferences = preferences.Copy();
                        SelectSampleSource();
                        explorerPreferences = explorer.Copy();
                        if (!wasEnabled && enabled && wallpaperSessionActive) ThemeRegistry.Backup(backupPath);
                        SaveSettings();
                        lastColor = Color.Empty;
                        lastLight = null;
                        if (!UpdateColor(true)) throw new InvalidOperationException("Theme colors could not be applied.");
                        RefreshSurfaces();
                        QQMusicWallpaper.OperationLog.Record(QQMusicWallpaper.OperationKind.SettingsApply, "theme-saved");
                    }
                }
                catch (Exception ex)
                {
                    QQMusicWallpaper.RuntimeLog.Write("Theme preferences apply failed: " + ex.Message);
                    error = "主题同步设置未能完整应用，请重试。";
                }
                if (completed != null) completed(error);
            });
        }

        public void Shutdown()
        {
            if (dispatcher.InvokeRequired) { dispatcher.Invoke((Action)Shutdown); return; }
            timer.Dispose();
            samples.Dispose();
            lock (updateLock)
            {
                shuttingDown = true;
                wallpaperSessionActive = false;
                ThemeRegistry.Restore(backupPath);
                surfaces.Dispose();
            }
            if (tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
            }
        }

        private void ReadSettings()
        {
            officePreferences = QQMusicWallpaper.ThemePreferences.Load(settingsPath);
            palette = officePreferences.Palette;
            if (!File.Exists(settingsPath)) return;
            foreach (string line in File.ReadAllLines(settingsPath))
            {
                if (line == "Enabled=1") enabled = true;
                if (line == "MatchBrightness=1") matchBrightness = true;
                if (line == "ColorizeShell=1") colorizeShell = true;
                if (line == "DarkApps=1") darkApps = true;
            }
        }

        private void SaveSettings()
        {
            QQMusicWallpaper.AppearanceIni.WriteAtomic(settingsPath, CurrentPreferences().Serialize(), Encoding.UTF8);
            RefreshSurfaces();
            UpdateMenu();
        }

        private QQMusicWallpaper.ThemePreferences CurrentPreferences()
        {
            var value = officePreferences.Copy();
            value.Enabled = enabled; value.MatchBrightness = matchBrightness;
            value.ColorizeShell = colorizeShell; value.DarkApps = darkApps; value.Palette = palette;
            return value;
        }

        private void RefreshSurfaces()
        {
            surfaces.Configure(new QQMusicWallpaper.SurfaceAppearanceState(CurrentPreferences(), explorerPreferences,
                lastColor, wallpaperSessionActive && !shuttingDown, !shuttingDown, currentPlayer, netEase));
        }

        private void UpdateMenu()
        {
            accentItem.Checked = enabled;
            brightnessItem.Checked = matchBrightness;
            brightnessItem.Enabled = enabled;
            shellItem.Checked = colorizeShell;
            shellItem.Enabled = enabled;
            appsItem.Checked = darkApps;
            appsItem.Enabled = enabled;
        }

        private void ToggleAccent()
        {
            lock (updateLock)
            {
                if (!enabled)
                {
                    enabled = true;
                    SaveSettings();
                    if (wallpaperSessionActive)
                    {
                        ThemeRegistry.Backup(backupPath);
                    }
                    UpdateColor(true);
                }
                else
                {
                    enabled = false;
                    SaveSettings();
                    ThemeRegistry.Restore(backupPath);
                    lastColor = Color.Empty;
                    lastLight = null;
                }
            }
        }

        private void BeginWallpaperSession()
        {
            lock (updateLock)
            {
                if (wallpaperSessionActive || shuttingDown) return;
                wallpaperSessionActive = true;
                samples.Clear();
                lastColor = Color.Empty;
                lastLight = null;
                RefreshSurfaces();
                if (!enabled) return;
                ThemeRegistry.Backup(backupPath);
                UpdateColor(true);
            }
        }

        private void EndWallpaperSession()
        {
            lock (updateLock)
            {
                if (!wallpaperSessionActive) return;
                wallpaperSessionActive = false;
                samples.Clear();
                ThemeRegistry.Restore(backupPath);
                lastColor = Color.Empty;
                lastLight = null;
                // The restored QQ main window keeps its own display theme;
                // system/other application appearance is no longer active.
                UpdateColor(true);
                RefreshSurfaces();
            }
        }

        private void ToggleBrightness()
        {
            matchBrightness = !matchBrightness;
            SaveSettings();
            if (!matchBrightness) ThemeRegistry.RestoreApplicationBrightness(backupPath);
            if (enabled) UpdateColor(true);
        }

        private void ToggleShell()
        {
            colorizeShell = !colorizeShell;
            SaveSettings();
            if (!colorizeShell) ThemeRegistry.RestoreShell(backupPath);
            UpdateColor(true);
        }

        private void ToggleApps()
        {
            darkApps = !darkApps;
            SaveSettings();
            if (!darkApps && !matchBrightness) ThemeRegistry.RestoreApplicationBrightness(backupPath);
            UpdateColor(true);
        }

        private bool UpdateColor(bool force)
        {
            lock (updateLock)
            {
                if (!enabled || shuttingDown || (!wallpaperSessionActive &&
                    (!officePreferences.QQMusic || officePreferences.QQMusicTint <= 0))) return true;
                try
                {
                    bool playback = QQMusicWallpaper.ThemePaletteColors.UsesPlaybackColor(palette);
                    var sample = playback || (wallpaperSessionActive && matchBrightness) ? samples.Read() : null;
                    Color cached = samplePlayer == QQMusicWallpaper.WallpaperPlayer.NetEase ?
                        QQMusicWallpaper.PlaybackAccent.NetEase.LastSampledColor : QQMusicWallpaper.PlaybackAccent.LastSampledColor;
                    Color color = playback ? (sample == null ? cached : sample.Color) : QQMusicWallpaper.ThemePaletteColors.Resolve(palette, 0);
                    // Follow native lyric foreground contrast independently of accent color.
                    bool? light = matchBrightness ? (sample == null ? lastLight : (bool?)(sample.Brightness > .61)) : null;
                    if (color.IsEmpty)
                    {
                        if (force && wallpaperSessionActive) ThemeRegistry.ApplyBrightness(light, darkApps);
                        return true;
                    }
                    int delta = lastColor.IsEmpty ? 1000 : Math.Abs(color.R - lastColor.R) + Math.Abs(color.G - lastColor.G) + Math.Abs(color.B - lastColor.B);
                    if (force || (playback ? delta > 0 : delta > 35) || light != lastLight)
                    {
                        if (wallpaperSessionActive) applyRegistry(color, light, colorizeShell, darkApps);
                        lastColor = color;
                        lastLight = light;
                        RefreshSurfaces();
                    }
                }
                catch (Exception e)
                {
                    QQMusicWallpaper.RuntimeLog.Write("Theme color update failed: " + e.GetType().Name);
                    return false;
                }
                return true;
            }
        }
    }

    internal static class Sampler
    {
        internal static Func<QQMusicWallpaper.ThemeSample> ReadProperties = QQMusicWallpaper.QQMusicThemeProperties.ReadCurrent;
        internal static QQMusicWallpaper.ThemeSamples CreateSamples()
        {
            return new QQMusicWallpaper.ThemeSamples(() => ReadProperties(),
                sample => QQMusicWallpaper.PlaybackAccent.AcceptColor(sample.Color));
        }
        public static bool TrySample(out Color result, out double meanLight)
        {
            result = Color.Empty; meanLight = 0;
            var sample = ReadProperties();
            if (sample == null || sample.Color.IsEmpty) return false;
            result = sample.Color; meanLight = sample.Brightness;
            QQMusicWallpaper.PlaybackAccent.RememberColor(result);
            return true;
        }
    }

    internal static class ThemeRegistry
    {
        private const string Dwm = @"Software\Microsoft\Windows\DWM";
        private const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
        private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string Desktop = @"Control Panel\Desktop";
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wp, string lp, uint flags, uint timeout, out IntPtr result);

        public static void Backup(string path)
        {
            if (File.Exists(path)) return;
            var lines = new System.Collections.Generic.List<string>();
            Save(lines, Dwm, "AccentColor"); Save(lines, Dwm, "ColorizationColor"); Save(lines, Dwm, "ColorizationAfterglow");
            Save(lines, Dwm, "ColorPrevalence");
            SaveBinary(lines, Explorer, "AccentPalette");
            Save(lines, Personalize, "AppsUseLightTheme"); Save(lines, Personalize, "SystemUsesLightTheme"); Save(lines, Personalize, "ColorPrevalence");
            Save(lines, Desktop, "AutoColorization");
            File.WriteAllLines(path, lines.ToArray());
        }

        private static void Save(System.Collections.Generic.List<string> lines, string path, string name)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(path))
            {
                object value = key == null ? null : key.GetValue(name, null);
                lines.Add(path + "|" + name + "|" + (value == null ? "missing" : unchecked((uint)Convert.ToInt32(value)).ToString()));
            }
        }

        private static void SaveBinary(System.Collections.Generic.List<string> lines, string path, string name)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(path))
            {
                byte[] value = key == null ? null : key.GetValue(name, null) as byte[];
                lines.Add(path + "|" + name + "|" + (value == null ? "missing" : "base64:" + Convert.ToBase64String(value)));
            }
        }

        public static void Restore(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] fields = line.Split('|');
                if (fields.Length != 3) continue;
                using (var key = Registry.CurrentUser.CreateSubKey(fields[0]))
                {
                    if (fields[2] == "missing") key.DeleteValue(fields[1], false);
                    else if (fields[2].StartsWith("base64:")) key.SetValue(fields[1], Convert.FromBase64String(fields[2].Substring(7)), RegistryValueKind.Binary);
                    else key.SetValue(fields[1], unchecked((int)UInt32.Parse(fields[2])), RegistryValueKind.DWord);
                }
            }
            Notify();
            File.Delete(path);
        }

        public static void RestoreApplicationBrightness(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] fields = line.Split('|');
                if (fields.Length != 3 || fields[0] != Personalize || fields[1] != "AppsUseLightTheme") continue;
                using (var key = Registry.CurrentUser.CreateSubKey(Personalize))
                {
                    if (fields[2] == "missing") key.DeleteValue(fields[1], false);
                    else key.SetValue(fields[1], unchecked((int)UInt32.Parse(fields[2])), RegistryValueKind.DWord);
                }
            }
            Notify();
        }

        public static void RestoreShell(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] fields = line.Split('|');
                if (fields.Length != 3 || fields[0] != Personalize ||
                    (fields[1] != "SystemUsesLightTheme" && fields[1] != "ColorPrevalence")) continue;
                using (var key = Registry.CurrentUser.CreateSubKey(Personalize))
                {
                    if (fields[2] == "missing") key.DeleteValue(fields[1], false);
                    else key.SetValue(fields[1], unchecked((int)UInt32.Parse(fields[2])), RegistryValueKind.DWord);
                }
            }
            Notify();
        }

        public static void Apply(Color c, bool? light, bool colorizeShell, bool darkApps)
        { Apply(c, light, colorizeShell, darkApps, path => Registry.CurrentUser.CreateSubKey(path), notifications.Request); }

        internal static void Apply(Color c, bool? light, bool colorizeShell, bool darkApps,
            Func<string, RegistryKey> open, Action<ThemeChange> notify)
        {
            bool changed = false, appearance = false;
            int rgb = (c.R << 16) | (c.G << 8) | c.B;
            int bgr = unchecked((int)0xFF000000) | (c.B << 16) | (c.G << 8) | c.R;
            using (var key = open(Dwm))
            {
                changed |= Write(key, "AccentColor", bgr, RegistryValueKind.DWord);
                changed |= Write(key, "ColorizationColor", rgb, RegistryValueKind.DWord);
                changed |= Write(key, "ColorizationAfterglow", rgb, RegistryValueKind.DWord);
                changed |= Write(key, "ColorPrevalence", 1, RegistryValueKind.DWord);
            }
            using (var key = open(Explorer))
            {
                // Menu DWORDs trigger system-wide refreshes even without a broadcast.
                // Leave them with Windows. The native taskbar reads our shared color.
                changed |= Write(key, "AccentPalette", MakePalette(c), RegistryValueKind.Binary);
            }
            using (var key = open(Desktop))
                changed |= Write(key, "AutoColorization", 0, RegistryValueKind.DWord);
            if (light.HasValue)
                using (var key = open(Personalize))
                    appearance |= Write(key, "AppsUseLightTheme", light.Value ? 1 : 0, RegistryValueKind.DWord);
            else if (darkApps)
                using (var key = open(Personalize))
                    appearance |= Write(key, "AppsUseLightTheme", 0, RegistryValueKind.DWord);
            if (colorizeShell)
                using (var key = open(Personalize))
                {
                    appearance |= Write(key, "ColorPrevalence", 1, RegistryValueKind.DWord);
                }
            if (appearance) notify(ThemeChange.Appearance);
            else if (changed) notify(ThemeChange.Accent);
        }

        private static bool Write(RegistryKey key, string name, object value, RegistryValueKind kind)
        {
            object before = key.GetValue(name);
            if (before is byte[] && value is byte[])
            {
                var a = (byte[])before; var b = (byte[])value;
                bool same = a.Length == b.Length;
                for (int i = 0; same && i < a.Length; i++) same = a[i] == b[i];
                if (same) return false;
            }
            else if (Equals(before, value)) return false;
            key.SetValue(name, value, kind);
            return true;
        }

        internal static void ApplyBrightness(bool? light, bool darkApps)
        {
            if (!light.HasValue && !darkApps) return;
            using (var key = Registry.CurrentUser.CreateSubKey(Personalize))
                if (Write(key, "AppsUseLightTheme", light == true ? 1 : 0, RegistryValueKind.DWord)) Notify();
        }

        private static byte[] MakePalette(Color c)
        {
            // UISettings reads Light3..Light1, Accent, Dark1..Dark3 in that
            // order. Keep the music color exact and adjust only its variants.
            double light = TextShade(c, true), dark = TextShade(c, false);
            double[] factors = {
                light + (1-light)*.62, light + (1-light)*.32, light, 0,
                dark, dark - (1+dark)*.2, dark - (1+dark)*.4, dark - (1+dark)*.56
            };
            var bytes = new byte[32];
            for (int i = 0; i < factors.Length; i++)
            {
                double f = factors[i];
                bytes[i * 4] = Shade(c.R, f);
                bytes[i * 4 + 1] = Shade(c.G, f);
                bytes[i * 4 + 2] = Shade(c.B, f);
            }
            return bytes;
        }

        private static double TextShade(Color c, bool light)
        {
            // Pick the least change with 4.5:1 contrast on #202020 or white.
            // Compare the rounded output, not the unquantized blend.
            double Linear(byte channel)
            {
                double v = channel / 255d;
                return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
            }
            int lo = 38, hi = 255;
            while (lo < hi)
            {
                int mid = (lo+hi)/2;
                double f = (light ? mid : -mid) / 255d;
                double y = .2126*Linear(Shade(c.R,f)) + .7152*Linear(Shade(c.G,f)) + .0722*Linear(Shade(c.B,f));
                if (light ? y >= .245 : y <= .18) hi = mid;
                else lo = mid+1;
            }
            return (light ? lo : -lo) / 255d;
        }

        private static byte Shade(byte channel, double factor)
        {
            return (byte)Math.Max(0, Math.Min(255, Math.Round(factor >= 0 ? channel + (255 - channel) * factor : channel * (1 + factor))));
        }

        private static void Notify()
        { notifications.Request(); }

        private static readonly QQMusicWallpaper.ThemeNotifications notifications = new QQMusicWallpaper.ThemeNotifications(DeliverNotifications);

        // Explorer and taskbar brushes already consume the shared color map.
        // A song accent is not a Windows visual-style replacement. Do not
        // invalidate theme handles in every process just to change one color.
        internal static void DeliverPlayback(ThemeChange change, IEnumerable<IntPtr> shell,
            Action<Action<IntPtr>> visitVisible, Func<IntPtr, int> send)
        {
            var sent = new HashSet<IntPtr>();
            void Update(IntPtr hwnd)
            {
                if (hwnd != IntPtr.Zero && sent.Add(hwnd)) send(hwnd);
            }
            foreach (IntPtr hwnd in shell) Update(hwnd);
            if (change == ThemeChange.Appearance) visitVisible(Update);
        }

        private static void DeliverNotifications(ThemeChange change)
        {
            if (change != ThemeChange.Restore)
            {
                var watch = Stopwatch.StartNew();
                int targets = 0, timeouts = 0, errors = 0;
                var shell = new[] { QQMusicWallpaper.Native.FindWindow("Shell_TrayWnd", null),
                    QQMusicWallpaper.Native.FindWindow("Progman", null) };
                DeliverPlayback(change, shell, VisitVisible, hwnd =>
                {
                    targets++;
                    int status = SendSettings(hwnd);
                    if (status == 1460) timeouts++;
                    else if (status != 0) errors++;
                    return status;
                });
                QQMusicWallpaper.RuntimeLog.Write("Theme update: kind=" + change + "; windows=" + targets +
                    "; timeouts=" + timeouts + "; errors=" + errors + "; elapsedMs=" + watch.ElapsedMilliseconds);
                return;
            }

            var elapsed = Stopwatch.StartNew(); int delayed = 0, visited = 0;
            uint self;
            using (var process = Process.GetCurrentProcess()) self = (uint)process.Id;
            var groups = new Dictionary<uint, List<IntPtr>>();
            QQMusicWallpaper.Native.EnumWindows((window, unused) =>
            {
                uint thread = QQMusicWallpaper.Native.GetWindowThreadProcessId(window, out uint pid);
                if (thread == 0 || pid == self) return true;
                if (!groups.TryGetValue(thread, out var list)) groups.Add(thread, list = new List<IntPtr>());
                list.Add(window);
                visited++;
                return true;
            }, IntPtr.Zero);
            // A queued redraw can stall the next settings message on the same
            // UI thread. Finish the settings phase before scheduling redraws.
            int denied = 0, failed = 0, unqueued = 0;
            Parallel.ForEach(groups, new ParallelOptions { MaxDegreeOfParallelism = 4 }, group =>
            {
                foreach (var window in group.Value)
                {
                    if (QQMusicWallpaper.Native.GetWindowThreadProcessId(window, out _) != group.Key) continue;
                    int error = SendSettings(window);
                    if (error == 1460) Interlocked.Increment(ref delayed);
                    else if (error == 5) Interlocked.Increment(ref denied);
                    else if (error != 0) Interlocked.Increment(ref failed);
                }
            });
            foreach (var group in groups)
                foreach (var window in group.Value)
                    if (QQMusicWallpaper.Native.GetWindowThreadProcessId(window, out _) == group.Key &&
                        !QueueTheme(window)) unqueued++;
            if (delayed + denied + failed + unqueued > 0 || elapsed.ElapsedMilliseconds > 1500)
                QQMusicWallpaper.RuntimeLog.Write("Theme notification batch: windows=" + visited +
                    "; timeouts=" + delayed + "; denied=" + denied + "; otherFailures=" + failed +
                    "; unqueued=" + unqueued + "; elapsedMs=" + elapsed.ElapsedMilliseconds);
        }

        private static void VisitVisible(Action<IntPtr> update)
        {
            uint self;
            using (var process = Process.GetCurrentProcess()) self = (uint)process.Id;
            var windows = new List<KeyValuePair<IntPtr, uint>>();
            QQMusicWallpaper.Native.EnumWindows((hwnd, unused) =>
            {
                if (QQMusicWallpaper.Native.IsWindowVisible(hwnd) &&
                    QQMusicWallpaper.Native.GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid != self)
                    windows.Add(new KeyValuePair<IntPtr, uint>(hwnd, pid));
                return true;
            }, IntPtr.Zero);
            // Serialize real light/dark updates off the hook thread. Re-check
            // ownership because another window may disappear during delivery.
            foreach (var pair in windows)
                if (QQMusicWallpaper.Native.IsWindowVisible(pair.Key) &&
                    QQMusicWallpaper.Native.GetWindowThreadProcessId(pair.Key, out uint owner) != 0 &&
                    owner == pair.Value) update(pair.Key);
        }

        internal static int SendSettings(IntPtr window)
        {
            // A string payload must be sent synchronously. Keep the full
            // response budget for each recipient, including hidden listeners.
            if (SendMessageTimeout(window, 0x001A, IntPtr.Zero, "ImmersiveColorSet", 0x23, 100, out _) != IntPtr.Zero)
                return 0;
            int error = Marshal.GetLastWin32Error();
            return error == 0 ? -1 : error;
        }

        // WM_THEMECHANGED has no pointer payload. Never wait on it.
        internal static bool QueueTheme(IntPtr window) =>
            QQMusicWallpaper.Native.PostMessage(window, 0x031A, IntPtr.Zero, IntPtr.Zero);
    }
}
