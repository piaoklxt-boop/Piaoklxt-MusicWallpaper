using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace QQMusicWallpaper;

// Durable last-known native lyric color; no window or image sampling.
internal static class PlaybackAccent
{
    internal static readonly PlayerColorCache QQ = new PlayerColorCache("QQMusic.Lyrics.SV_HighlightColor.v1");
    internal static readonly PlayerColorCache NetEase = new PlayerColorCache("NetEase.Lyrics.AlbumCover.EdgeColors.v1");
    internal static Color LastSampledColor { get { return QQ.LastSampledColor; } }
    internal static Action<string, string> WriteCache { get { return QQ.WriteCache; } set { QQ.WriteCache = value; } }
    internal static void RememberColor(Color value) { QQ.RememberColor(value); }
    internal static Action AcceptColor(Color value) { return QQ.AcceptColor(value); }
    internal static void ConfigureCache(string path) { QQ.ConfigureCache(path); }
}

internal sealed class PlayerColorCache
{
    private volatile int sampledColor;
    internal Color LastSampledColor { get { int value = sampledColor; return value == 0 ? Color.Empty : Color.FromArgb(value); } }
    private readonly string controlIdentity;
    internal PlayerColorCache(string identity) { controlIdentity = identity; }
    private readonly object colorGate = new object();
    private readonly object saveGate = new object();
    private string cachePath;
    private int persistedColor, sampledEnd, persistedEnd;

    internal Color GradientEnd(Color first)
    {
        lock (colorGate) return !first.IsEmpty && first.ToArgb() == sampledColor && sampledEnd != 0 ?
            Color.FromArgb(sampledEnd) : Color.Empty;
    }
    private bool saveInProgress;
    private bool saveFailureReported;
    internal Action<string, string> WriteCache = (path, text) => AppearanceIni.WriteAtomic(path, text, Encoding.UTF8);

    // Only values read from the named native property may enter this cache.
    internal void RememberColor(Color value)
    {
        Action save = AcceptColor(value);
        if (save != null) save();
    }

    // Commit the accepted property in memory only. The caller may hold its
    // session lock; disk work must run after releasing that lock.
    internal Action AcceptColor(Color value) { return AcceptGradient(value, Color.Empty); }

    internal Action AcceptGradient(Color value, Color end)
    {
        if (value.IsEmpty) return null;
        lock (colorGate)
        {
            sampledColor = value.ToArgb();
            sampledEnd = end.IsEmpty ? 0 : end.ToArgb();
            return string.IsNullOrEmpty(cachePath) || (persistedColor == sampledColor && persistedEnd == sampledEnd && !saveInProgress) ? null : (Action)SaveColor;
        }
    }

    private void SaveColor()
    {
        lock (saveGate)
        {
            string path; int color, end;
            lock (colorGate)
            {
                path = cachePath; color = sampledColor; end = sampledEnd;
                if (string.IsNullOrEmpty(path) || color == 0 || (persistedColor == color && persistedEnd == end)) return;
                saveInProgress = true;
            }
            try
            {
                WriteCache(path, "Control=" + controlIdentity + "\nColor=" +
                    (color & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture) + "\n" +
                    (end == 0 ? "" : "End=" + (end & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture) + "\n"));
                lock (colorGate) { persistedColor = color; persistedEnd = end; saveFailureReported = false; }
            }
            catch (IOException) { ReportSaveFailure(); }
            catch (UnauthorizedAccessException) { ReportSaveFailure(); }
            finally { lock (colorGate) { saveInProgress = false; } }
        }
    }

    private void ReportSaveFailure()
    {
        if (!saveFailureReported) RuntimeLog.Write("Confirmed playback color could not be saved; retrying on the next accepted property read.");
        saveFailureReported = true;
    }

    internal void ConfigureCache(string path)
    {
        lock (saveGate)
        lock (colorGate)
        {
            cachePath = path; sampledColor = persistedColor = sampledEnd = persistedEnd = 0; saveFailureReported = false;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                bool identified = false; int rgb = -1, end = -1;
                foreach (string line in File.ReadAllLines(path))
                {
                    if (line == "Control=" + controlIdentity) identified = true;
                    if (line.StartsWith("End=") && line.Length == 10 &&
                        int.TryParse(line.Substring(4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int stop)) end = stop;
                    if (line.StartsWith("Color=") && line.Length == 12 &&
                        int.TryParse(line.Substring(6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int parsed)) rgb = parsed;
                }
                if (identified && rgb >= 0 && rgb <= 0xFFFFFF)
                {
                    sampledColor = persistedColor = Color.FromArgb(255, Color.FromArgb(rgb)).ToArgb();
                    if (end >= 0) sampledEnd = persistedEnd = Color.FromArgb(255, Color.FromArgb(end)).ToArgb();
                }
            }
            catch (IOException) { RuntimeLog.Write("Confirmed playback color cache could not be read."); }
            catch (UnauthorizedAccessException) { RuntimeLog.Write("Confirmed playback color cache is not readable."); }
        }
    }
}
