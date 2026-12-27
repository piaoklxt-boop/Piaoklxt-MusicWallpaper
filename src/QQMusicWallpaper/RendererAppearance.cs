using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace QQMusicWallpaper;

internal static class RendererAppearance
{
    // NetEase publishes a lyrics-side album background. QQ exposes an accent,
    // not a background, so use neutral dark/light bases without copying glyphs.
    internal static int EdgeRgb(WallpaperPlayer player, bool? light, ThemeTone tone, Color netEaseBackground)
    {
        if (player == WallpaperPlayer.NetEase && !netEaseBackground.IsEmpty)
            return ThemePaletteColors.ApplyTone(netEaseBackground, tone).ToArgb() & 0xffffff;
        bool useLight = tone == ThemeTone.Light || (tone == ThemeTone.Original && light == true);
        return useLight ? 0xf5f5f5 : 0x181818;
    }

    internal static readonly RendererTintChannel Tint = new RendererTintChannel(
        pid => FindSurface(pid, Native.FindWindow("Progman", null)));
    internal static IntPtr FindSurface(uint pid, IntPtr desktop)
    {
        if (desktop == IntPtr.Zero || !Native.IsWindow(desktop)) return IntPtr.Zero;
        IntPtr surface = IntPtr.Zero;
        Native.EnumChildWindows(desktop, (candidate, data) =>
        {
            Native.GetWindowThreadProcessId(candidate, out var owner);
            if (owner != pid) return true;
            var name = new StringBuilder(128);
            Native.GetClassName(candidate, name, name.Capacity);
            if (name.ToString() != "Win32CaptureSample.SampleWindow") return true;
            surface = candidate;
            return false;
        }, IntPtr.Zero);
        return surface;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    internal static void Apply(Process renderer, ExplorerAppearanceSettings appearance)
    {
        if (renderer == null) return;
        try
        {
            if (renderer.HasExited) return;
            uint pid = (uint)renderer.Id;
            uint message = RegisterWindowMessage("PiaoklxtMusicWallpaper.EdgeSettings.v1");
            if (message == 0) return;
            // The renderer is a child of Progman, so top-level enumeration alone
            // cannot find it. Identity is checked before sending the message.
            IntPtr surface = FindSurface(pid, Native.FindWindow("Progman", null));
            if (surface != IntPtr.Zero)
                Native.PostMessage(surface, message, appearance.ExtendBottom ? new IntPtr(1) : IntPtr.Zero,
                    IntPtr.Zero);
        }
        catch (InvalidOperationException) { }
    }
}
