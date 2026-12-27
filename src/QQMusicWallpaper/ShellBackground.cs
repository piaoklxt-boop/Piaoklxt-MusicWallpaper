using System;
using System.Drawing;
using System.IO.MemoryMappedFiles;
using System.Threading;

namespace QQMusicWallpaper;

// Matches qmw-background.hpp. Only the production appearance worker opens
// the session mapping. No window handles, pixels, or input cross the boundary.
internal sealed class ShellBackground : IDisposable
{
    internal const string Name = @"Local\Piaoklxt.MusicWallpaper.Background.v1";
    private MemoryMappedFile mapping;
    private MemoryMappedViewAccessor view;
    private readonly int[] colors = new int[14];
    private int revision;
    private bool published;
    internal int Flags => colors[1];
    internal int ColorAt(int index) => colors[index];

    internal ShellBackground(string name = null)
    {
        if (name == null) return;
        try
        {
            mapping = MemoryMappedFile.CreateOrOpen(name, 80, MemoryMappedFileAccess.ReadWrite);
            view = mapping.CreateViewAccessor(0, 80, MemoryMappedFileAccess.ReadWrite);
            revision = view.ReadInt32(0) & ~1;
            Clear();
        }
        catch (Exception error)
        {
            view?.Dispose(); mapping?.Dispose(); view = null; mapping = null;
            RuntimeLog.Write("Shell background unavailable: " + error.GetType().Name);
        }
    }

    internal static int Targets(SurfaceAppearanceState state)
    {
        if (!state.Active) return 0;
        return (state.Explorer.Enabled ? 1 : 0) |
            (state.Theme.TaskbarColors && state.Explorer.TaskbarTransparency < 100 ? 2 : 0);
    }

    internal void Publish(SurfaceAppearanceState state, Bitmap field, Color accent)
    {
        int targets = Targets(state);
        if (targets == 0) { Clear(); return; }
        bool changed = !published || colors[1] != targets;
        colors[1] = targets;
        // Sample the shared synthetic field, never the desktop or application.
        for (int i=0; i<11; i++)
        {
            int rgb = (field == null ? accent : field.GetPixel(
                i == 10 ? 2 : (field.Width - 1) * (i % 5) / 4,
                i == 10 ? field.Height / 2 : i < 5 ? 2 : field.Height - 2)).ToArgb() & 0xffffff;
            changed |= colors[i+3] != rgb;
            colors[i+3] = rgb;
        }
        if (!changed && unchecked((uint)(Environment.TickCount - colors[2])) < 1000) return;
        Commit(changed);
    }

    private void Commit(bool changed)
    {
        published = true;
        colors[2] = Environment.TickCount;
        if (changed) revision = unchecked(revision+2);
        if (view == null) return;
        // Readers keep the previous frame on a torn publication. A heartbeat
        // keeps solid colors alive without triggering material changes.
        if (!changed) { view.Write(8, colors[2]); return; }
        view.Write(0, revision-1);
        Thread.MemoryBarrier();
        view.WriteArray(4, colors, 1, 13);
        Thread.MemoryBarrier();
        view.Write(0, revision);
    }

    internal void Clear()
    {
        if (published && Flags == 0) return;
        Array.Clear(colors,0,colors.Length);
        Commit(true);
    }

    public void Dispose()
    {
        Clear();
        view?.Dispose(); mapping?.Dispose();
        view = null; mapping = null;
    }
}
