using System;
using System.Runtime.InteropServices;

namespace QQMusicWallpaper;

// Chromium reports structural changes on a render-host child HWND. Listen
// only to the selected process; a missed event falls back to the idle scan.
internal sealed class NetEasePageEvents : IDisposable
{
    private delegate void WinEvent(IntPtr hook, uint type, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEvent callback, uint pid, uint thread, uint flags);
    [DllImport("user32")] private static extern bool UnhookWinEvent(IntPtr hook);
    private readonly WinEvent callback;
    private IntPtr source, hook;

    internal NetEasePageEvents(Action<IntPtr> hint)
    {
        callback = (handle, type, hwnd, obj, child, thread, time) =>
        {
            IntPtr current = source;
            if (handle != hook || current == IntPtr.Zero || obj != -4 || hwnd == IntPtr.Zero) return;
            if (hwnd == current || Native.GetAncestor(hwnd, 2) == current) hint(current);
        };
    }

    internal void Bind(IntPtr window)
    {
        if (window == source) return;
        Dispose();
        if (window == IntPtr.Zero) return;
        Native.GetWindowThreadProcessId(window, out uint pid);
        if (pid == 0) return;
        source = window;
        hook = SetWinEventHook(0x8002, 0x8004, IntPtr.Zero, callback, pid, 0, 0);
    }

    public void Dispose()
    {
        source = IntPtr.Zero;
        if (hook != IntPtr.Zero) { UnhookWinEvent(hook); hook = IntPtr.Zero; }
    }
}
