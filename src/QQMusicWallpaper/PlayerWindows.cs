using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Text;

namespace QQMusicWallpaper;

internal enum WallpaperPlayer { QQMusic, NetEase }

internal static class PlayerWindows
{
    internal static WallpaperPlayer Parse(string value)
    {
        return string.Equals(value, "NetEase", StringComparison.OrdinalIgnoreCase)
            ? WallpaperPlayer.NetEase : WallpaperPlayer.QQMusic;
    }

    internal static string ProcessName(WallpaperPlayer player)
    { return player == WallpaperPlayer.NetEase ? "cloudmusic" : "QQMusic"; }

    internal static string ClassName(IntPtr hwnd)
    {
        var name = new StringBuilder(128);
        Native.GetClassName(hwnd, name, name.Capacity);
        return name.ToString();
    }

    internal static bool IsNetEase(IntPtr hwnd, uint expectedPid)
    {
        if (hwnd == IntPtr.Zero || ClassName(hwnd) != "OrpheusBrowserHost") return false;
        Native.GetWindowThreadProcessId(hwnd, out uint actual);
        return actual != 0 && (expectedPid == 0 || expectedPid == actual) && ProcessIdentity.Matches(actual, "cloudmusic");
    }

    internal static IntPtr NetEaseMain()
    {
        return FindNetEaseMain(false);
    }

    internal static IntPtr FindNetEaseMain(bool includeHidden)
    {
        IntPtr visible = IntPtr.Zero, hidden = IntPtr.Zero;
        int visibleCount = 0, hiddenCount = 0;
        Native.EnumWindows((hwnd, unused) =>
        {
            bool shown = Native.IsWindowVisible(hwnd);
            if ((!shown && !includeHidden) || !IsNetEase(hwnd, 0)) return true;
            if (shown)
            {
                visible = hwnd;
                return ++visibleCount == 1;
            }
            if (Native.GetWindowLongPtr(hwnd, -8) == IntPtr.Zero && BrowserWidget(hwnd) != IntPtr.Zero)
            {
                hidden = hwnd;
                hiddenCount++;
            }
            return true;
        }, IntPtr.Zero);
        if (visibleCount != 0) return visibleCount == 1 ? visible : IntPtr.Zero;
        return hiddenCount == 1 ? hidden : IntPtr.Zero;
    }

    internal static bool LaunchAccessible()
    {
        var processes = Process.GetProcessesByName("cloudmusic");
        try { if (processes.Length != 0) return false; }
        finally { foreach (var process in processes) process.Dispose(); }
        const string appPath = @"Software\Microsoft\Windows\CurrentVersion\App Paths\cloudmusic.exe";
        foreach (RegistryKey hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using (var key = hive.OpenSubKey(appPath))
            {
                string path = (key?.GetValue(null) as string)?.Trim('"');
                if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) ||
                    !string.Equals(Path.GetFileName(path), "cloudmusic.exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
                using (var launched = Process.Start(new ProcessStartInfo(path, "--force-renderer-accessibility") {
                    UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)
                })) return launched != null;
            }
        }
        return false;
    }

    internal static IntPtr BrowserWidget(IntPtr main)
    {
        IntPtr result = IntPtr.Zero;
        Native.EnumChildWindows(main, (child, unused) =>
        {
            if (ClassName(child) != "Chrome_WidgetWin_0") return true;
            if (result != IntPtr.Zero) { result = IntPtr.Zero; return false; }
            result = child;
            return true;
        }, IntPtr.Zero);
        return result;
    }
}
