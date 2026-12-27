using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace QQMusicWallpaper;

internal static class QQMusicTint
{
    // Use the same palette/tone as every other appearance surface. Displayed
    // colors must never feed back into the native PlaybackAccent source.
    internal static int Resolve(ThemePreferences theme, Color accent, bool active)
    {
        if (theme == null || !active || !theme.Enabled || !theme.QQMusic || accent.IsEmpty) return 0;
        int strength = Math.Max(0, Math.Min(45, theme.QQMusicTint));
        return strength == 0 ? 0 : Color.FromArgb((strength * 255 + 50) / 100, ThemePaletteColors.ApplyTone(accent, theme.Tone)).ToArgb();
    }
}

// One controller-owned renderer: asynchronous solid changes and bounded color
// map transfers. Detach is atomic with sends during renderer replacement.
internal sealed class RendererTintChannel
{
    internal const int FieldTag = 0x51544631;
    internal const int FieldBytes = 4 + 64 * 40 * 4;
    [StructLayout(LayoutKind.Sequential)]
    internal struct CopyData { internal IntPtr Tag; internal int Size; internal IntPtr Data; }
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendField(IntPtr hwnd, uint message, IntPtr sender, ref CopyData data,
        uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);
    internal static readonly uint Message = RegisterWindowMessage("PiaoklxtMusicWallpaper.QQMusicTint.v1");
    internal static readonly uint EdgeMessage = RegisterWindowMessage("PiaoklxtMusicWallpaper.EdgeColor.v1");
    private int? edgeSent;
    private readonly object gate = new object();
    private readonly Func<uint, IntPtr> find;
    private uint pid;
    private IntPtr window;
    private int? sent;
    private DateTime nextDiscovery;
    private DateTime nextField;
    private Bitmap lastField;
    private int lastStrength;
    private IntPtr lastFieldWindow;

    internal RendererTintChannel(Func<uint, IntPtr> find) { this.find = find; }
    internal void SetTarget(uint processId)
    {
        lock (gate) { pid = processId; edgeSent = null; window = IntPtr.Zero; lastField = null; sent = null; nextDiscovery = nextField = DateTime.MinValue; }
    }
    internal void ApplyEdge(int rgb)
    {
        lock (gate)
        {
            if (EdgeMessage == 0 || !FindTarget() || edgeSent == rgb) return;
            if (Native.PostMessage(window, EdgeMessage, new IntPtr(rgb), IntPtr.Zero)) edgeSent = rgb;
        }
    }

    internal void Apply(int argb)
    {
        lock (gate)
        {
            if (!FindTarget()) return;
            lastField = null;
            if (sent == argb) return;
            if (Native.PostMessage(window, Message, new IntPtr(argb), IntPtr.Zero)) sent = argb;
            else { window = IntPtr.Zero; sent = null; }
        }
    }

    private bool FindTarget()
    {
        if (pid == 0 || Message == 0) return false;
        uint owner;
        if (window != IntPtr.Zero && (!Native.IsWindow(window) ||
            Native.GetWindowThreadProcessId(window, out owner) == 0 || owner != pid))
        { window = IntPtr.Zero; sent = null; nextDiscovery = DateTime.MinValue; }
        if (window == IntPtr.Zero)
        {
            if (DateTime.UtcNow < nextDiscovery) return false;
            nextDiscovery = DateTime.UtcNow.AddSeconds(1);
            edgeSent = null;
            window = find(pid);
            if (window == IntPtr.Zero) return false;
            Native.GetWindowThreadProcessId(window, out owner);
            if (owner != pid) { window = IntPtr.Zero; return false; }
        }
        return true;
    }

    internal bool ApplyField(Bitmap field, int strength)
    {
        lock (gate)
        {
            if (DateTime.UtcNow < nextField || !FindTarget()) return false;
            if (lastField == field && lastStrength == strength && lastFieldWindow == window) return true;
            byte[] bytes = EncodeField(field, strength);
            IntPtr memory = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, memory, bytes.Length);
                var packet = new CopyData { Tag = new IntPtr(FieldTag), Size = bytes.Length, Data = memory };
                UIntPtr result;
                // Fixed 10 KB generated color map; never a captured image. A
                // busy renderer gets a cooldown instead of blocking every tick.
                bool ok = SendField(window, 0x4A, IntPtr.Zero, ref packet, 2, 10, out result) != IntPtr.Zero && result != UIntPtr.Zero;
                lastField = ok ? field : null;
                lastStrength = strength;
                lastFieldWindow = window;
                sent = null; // Switching back to solid must replace the field.
                if (!ok) nextField = DateTime.UtcNow.AddSeconds(1);
                return ok;
            }
            finally { Marshal.FreeHGlobal(memory); }
        }
    }

    internal static byte[] EncodeField(Bitmap field, int strength)
    {
        if (field == null || field.Width != 64 || field.Height != 40) throw new ArgumentException("Invalid theme field dimensions");
        byte[] bytes = new byte[FieldBytes];
        Buffer.BlockCopy(BitConverter.GetBytes(Math.Max(0, Math.Min(45, strength))), 0, bytes, 0, 4);
        var pixels = field.LockBits(new Rectangle(0, 0, 64, 40), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < 40; y++) Marshal.Copy(new IntPtr(pixels.Scan0.ToInt64() + y * pixels.Stride), bytes, 4 + y * 256, 256); }
        finally { field.UnlockBits(pixels); }
        return bytes;
    }
}
