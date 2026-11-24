using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace QQMusicWallpaper;

// Windows owns each chord for the lifetime of an active wallpaper. A zero preference selects an
// available default; a nonzero preference is an exact user choice and must never be substituted.
internal sealed class PlaybackHotkeys
{
    internal static readonly Keys[] Actions = { Keys.Space, Keys.A, Keys.D, Keys.W, Keys.S };
    internal static readonly string[] Labels = { "播放／暂停", "上一首", "下一首", "提高音量", "降低音量" };
    private static readonly string[] Names = { "Toggle", "Previous", "Next", "Louder", "Quieter" };
    internal static readonly Keys[] Modifiers = { Keys.Control | Keys.Alt, Keys.Control | Keys.Shift,
        Keys.Alt | Keys.Shift, Keys.Control | Keys.Alt | Keys.Shift, Keys.Control, Keys.Alt };
    internal static readonly List<Keys> MainKeys = BuildKeys();
    private readonly IntPtr window;
    private readonly Action<Keys> dispatch;
    private Dictionary<Keys, int> registrations = new Dictionary<Keys, int>();
    private Keys[] current = new Keys[Actions.Length];
    private int nextId = 0x3000;

    internal PlaybackHotkeys(IntPtr window, Action<Keys> dispatch) { this.window = window; this.dispatch = dispatch; }
    internal Keys Active(int i) => current[i];

    private static List<Keys> BuildKeys()
    {
        var keys = new List<Keys> { Keys.Space, Keys.Left, Keys.Right, Keys.Up, Keys.Down, Keys.Home, Keys.End,
            Keys.PageUp, Keys.PageDown, Keys.Insert, Keys.Delete };
        for (var key = Keys.A; key <= Keys.Z; key++) keys.Add(key);
        for (var key = Keys.D0; key <= Keys.D9; key++) keys.Add(key);
        for (var key = Keys.F1; key <= Keys.F11; key++) keys.Add(key);
        for (var key = Keys.NumPad0; key <= Keys.NumPad9; key++) keys.Add(key);
        return keys;
    }

    internal static string Name(Keys chord)
    {
        var key = chord & Keys.KeyCode;
        string name = key == Keys.Space ? "Space" : key >= Keys.D0 && key <= Keys.D9 ?
            ((int)key - (int)Keys.D0).ToString(CultureInfo.InvariantCulture) : key.ToString();
        return ((chord & Keys.Control) != 0 ? "Ctrl+" : "") + ((chord & Keys.Alt) != 0 ? "Alt+" : "") +
            ((chord & Keys.Shift) != 0 ? "Shift+" : "") + name;
    }

    internal static Keys[] Read(string text)
    {
        var result = new Keys[Actions.Length];
        for (int i = 0; i < result.Length; i++)
            result[i] = (Keys)AppearanceIni.ReadInt(text, "Shortcut" + Names[i], 0, 0, int.MaxValue);
        return result;
    }

    internal static string Serialize(Keys[] keys)
    {
        var text = new StringBuilder();
        for (int i = 0; i < keys.Length; i++) text.Append("Shortcut").Append(Names[i]).Append('=')
            .Append(((int)keys[i]).ToString(CultureInfo.InvariantCulture)).Append('\n');
        return text.ToString();
    }

    private static uint WindowsModifiers(Keys chord) => (uint)(((chord & Keys.Alt) != 0 ? 1 : 0) |
        ((chord & Keys.Control) != 0 ? 2 : 0) | ((chord & Keys.Shift) != 0 ? 4 : 0));

    private bool Reserve(Keys chord, Dictionary<Keys, int> requested)
    {
        if (requested.ContainsKey(chord)) return false;
        if (!registrations.TryGetValue(chord, out var id))
        {
            id = nextId++;
            if (nextId >= 0x5000) nextId = 0x3000;
            while (registrations.ContainsValue(id) || requested.ContainsValue(id))
            {
                id = nextId++;
                if (nextId >= 0x5000) nextId = 0x3000;
            }
            if (!Native.RegisterHotKey(window, id, WindowsModifiers(chord) | 0x4000, (uint)(chord & Keys.KeyCode))) return false;
        }
        requested.Add(chord, id);
        return true;
    }

    internal string Configure(Keys[] preferences, bool strict)
    {
        var wanted = new Dictionary<Keys, int>();
        var mapped = new Keys[Actions.Length];
        var failures = new List<string>();
        // Reserve explicit assignments first, including swaps of our own keys.
        for (int i = 0; i < mapped.Length; i++)
        {
            var chord = preferences[i];
            if (chord == Keys.None) continue;
            if (chord == (Keys.Control | Keys.Alt | Keys.U) ||
                Array.IndexOf(Modifiers, chord & Keys.Modifiers) < 0 || !MainKeys.Contains(chord & Keys.KeyCode) ||
                !Reserve(chord, wanted)) failures.Add(Labels[i] + " " + Name(chord) + " 已占用、重复或不可用");
            else mapped[i] = chord;
        }
        for (int i = 0; i < mapped.Length; i++)
        {
            if (preferences[i] != Keys.None) continue;
            foreach (var modifier in new[] { Keys.Control | Keys.Alt, Keys.Control | Keys.Alt | Keys.Shift })
            {
                var chord = modifier | Actions[i];
                if (Reserve(chord, wanted)) { mapped[i] = chord; break; }
            }
            if (mapped[i] == Keys.None) failures.Add(Labels[i] + " 没有可用默认组合，请自定义");
        }
        if (strict && failures.Count != 0) ReleaseExcept(wanted, registrations);
        else
        {
            ReleaseExcept(registrations, wanted);
            registrations = wanted;
            current = mapped;
        }
        return failures.Count == 0 ? null : string.Join("。", failures.ToArray());
    }

    private void ReleaseExcept(Dictionary<Keys, int> old, Dictionary<Keys, int> keep)
    {
        foreach (var entry in old)
            if (!keep.ContainsKey(entry.Key)) Native.UnregisterHotKey(window, entry.Value);
    }

    internal void Clear()
    {
        foreach (var id in registrations.Values) Native.UnregisterHotKey(window, id);
        registrations.Clear();
        Array.Clear(current, 0, current.Length);
    }

    internal bool Receive(int id, IntPtr message)
    {
        uint payload = unchecked((uint)message.ToInt64());
        for (int i = 0; i < current.Length; i++)
        {
            var chord = current[i];
            if (chord == Keys.None || registrations[chord] != id || (payload >> 16) != (uint)(chord & Keys.KeyCode) ||
                (payload & 0xf) != WindowsModifiers(chord)) continue;
            dispatch(Actions[i]);
            return true;
        }
        return false;
    }
}
