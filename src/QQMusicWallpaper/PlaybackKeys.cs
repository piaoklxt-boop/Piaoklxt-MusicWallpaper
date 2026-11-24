using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace QQMusicWallpaper;

internal sealed partial class WallpaperContext
{
    private PlaybackHotkeys playbackHotkeys;
    private Keys[] shortcutPreferences = new Keys[PlaybackHotkeys.Actions.Length];
    private int playbackEpoch;
    private readonly Func<WallpaperPlayer, uint, MediaSessionCommand, Func<bool>, DirectActionResult>
        shortcutMedia = MediaSessionCommands.ForShortcut;
    private volatile bool playbackKeysEnabled;
    private readonly Queue<Action> pendingPlaybackKeys = new Queue<Action>();
    private bool processingPlaybackKeys;

    private string ConfigureShortcuts(Keys[] keys, bool enabledKeys, bool validate)
    {
        if (playbackHotkeys == null) return null;
        string error = null;
        if (enabledKeys && (embedded || validate)) error = playbackHotkeys.Configure(keys, validate);
        if (!embedded || !enabledKeys) playbackHotkeys.Clear();
        if (error == null || !validate)
        {
            Interlocked.Increment(ref playbackEpoch);
            shortcutPreferences = keys;
            playbackKeysEnabled = enabledKeys;
        }
        RefreshShortcutStatus();
        if (embedded && enabledKeys && (error == null || !validate))
        {
            var bindings = new string[PlaybackHotkeys.Actions.Length];
            for (int i = 0; i < bindings.Length; i++)
            {
                var chord = playbackHotkeys.Active(i);
                bindings[i] = PlaybackHotkeys.Labels[i] + "=" + (chord == Keys.None ? "unavailable" : PlaybackHotkeys.Name(chord));
            }
            Log("Playback shortcuts registered: " + string.Join(", ", bindings));
        }
        if (error != null) Log("Playback shortcuts: " + error);
        return error;
    }

    private void RefreshShortcutStatus()
    {
        if (controlPanel != null && !controlPanel.IsDisposed)
            controlPanel.SetShortcutStatus(playbackHotkeys, embedded && playbackKeysEnabled);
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
        OperationLog.Record(OperationKind.DesktopInteraction, "global-" + player + "-" +
            (ShortcutVolume(key) == 0 ? ShortcutCommand(key).ToString() : key == Keys.W ? "VolumeUp" : "VolumeDown"));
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
