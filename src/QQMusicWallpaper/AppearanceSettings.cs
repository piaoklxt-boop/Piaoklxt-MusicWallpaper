using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Text.RegularExpressions;

namespace QQMusicWallpaper;

internal enum ThemeColorSource { CurrentPlayer, QQMusic, NetEase }

internal sealed class ThemePreferences
{
    public bool Enabled = true;
    public bool MatchBrightness;
    public bool ColorizeShell = true;
    public bool DarkApps = true;
    public ThemePalette Palette;
    public ThemeTone Tone;
    public ThemeColorSource ColorSource;
    public bool PlaybackKeys = true;
    public Keys[] Shortcuts = new Keys[PlaybackHotkeys.Actions.Length];

    internal WallpaperPlayer ColorPlayer(WallpaperPlayer selected)
    {
        return ColorSource == ThemeColorSource.NetEase ? WallpaperPlayer.NetEase :
            ColorSource == ThemeColorSource.QQMusic ? WallpaperPlayer.QQMusic : selected;
    }
    public bool GeneralApps = true;
    public int GeneralTint = 22;
    public bool QQMusic = true;
    public bool LyricsOnly = true;
    public int QQMusicTint = 22;
    public bool TaskbarColors = true;
    public bool Word = true;
    public bool Excel = true;
    public bool PowerPoint = true;
    public bool OfficeInterface = true;
    public bool OfficeContent = true;
    public int OfficeTint = 22;

    public static ThemePreferences Load(string path)
    {
        var value = new ThemePreferences();
        if (!File.Exists(path)) return value;
        string text = File.ReadAllText(path);
        value.Enabled = AppearanceIni.ReadInt(text, "Enabled", 1, 0, 1) == 1;
        value.MatchBrightness = AppearanceIni.ReadInt(text, "MatchBrightness", 0, 0, 1) == 1;
        value.ColorizeShell = AppearanceIni.ReadInt(text, "ColorizeShell", 1, 0, 1) == 1;
        value.DarkApps = AppearanceIni.ReadInt(text, "DarkApps", 1, 0, 1) == 1;
        value.Palette = (ThemePalette)AppearanceIni.ReadInt(text, "Palette", 0, 0, 5);
        value.Shortcuts = PlaybackHotkeys.Read(text);
        value.PlaybackKeys = AppearanceIni.ReadInt(text, "PlaybackKeys", 1, 0, 1) == 1;
        value.ColorSource = (ThemeColorSource)AppearanceIni.ReadInt(text, "ColorSource", 0, 0, 2);
        value.Tone = (ThemeTone)AppearanceIni.ReadInt(text, "Tone", 0, 0, 2);
        value.GeneralApps = AppearanceIni.ReadInt(text, "GeneralApps", 1, 0, 1) == 1;
        value.GeneralTint = AppearanceIni.ReadInt(text, "GeneralTint", 22, 0, 45);
        value.QQMusic = AppearanceIni.ReadInt(text, "QQMusic", 1, 0, 1) == 1;
        value.LyricsOnly = AppearanceIni.ReadInt(text, "LyricsOnly", 1, 0, 1) == 1;
        value.QQMusicTint = AppearanceIni.ReadInt(text, "QQMusicTint", 22, 0, 45);
        value.TaskbarColors = AppearanceIni.ReadInt(text, "TaskbarColors", 1, 0, 1) == 1;
        value.Word = AppearanceIni.ReadInt(text, "Word", 1, 0, 1) == 1;
        value.Excel = AppearanceIni.ReadInt(text, "Excel", 1, 0, 1) == 1;
        value.PowerPoint = AppearanceIni.ReadInt(text, "PowerPoint", 1, 0, 1) == 1;
        value.OfficeInterface = AppearanceIni.ReadInt(text, "OfficeInterface", 1, 0, 1) == 1;
        value.OfficeContent = AppearanceIni.ReadInt(text, "OfficeContent", 1, 0, 1) == 1;
        value.OfficeTint = AppearanceIni.ReadInt(text, "OfficeTint", 22, 0, 45);
        return value;
    }

    internal string Serialize()
    {
        return PlaybackHotkeys.Serialize(Shortcuts) + "Enabled=" + (Enabled ? 1 : 0) + "\nMatchBrightness=" + (MatchBrightness ? 1 : 0) +
            "\nColorizeShell=" + (ColorizeShell ? 1 : 0) + "\nDarkApps=" + (DarkApps ? 1 : 0) +
            "\nPlaybackKeys=" + (PlaybackKeys ? 1 : 0) + "\nColorSource=" + (int)ColorSource + "\nPalette=" + (int)Palette + "\nWord=" + (Word ? 1 : 0) + "\nExcel=" + (Excel ? 1 : 0) +
            "\nPowerPoint=" + (PowerPoint ? 1 : 0) + "\nOfficeInterface=" + (OfficeInterface ? 1 : 0) +
            "\nOfficeContent=" + (OfficeContent ? 1 : 0) + "\nOfficeTint=" + Math.Max(0, Math.Min(45, OfficeTint)) +
            "\nTone=" + (int)Tone + "\nGeneralApps=" + (GeneralApps ? 1 : 0) + "\nGeneralTint=" + Math.Max(0, Math.Min(45, GeneralTint)) +
            "\nLyricsOnly=" + (LyricsOnly ? 1 : 0) + "\nQQMusic=" + (QQMusic ? 1 : 0) + "\nQQMusicTint=" + Math.Max(0, Math.Min(45, QQMusicTint)) +
            "\nTaskbarColors=" + (TaskbarColors ? 1 : 0) + "\n";
    }

    internal ThemePreferences Copy()
    {
        var copy = (ThemePreferences)MemberwiseClone();
        copy.Shortcuts = (Keys[])Shortcuts.Clone();
        return copy;
    }
}

internal enum ExplorerHeaderStyle { ThemeColor, Neutral, Acrylic }

internal sealed class ExplorerAppearanceSettings
{
    public bool FolderSizes = true;
    public bool Enabled = true;
    public int Transparency = 30;
    public int TintGray = 61;
    public bool SidebarAcrylic = true;
    public bool FileAreaAcrylic = true;
    public ExplorerHeaderStyle HeaderStyle;
    public int HeaderTint = 38;
    // Runtime projection only. ThemePreferences owns persistence.
    internal bool TaskbarBackground;
    public bool TaskbarAcrylic;
    public int TaskbarTransparency = 65;
    public bool ExtendBottom;
    public int EdgeDepth = 1;

    public static string SettingsPath { get { return Path.Combine(AppPaths.DataDirectory, "explorer-appearance.ini"); } }

    public static ExplorerAppearanceSettings Load(string path)
    {
        var value = new ExplorerAppearanceSettings();
        if (!File.Exists(path)) return value;
        string text = File.ReadAllText(path);
        value.Enabled = AppearanceIni.ReadInt(text, "Enabled", 1, 0, 1) == 1;
        value.Transparency = AppearanceIni.ReadInt(text, "Transparency", 30, 0, 90);
        value.TintGray = AppearanceIni.ReadInt(text, "TintGray", 61, 0, 200);
        value.SidebarAcrylic = AppearanceIni.ReadInt(text, "SidebarAcrylic", 1, 0, 1) == 1;
        value.FileAreaAcrylic = AppearanceIni.ReadInt(text, "FileAreaAcrylic", 1, 0, 1) == 1;
        value.HeaderStyle = (ExplorerHeaderStyle)AppearanceIni.ReadInt(text, "HeaderStyle", 0, 0, 2);
        value.HeaderTint = AppearanceIni.ReadInt(text, "HeaderTint", 38, 0, 100);
        value.TaskbarAcrylic = AppearanceIni.ReadInt(text, "TaskbarAcrylic", 0, 0, 1) == 1;
        value.TaskbarTransparency = AppearanceIni.ReadInt(text, "TaskbarTransparency", 65, 0, 100);
        value.ExtendBottom = AppearanceIni.ReadInt(text, "ExtendBottom", 0, 0, 1) == 1;
        value.EdgeDepth = AppearanceIni.ReadInt(text, "EdgeDepth", 1, 1, 100);
        value.FolderSizes = AppearanceIni.ReadInt(text, "FolderSizes", 1, 0, 1) == 1;
        return value;
    }

    public void Save(string path)
    {
        string text = "Enabled=" + (Enabled ? 1 : 0) + "\nTransparency=" + Transparency +
            "\nTintGray=" + TintGray + "\nSidebarAcrylic=" + (SidebarAcrylic ? 1 : 0) +
            "\nFileAreaAcrylic=" + (FileAreaAcrylic ? 1 : 0) +
            "\nHeaderStyle=" + (int)HeaderStyle + "\nHeaderTint=" + HeaderTint +
            "\nTaskbarAcrylic=" + (TaskbarAcrylic ? 1 : 0) + "\nTaskbarTransparency=" + TaskbarTransparency +
            "\nExtendBottom=" + (ExtendBottom ? 1 : 0) + "\nEdgeDepth=" + EdgeDepth +
            "\nFolderSizes=" + (FolderSizes ? 1 : 0) + "\n";
        AppearanceIni.WriteAtomic(path, text, Encoding.UTF8);
    }

    internal bool SameValues(ExplorerAppearanceSettings other)
    {
        return other != null && Enabled == other.Enabled && Transparency == other.Transparency &&
            TintGray == other.TintGray && SidebarAcrylic == other.SidebarAcrylic && FileAreaAcrylic == other.FileAreaAcrylic &&
            HeaderStyle == other.HeaderStyle && HeaderTint == other.HeaderTint &&
            TaskbarBackground == other.TaskbarBackground && TaskbarAcrylic == other.TaskbarAcrylic && TaskbarTransparency == other.TaskbarTransparency &&
            ExtendBottom == other.ExtendBottom && EdgeDepth == other.EdgeDepth && FolderSizes == other.FolderSizes;
    }

    internal ExplorerAppearanceSettings Copy() { return (ExplorerAppearanceSettings)MemberwiseClone(); }

    internal string CreateTaskbarConfiguration(string seed)
    {
        string text = AppearanceIni.Set(seed, "Disabled", (TaskbarAcrylic || (TaskbarBackground && TaskbarTransparency < 100)) ? "0" : "1");
        text = AppearanceIni.Set(text, "SettingsChangeTime", ((DateTime.UtcNow.Ticks - new DateTime(1970, 1, 1).Ticks) / TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture));
        text = Regex.Replace(text, @"(?m)^controlStyles\[\d+\]\.[^\r\n]*(?:\r?\n|$)", "");
        double opacity = (100 - Math.Max(0, Math.Min(100, TaskbarTransparency))) / 100.0;
        return text.TrimEnd() + "\ncontrolStyles[0].target=Taskbar.TaskbarFrame > Grid#RootGrid > Taskbar.TaskbarBackground > Grid > Rectangle#BackgroundFill\n" +
            "controlStyles[0].styles[0]=Fill:=<WindhawkBlur BlurAmount=\"" + (TaskbarAcrylic ? "24" : "0") + "\" TintColor=\"{ThemeResource SystemAccentColor}\" TintOpacity=\"" +
            opacity.ToString("0.##", CultureInfo.InvariantCulture) + "\"/>\n";
    }

    internal string CreateRuntimeConfiguration(string seed)
    {
        int transparency = Math.Max(0, Math.Min(90, Transparency));
        int opacity = (int)Math.Round(255 * (100 - transparency) / 100.0, MidpointRounding.AwayFromZero);
        string text = AppearanceIni.Set(seed, "Disabled", Enabled ? "0" : "1");
        text = AppearanceIni.Set(text, "backgroundTranslucentEffect", "acrylicblur");
        text = AppearanceIni.Set(text, "backgroundTranslucentEffectRegion", "");
        text = AppearanceIni.Set(text, "SettingsChangeTime", ((DateTime.UtcNow.Ticks - new DateTime(1970, 1, 1).Ticks) / TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture));
        text = Regex.Replace(text, @"(?m)^controlStyles\[\d+\]\.[^\r\n]*(?:\r?\n|$)", "");
        string brush;
        if (HeaderStyle == ExplorerHeaderStyle.Acrylic)
            brush = "<WindhawkBlur TintColor=\"#00000000\" OpaqueBase=\"True\"/>";
        else
        {
            double tint = HeaderStyle == ExplorerHeaderStyle.Neutral ? 0 : Math.Max(0, Math.Min(100, HeaderTint)) / 100.0;
            brush = "<WindhawkBlur TintColor=\"{ThemeResource SystemAccentColor}\" TintOpacity=\"" +
                tint.ToString("0.##", CultureInfo.InvariantCulture) + "\" OpaqueBase=\"True\"/>";
        }
        string[] targets = {
            "Grid#NavigationBarControlGrid",
            "FileExplorerExtensions.CommandBarControl_Wave1 > Grid, Grid#CommandBarControlRootGrid",
            "CommandBar#FileExplorerCommandBar", "CommandBar#FileExplorerSecondaryCommandBar"
            // Keep caption-hosting tab/root surfaces native: opaque backgrounds
            // there hide minimize, maximize and close, including hover feedback.
        };
        var styles = new StringBuilder();
        for (int i = 0; i < targets.Length; i++)
            styles.Append("controlStyles[").Append(i).Append("].target=").Append(targets[i]).Append('\n')
                .Append("controlStyles[").Append(i).Append("].styles[0]=Background:=").Append(brush).Append('\n');
        text = text.TrimEnd() + "\n" + styles;
        text = AppearanceIni.Set(text, "piaoklxtAcrylicOpacity", opacity.ToString(CultureInfo.InvariantCulture));
        text = AppearanceIni.Set(text, "piaoklxtAcrylicGray", Math.Max(0, Math.Min(200, TintGray)).ToString(CultureInfo.InvariantCulture));
        text = AppearanceIni.Set(text, "piaoklxtSidebarAcrylic", SidebarAcrylic ? "1" : "0");
        return AppearanceIni.Set(text, "piaoklxtFileAreaAcrylic", FileAreaAcrylic ? "1" : "0");
    }
}

internal static class AppearanceIni
{
    internal static int ReadInt(string text, string key, int fallback, int min, int max)
    {
        Match match = Regex.Match(text, @"(?m)^" + Regex.Escape(key) + @"\s*=\s*([^\r\n]*)");
        int value;
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
            ? Math.Max(min, Math.Min(max, value)) : fallback;
    }

    internal static string Set(string text, string key, string value)
    {
        string pattern = @"(?m)^" + Regex.Escape(key) + @"=[^\r\n]*";
        return Regex.IsMatch(text, pattern) ? Regex.Replace(text, pattern, _ => key + "=" + value)
            : text.TrimEnd() + "\n" + key + "=" + value + "\n";
    }

    internal static void WriteAtomic(string path, string text, Encoding encoding)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        string temporary = path + ".pending";
        File.WriteAllText(temporary, text, encoding);
        if (File.Exists(path)) File.Replace(temporary, path, null);
        else File.Move(temporary, path);
    }
}
