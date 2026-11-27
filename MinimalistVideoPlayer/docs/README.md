# Minimalist Video Player

Open. Play. Enjoy. A clean, lightweight Windows video player (WPF, .NET 8, LibVLCSharp). No account, no ads, no telemetry, no network access.

## Build the installer (Windows 10/11, internet needed once)
Double-click `Build-Installer.bat`. It installs the .NET 8 SDK and Inno Setup through `winget` if missing, builds a self-contained release and writes `installer-output\MinimalistVideoPlayer-Setup.exe`.
Alternative: push this folder to GitHub; `.github/workflows/build.yml` builds the installer and offers it as a download.

## Technical decisions
| Area | Decision |
|---|---|
| Runtime | .NET 8 (LTS), `net8.0-windows`, WPF, self-contained win-x64 publish (users install nothing else) |
| Engine | LibVLCSharp.WPF 3.x (floating to newest stable 3.x) + VideoLAN.LibVLC.Windows 3.0.x (native libs in `libvlc\`). LibVLCSharp 4.x is still pre-release, so 3.x is used |
| Video surface | `VideoView` (HWND) with controls drawn in its overlay window; custom chrome uses `WindowChrome` (not `AllowsTransparency`) because the video surface does not work with transparent main windows |
| Architecture | MVVM-lite: `PlayerService` (engine, no UI types) → `PlayerViewModel` → XAML. No extra frameworks |
| Settings / logs | `%LOCALAPPDATA%\MinimalistVideoPlayer\settings.json` and `log.txt` (no file names or paths are logged) |
| Installer | Inno Setup; per-user install by default, optional desktop shortcut and "Open with" entries (both unchecked) |

## Licensing
LibVLC and LibVLCSharp are LGPL-2.1+. They ship as separate DLLs that can be replaced, and the About text credits VideoLAN. Distributing the installer means you must keep the license notices and not claim the engine as your own. Codec patents are not covered by this software license; check the rules for your country if you distribute widely.

## Network behaviour
The app makes no network requests of its own: no update check, no analytics. LibVLC's metadata network access is switched off (`--no-metadata-network-access`). Playing a network URL is not a feature.

## Status against the specification
Implemented in code: open (dialog, drag-and-drop, command line), play/pause/stop, seek (10 s / 30 s / start / end), clickable and draggable timeline with hover time, volume 0–100 with indicator and mute, speed list 0.25–2.0×, fullscreen (F, Esc, double-click), aspect ratio cycle, rotation (re-opens at the same position), loop, A-B repeat, next-frame, screenshot (PNG/JPEG, asks where to save, never silently overwrites), audio track + delay, subtitle tracks + external file + delay + size (size applies on next start), auto-detected subtitles (LibVLC), video information panel, dark / light / follow-Windows theme, hardware acceleration switch with software fallback, auto-hiding controls and cursor, toast and volume HUD, reduced-motion support, shortcut table in one place, friendly error messages, local log.

Not implemented (deliberately or not yet): language switching (English only), subtitle font/colour/position/encoding choices, stereo/mono selection, timeline thumbnails, user-editable shortcuts (the table is ready for it), portable build, code signing, resume-playback.

## Verification honesty
Built and checked in a Linux sandbox without access to NuGet or Windows:
* `PlayerService` and the view-model were compiled against the real LibVLCSharp 3.10.2 source: OK.
* Pure logic (time format, speed steps, settings repair) was run: OK. The xunit project in `tests\` has NOT been run.
* The WPF windows, XAML, installer script and batch file have NOT been compiled or run. Expect to fix small issues on the first Windows build.
* Nothing involving real video playback, hardware decoding, fullscreen, high-DPI or performance has been tested. Use `docs/TEST-PLAN.md`.
