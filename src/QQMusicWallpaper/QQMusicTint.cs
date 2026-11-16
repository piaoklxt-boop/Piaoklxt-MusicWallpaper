using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace QQMusicWallpaper;

internal static class QQMusicTint
{
    // Read-only native accent is deliberately independent of the global palette
    // and tone. Never publish the displayed color back into PlaybackAccent.
    internal static int Resolve(ThemePreferences theme, Color nativeAccent, bool active)
    {
        if (theme == null || !active || !theme.Enabled || !theme.QQMusic || nativeAccent.IsEmpty) return 0;
        int strength = Math.Max(0, Math.Min(45, theme.QQMusicTint));
        return strength == 0 ? 0 : Color.FromArgb((strength * 255 + 50) / 100, nativeAccent).ToArgb();
    }
}

// One controller-owned renderer, change-only asynchronous messages. The lock
// makes detach atomic with theme-worker sends during renderer replacement.
internal sealed class RendererTintChannel
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);
    internal static readonly uint Message = RegisterWindowMessage("PiaoklxtMusicWallpaper.QQMusicTint.v1");
    private readonly object gate = new object();
    private readonly Func<uint, IntPtr> find;
    private uint pid;
    private IntPtr window;
    private int? sent;
    private DateTime nextDiscovery;

    internal RendererTintChannel(Func<uint, IntPtr> find) { this.find = find; }
    internal void SetTarget(uint processId)
    {
        lock (gate) { pid = processId; window = IntPtr.Zero; sent = null; nextDiscovery = DateTime.MinValue; }
    }
    internal void Apply(int argb)
    {
        lock (gate)
        {
            if (pid == 0 || Message == 0) return;
            uint owner;
            if (window != IntPtr.Zero && (!Native.IsWindow(window) ||
                Native.GetWindowThreadProcessId(window, out owner) == 0 || owner != pid))
            { window = IntPtr.Zero; sent = null; nextDiscovery = DateTime.MinValue; }
            if (window == IntPtr.Zero)
            {
                if (DateTime.UtcNow < nextDiscovery) return;
                nextDiscovery = DateTime.UtcNow.AddSeconds(1);
                window = find(pid);
                if (window == IntPtr.Zero) return;
                Native.GetWindowThreadProcessId(window, out owner);
                if (owner != pid) { window = IntPtr.Zero; return; }
            }
            if (sent == argb) return;
            if (Native.PostMessage(window, Message, new IntPtr(argb), IntPtr.Zero)) sent = argb;
            else { window = IntPtr.Zero; sent = null; }
        }
    }
}
