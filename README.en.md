# Piaoklxt-MusicWallpaper

**v1.5.0** turns the live lyrics view of QQ Music or NetEase Cloud Music into an interactive Windows wallpaper. Playback shortcuts follow the selected player.

[简体中文](README.md)

[![Build portable release](https://github.com/piaoklxt-boop/Piaoklxt-MusicWallpaper/actions/workflows/build.yml/badge.svg)](https://github.com/piaoklxt-boop/Piaoklxt-MusicWallpaper/actions/workflows/build.yml)

## Changes since v1.4.0

- Choose QQ Music or NetEase Cloud Music from the tray or player tab. The choice persists. Use desktop playback, seeking, volume, playback order, lyric scrolling and queue selection. See the [NetEase guide in Chinese](docs/netease-support.md).
- Customize five global playback shortcuts for the selected player. Automatic bindings try Shift if a shortcut is taken.
- Choose the color source independently of the wallpaper. Solid colors and gradients use the QQ Music lyric highlight or NetEase album artwork. Player tint defaults to the lyrics view.
- Explorer and taskbar backgrounds retain native text and icons. Extend the music background under a transparent taskbar. Office and ordinary apps use native captions and borders only.
- Track changes avoid global theme reloads and leave Windows menu colors alone. Some apps may pick up the accent on their next refresh.
- Improve multi-file desktop drags, Explorer acrylic during movement, first-frame recovery and NetEase wallpaper stability during incomplete lyric scans.

A QQMusic.dll crash occurred after a lyric-translation click. Its cause is unconfirmed and this release does not claim to fix it. Player, Office and Windows compatibility still requires live validation.

See [CHANGELOG.md](CHANGELOG.md) for details and compatibility limits.

## Download and run

1. Download `Piaoklxt-MusicWallpaper-v1.5.0-win-x64.zip` from [Releases](https://github.com/piaoklxt-boop/Piaoklxt-MusicWallpaper/releases).
2. Extract the complete ZIP to any writable folder.
3. Run `Piaoklxt-MusicWallpaper.exe`.

No compiler, SDK, runtime setup, or manual configuration is required. Install the Windows client of your chosen player separately. If NetEase lyrics controls are unavailable, exit NetEase and restart it in accessibility mode from the tray. QQ Music can be detected and launched automatically. Use the tray menu to re-detect or select `QQMusic.exe` manually if automatic detection fails.

## Controls

- The player tab shows the active global bindings and lets you customize each one. Automatic bindings try Ctrl+Alt with Space (play/pause), A/D (previous/next) and W/S (volume by five percentage points), adding Shift for occupied combinations. Conflicting custom assignments leave the previous bindings active.
- `Ctrl+Alt+U`: show or hide the desktop wallpaper.
- The first tray action pauses the wallpaper and restores the selected player, or enables the wallpaper again. These share one state-aware entry.
- Double-click the tray icon or choose Control panel to configure theme sync, Explorer acrylic transparency and brightness, independent file-area/navigation acrylic, and header appearance. Apply saves preferences across restarts and runtime updates.
- The lower tray group contains update checks, diagnostic export, author information, and exit. The manual interaction-recovery menu entry has been removed.
- The desktop volume and playback-order controls use stable wallpaper pop-ups while applying changes to QQ Music in the background.
- Click or drag the desktop progress bar to seek, with a live preview while dragging and one seek on release; exposed lyric timestamps also seek directly. Play, previous, and next prefer QQ Music's media-session commands, retaining semantic-control compatibility only when the direct command is unsupported.
- Clicking comments opens the separate native comment window through the exposed bounds in the background; the QQ Music main player is never moved in front of the desktop.
- Startup with Windows is enabled on first run and can be disabled from the tray menu.

Settings and logs are stored in `%LOCALAPPDATA%\Piaoklxt-MusicWallpaper`, so the extracted program folder stays portable and read-only friendly. Existing settings from the former `QQMusicWallpaper` folder are imported automatically on first run.

## Compatibility

- Windows 11 x64: supported.
- Windows 10 version 1903 or later: experimental.
- Install QQ Music or NetEase Cloud Music for Windows.

With QQ Music selected, the main QQ Music window is mirrored. Dragging the bottom progress bar keeps the real Windows cursor moving and submits one mapped seek to QQ Music on release; exposed lyric timestamps seek playback directly, and lyric scrolling continues to work. Because QQ Music renders comments as a separate native top-level window, the comment action opens and restores only that window, and a blank desktop click dismisses it while the main player stays behind the desktop.

On Windows 11, the portable package includes an optional minimal Explorer styling runtime. It colors the File Explorer top area with the synchronized accent color and does not require a separate Windhawk installation. If an existing Windhawk instance is already running, the bundled runtime stays inactive to avoid conflicts.

When desktop rendering starts, the app saves the current Windows color settings. Turning the wallpaper off or exiting the app restores those settings; turning it on again starts a fresh color session.

## Privacy and updates

The app contains no telemetry. Update checks make a standard HTTPS request to this repository's GitHub Releases API. You can also check manually from the tray menu.

## Build from source

Requirements: Visual Studio 2022 Build Tools with Desktop development with C++, a .NET SDK capable of building `net40`, and NuGet CLI. Run `scripts\build-release.ps1`; the portable folder and ZIP are written to `artifacts`.

## License and trademarks

The Piaoklxt-MusicWallpaper application is released under the [MIT License](LICENSE). The portable archive also contains a separate GPLv3 Explorer styling runtime; its source and license are shipped beside its binaries. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

This is an independent community project. It is not affiliated with or endorsed by Tencent. QQ Music and related names and marks belong to their respective owners. The project does not distribute QQ Music or Tencent assets.

## Author

Piaoklxt — <piaoklxt@gmail.com>
