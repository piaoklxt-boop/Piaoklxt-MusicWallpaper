using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace QQMusicWallpaper;

internal sealed partial class WallpaperContext
{
    private enum VolumeSource { Detect, NetEase, Windows }

    private NetEasePage volumePage;
    private Rectangle volumeAnchor;
    private VolumeSource volumeSource;
    private int volumeEpoch;
    private bool volumeBusy, volumePending;
    private float? requestedLevel;
    private List<float> volumeSteps;

    private void ResetNetEaseVolume()
    {
        Interlocked.Increment(ref volumeEpoch);
        volumeSource = VolumeSource.Detect;
        if (volumePage != null) volumeOverlay?.Hide();
        volumePage = null;
        volumePending = false;
        requestedLevel = null;
        volumeSteps?.Clear();
    }

    private void QueueNetEaseVolume(NetEasePage page, Rectangle work, short wheel)
    {
        int generation = playerGeneration;
        window.BeginInvoke((Action)delegate
        {
            if (generation != playerGeneration || !NetEaseCurrent(page)) return;
            if (volumePage == null || volumePage.Window != page.Window || volumePage.Widget != page.Widget ||
                volumePage.SourceBounds != page.SourceBounds || (!volumeBusy && !volumeOverlay.Visible))
                ResetNetEaseVolume();
            volumePage = page;
            volumeAnchor = page.Project(NetEaseControl.Volume, work);
            if (wheel != 0)
            {
                if (volumeSteps == null) volumeSteps = new List<float>();
                volumeSteps.Add(wheel / 120f * .05f);
            }
            volumePending = true;
            DrainNetEaseVolume();
        });
    }

    private void OnVolumeRequested(float level)
    {
        if (selectedPlayer == WallpaperPlayer.NetEase)
        {
            if (volumeSource == VolumeSource.Detect || !NetEaseCurrent(volumePage)) return;
            requestedLevel = level;
            volumeSteps?.Clear();
            volumePending = true;
            DrainNetEaseVolume();
            return;
        }
        if (volumeOverlay.IsNetEaseVolume) return;
        Native.GetWindowThreadProcessId(qqWindow, out var processId);
        if (processId != 0) AudioSessionVolume.TrySet(processId, level, out _);
    }

    // Queue and popup state belong to the controller thread. Only one accessibility write runs at a time.
    private void DrainNetEaseVolume()
    {
        if (volumeBusy || !volumePending || volumePage == null) return;
        var page = volumePage;
        int epoch = volumeEpoch;
        var source = volumeSource;
        float? absolute = requestedLevel;
        var steps = volumeSteps?.ToArray();
        volumeSteps?.Clear();
        requestedLevel = null;
        volumePending = false;
        volumeBusy = true;
        Func<float, float> change = null;
        if (absolute.HasValue || (steps != null && steps.Length != 0))
            change = prior =>
            {
                float next = absolute ?? prior;
                if (steps != null)
                    foreach (float step in steps) next = Math.Max(0f, Math.Min(1f, next + step));
                return next;
            };

        AccessibilityWork.Current.Queue(_ =>
        {
            Func<bool> current = () => epoch == Interlocked.CompareExchange(ref volumeEpoch, 0, 0) && NetEaseCurrent(page);
            bool delivered = false;
            float level = 0;
            try
            {
                var result = DirectActionResult.Unsupported;
                if (source != VolumeSource.Windows)
                {
                    result = NetEaseAccessibility.ApplyVolume(page, current, change, out level);
                    if (result == DirectActionResult.Delivered) { source = VolumeSource.NetEase; delivered = true; }
                }
                if (source != VolumeSource.NetEase && result == DirectActionResult.Unsupported && current() &&
                    AudioSessionVolume.TryGet(page.ProcessId, out level))
                {
                    source = VolumeSource.Windows;
                    delivered = change == null || (current() && AudioSessionVolume.TrySet(page.ProcessId, change(level), out level));
                }
            }
            catch (Exception error) { RuntimeLog.Write("NetEase volume: " + error.GetType().Name); }
            try
            {
                window.BeginInvoke((Action)delegate
                {
                    volumeBusy = false;
                    if (epoch == volumeEpoch)
                    {
                        if (!delivered || !NetEaseCurrent(page)) ResetNetEaseVolume();
                        else
                        {
                            volumeSource = source;
                            if (!volumePending) volumeOverlay.ShowSourceLevel(volumeAnchor, level,
                                source == VolumeSource.NetEase ? "网易云" : "Windows");
                        }
                    }
                    DrainNetEaseVolume();
                });
            }
            catch (InvalidOperationException) { }
        });
    }
}
