using System;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;

namespace QQMusicWallpaper;

internal enum DirectActionResult { Unsupported, Delivered, Rejected, Uncertain }
internal enum MediaSessionCommand { Toggle, Previous, Next, Seek, Play, Pause }

// Reflect the optional Windows 10 WinRT projection so the controller retains
// its existing framework target. No shell process, global media key or mouse.
internal static class MediaSessionCommands
{
    private const string Prefix = "Windows.Media.Control.GlobalSystemMediaTransportControlsSession";
    private static Type WinType(string name)
    { return Type.GetType(name + ", Windows.Media.Control, ContentType=WindowsRuntime", false); }
    private static object Call(object instance, Type type, string method, params object[] args)
    { return type.GetMethod(method).Invoke(instance, args); }
    private static object Property(object instance, Type type, string name)
    { return type.GetProperty(name).GetValue(instance, null); }
    private static object Await(object operation, Type result)
    {
        var assembly = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        foreach (var method in assembly.GetType("System.WindowsRuntimeSystemExtensions").GetMethods())
        {
            if (method.Name != "AsTask" || !method.IsGenericMethodDefinition || method.GetParameters().Length != 1 ||
                method.GetParameters()[0].ParameterType.Name != "IAsyncOperation`1") continue;
            var task = (Task)method.MakeGenericMethod(result).Invoke(null, new[] { operation });
            if (!task.Wait(1500)) throw new TimeoutException();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }
        throw new NotSupportedException();
    }
    private static object Session(WallpaperPlayer player)
    {
        Type managerType = WinType(Prefix + "Manager");
        Type sessionType = WinType(Prefix);
        if (managerType == null || sessionType == null) return null;
        object manager = Await(Call(null, managerType, "RequestAsync"), managerType);
        object selected = null;
        foreach (object session in (IEnumerable)Call(manager, managerType, "GetSessions"))
        {
            if (!string.Equals((string)Property(session, sessionType, "SourceAppUserModelId"), player == WallpaperPlayer.NetEase ? "cloudmusic.exe" : "Tencent.QQMusic", StringComparison.OrdinalIgnoreCase)) continue;
            if (selected != null) return null; // Never select a different/current player or guess among duplicates.
            selected = session;
        }
        return selected;
    }
    internal static string ReadPlaybackState()
    {
        return ReadPlaybackState(WallpaperPlayer.QQMusic);
    }
    internal static string ReadPlaybackState(WallpaperPlayer player)
    {
        object session = Session(player); if (session == null) return "Unavailable";
        object info = Call(session, WinType(Prefix), "GetPlaybackInfo");
        return Property(info, WinType(Prefix + "PlaybackInfo"), "PlaybackStatus").ToString();
    }
    internal static DirectActionResult Execute(uint processId, MediaSessionCommand command, long positionTicks)
    {
        return Execute(WallpaperPlayer.QQMusic, processId, command, positionTicks);
    }
    internal static DirectActionResult Execute(WallpaperPlayer player, uint processId, MediaSessionCommand command, long positionTicks)
    {
        return ExecuteCore(player, processId, command, positionTicks, null, null);
    }

    internal static DirectActionResult ForShortcut(WallpaperPlayer player, uint pid, MediaSessionCommand command, Func<bool> current)
    {
        return ExecuteCore(player, pid, command, 0, null, current);
    }

    internal static DirectActionResult SeekNetEase(uint processId, double fraction, Func<bool> current)
    {
        if (!(fraction >= 0 && fraction <= 1)) return DirectActionResult.Rejected;
        return ExecuteCore(WallpaperPlayer.NetEase, processId, MediaSessionCommand.Seek, 0, fraction, current);
    }

    private static DirectActionResult ExecuteCore(WallpaperPlayer player, uint processId, MediaSessionCommand command,
        long positionTicks, double? fraction, Func<bool> current)
    {
        try
        {
            if (!UniquePlayer(player, processId)) return DirectActionResult.Rejected;
            object session = Session(player);
            if (session == null) return DirectActionResult.Unsupported;
            return SendToSession(session, command, positionTicks, fraction,
                () => UniquePlayer(player, processId) && (current == null || current()));
        }
        catch (Exception error)
        {
            RuntimeLog.Write("Media session lookup: " + error.GetType().Name);
            return DirectActionResult.Unsupported;
        }
    }

    private static DirectActionResult SendToSession(object session, MediaSessionCommand command, long positionTicks,
        double? fraction, Func<bool> current)
    {
        bool attempted = false;
        try
        {
            Type sessionType = WinType(Prefix);
            object info = Call(session, sessionType, "GetPlaybackInfo");
            object controls = Property(info, WinType(Prefix + "PlaybackInfo"), "Controls");
            string capability, method;
            switch (command)
            {
                case MediaSessionCommand.Toggle: capability = "IsPlayPauseToggleEnabled"; method = "TryTogglePlayPauseAsync"; break;
                case MediaSessionCommand.Next: capability = "IsNextEnabled"; method = "TrySkipNextAsync"; break;
                case MediaSessionCommand.Previous: capability = "IsPreviousEnabled"; method = "TrySkipPreviousAsync"; break;
                case MediaSessionCommand.Seek: capability = "IsPlaybackPositionEnabled"; method = "TryChangePlaybackPositionAsync"; break;
                case MediaSessionCommand.Play: capability = "IsPlayEnabled"; method = "TryPlayAsync"; break;
                case MediaSessionCommand.Pause: capability = "IsPauseEnabled"; method = "TryPauseAsync"; break;
                default: return DirectActionResult.Unsupported;
            }
            if (!(bool)Property(controls, WinType(Prefix + "PlaybackControls"), capability)) return DirectActionResult.Unsupported;
            if (fraction.HasValue)
            {
                var timeline = Call(session, sessionType, "GetTimelineProperties");
                var timelineType = WinType(Prefix + "TimelineProperties");
                long ticks(string property) => ((TimeSpan)Property(timeline, timelineType, property)).Ticks;
                long start = ticks("StartTime"), end = ticks("EndTime");
                long min = ticks("MinSeekTime"), max = ticks("MaxSeekTime");
                if (start < 0 || end <= start || max <= min) return DirectActionResult.Unsupported;
                positionTicks = start + (long)Math.Round((end - start) * (decimal)fraction.Value);
                if (positionTicks < min || positionTicks > max) return DirectActionResult.Rejected;
            }
            if (!current()) return DirectActionResult.Rejected;
            if (command == MediaSessionCommand.Seek && positionTicks < 0) return DirectActionResult.Rejected;
            attempted = true;
            object operation = Call(session, sessionType, method, command == MediaSessionCommand.Seek ? new object[] { positionTicks } : new object[0]);
            // False/timeout after issuing a command is not permission to click again.
            return (bool)Await(operation, typeof(bool)) ? DirectActionResult.Delivered : DirectActionResult.Uncertain;
        }
        catch (Exception error)
        {
            RuntimeLog.Write("Native media command: " + command + "; attempted=" + attempted + "; " + error.GetType().Name);
            return attempted ? DirectActionResult.Uncertain : DirectActionResult.Unsupported;
        }
    }
    private static bool UniquePlayer(WallpaperPlayer player, uint processId)
    {
        if (player == WallpaperPlayer.NetEase)
            return processId != 0 && PlayerWindows.IsNetEase(PlayerWindows.NetEaseMain(), processId);
        var players = Process.GetProcessesByName("QQMusic");
        try { return players.Length == 1 && players[0].Id == processId && !players[0].HasExited; }
        finally { foreach (var process in players) process.Dispose(); }
    }
}
