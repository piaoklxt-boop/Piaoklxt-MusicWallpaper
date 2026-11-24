using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace QQMusicWallpaper;

internal sealed class PlaybackKeys
{
    private readonly Func<bool> active;
    private readonly Action<Keys> dispatch;
    private readonly HashSet<Keys> held = new HashSet<Keys>();
    internal readonly Native.LowLevelMouseProc Callback;

    internal PlaybackKeys(Func<bool> active, Action<Keys> dispatch)
    {
        this.active = active;
        this.dispatch = dispatch;
        Callback = OnKeyboard;
    }

    internal static bool Bound(Keys key) => key == Keys.Space || key == Keys.A || key == Keys.D || key == Keys.W || key == Keys.S;

    internal bool Handle(Keys key, bool down, bool modifiers)
    {
        if (!Bound(key)) return false;
        if (!down) return held.Remove(key);
        if (held.Contains(key)) return true;
        if (!modifiers || !active()) return false;
        held.Add(key);
        dispatch(key);
        return true;
    }

    private static bool Pressed(Keys key) => (Native.GetAsyncKeyState((int)key) & 0x8000) != 0;

    private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            var key = (Keys)Marshal.ReadInt32(data);
            if (Bound(key))
            {
                int msg = message.ToInt32();
                bool down = msg == 0x100 || msg == 0x104;
                bool modifiers = down && Pressed(Keys.ControlKey) && Pressed(Keys.Menu) &&
                    !Pressed(Keys.ShiftKey) && !Pressed(Keys.LWin) && !Pressed(Keys.RWin);
                if ((down || msg == 0x101 || msg == 0x105) && Handle(key, down, modifiers)) return new IntPtr(1);
            }
        }
        return Native.CallNextHookEx(IntPtr.Zero, code, message, data);
    }
}

internal sealed partial class WallpaperContext
{
    private IntPtr playbackHook;
    private int playbackEpoch;
    private readonly Func<WallpaperPlayer, uint, MediaSessionCommand, Func<bool>, DirectActionResult>
        shortcutMedia = MediaSessionCommands.ForShortcut;
    private volatile bool playbackKeysEnabled;
    private readonly Queue<Action> pendingPlaybackKeys = new Queue<Action>();
    private bool processingPlaybackKeys;

    private void RemovePlaybackHook()
    {
        var hook = Interlocked.Exchange(ref playbackHook, IntPtr.Zero);
        if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
    }

    private void QueuePlaybackShortcut(Keys key)
    {
        int epoch = playbackEpoch, generation = playerGeneration;
        var player = selectedPlayer;
        var source = qqWindow;
        uint pid = qqWindowProcessId;
        Func<bool> current = () => playbackKeysEnabled && enabled && embedded && !suspended && !exiting &&
            playbackEpoch == epoch && generation == playerGeneration && selectedPlayer == player &&
            source == qqWindow && pid == qqWindowProcessId && IsCurrentSourceWindow();
        lock (pendingPlaybackKeys)
        {
            if (pendingPlaybackKeys.Count >= 12) return;
            pendingPlaybackKeys.Enqueue(() => { if (current()) RunPlaybackShortcut(key, player, source, pid, current); });
            if (processingPlaybackKeys) return;
            processingPlaybackKeys = true;
        }
        ThreadPool.QueueUserWorkItem(_ =>
        {
            while (true)
            {
                Action action;
                lock (pendingPlaybackKeys)
                {
                    if (pendingPlaybackKeys.Count == 0) { processingPlaybackKeys = false; return; }
                    action = pendingPlaybackKeys.Dequeue();
                }
                try { action(); }
                catch (Exception error) { Log("Playback shortcut: " + error.GetType().Name); }
            }
        });
    }

    internal static MediaSessionCommand ShortcutCommand(Keys key)
    {
        switch (key)
        {
            case Keys.Space: return MediaSessionCommand.Toggle;
            case Keys.A: return MediaSessionCommand.Previous;
            case Keys.D: return MediaSessionCommand.Next;
            default: throw new ArgumentOutOfRangeException(nameof(key));
        }
    }

    internal static short ShortcutVolume(Keys key) => (short)(key == Keys.W ? 120 : key == Keys.S ? -120 : 0);

    private void RunPlaybackShortcut(Keys key, WallpaperPlayer player, IntPtr source, uint pid, Func<bool> current)
    {
        short volume = ShortcutVolume(key);
        if (volume == 0)
        {
            var result = shortcutMedia(player, pid, ShortcutCommand(key), current);
            if (result != DirectActionResult.Unsupported || !current()) return;
        }
        if (player == WallpaperPlayer.QQMusic)
        {
            // The QQ control snapshot and source selection both belong to the controller.
            window.BeginInvoke((Action)(() =>
            {
                if (!current()) return;
                if (volume != 0) QueueAdjustVolume(volume);
                else if (key == Keys.Space) TryInvokeQQControl("播放", "暂停", "Play", "Pause");
                else if (key == Keys.A) TryInvokeQQControl("上一首", "上一曲", "Previous", "Previous track");
                else TryInvokeQQControl("下一首", "下一曲", "Next", "Next track");
            }));
            return;
        }

        var control = volume != 0 ? NetEaseControl.Volume : key == Keys.Space ? NetEaseControl.Play :
            key == Keys.A ? NetEaseControl.Previous : NetEaseControl.Next;
        var page = NetEaseAccessibility.Read(source);
        if (!current() || !NetEaseCurrent(page)) return;
        if (!page.Controls.ContainsKey(control) && !page.HasPopup)
        {
            // A hidden bar is revealed by hover. Only an identified native control receives an action.
            var rect = page.SourceBounds;
            var point = new Point(rect.Left + rect.Width / 2, rect.Bottom - 30);
            NetEaseInput.Post(page, new Point(point.X - 18, point.Y), rect, WmMouseMove, IntPtr.Zero);
            NetEaseInput.Post(page, point, rect, WmMouseMove, IntPtr.Zero);
            for (int attempt = 0; attempt < 4 && !page.Controls.ContainsKey(control); attempt++)
            {
                Thread.Sleep(95);
                if (!current()) return;
                page = NetEaseAccessibility.Read(source);
                if (!NetEaseCurrent(page)) return;
            }
        }
        if (!current()) return;
        if (volume != 0) QueueNetEaseVolume(page, Screen.PrimaryScreen.WorkingArea, volume);
        else if (page.Controls.ContainsKey(control))
            NetEaseAccessibility.Invoke(source, control, () => current() && NetEaseCurrent(page));
    }
}
