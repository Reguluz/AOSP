# AOSP · Alliance of Open-source Sound Plugins

[简体中文](README.md) · **English** · [日本語](README.ja.md) · [Agreement & License Notice](AGREEMENT.md)

AOSP is a lightweight audio plugin manager that tracks and installs releases from GitHub, GitLab, and Codeberg. It supports **VST3 / CLAP** on Windows, Linux, and macOS, **AAX** on Windows and macOS, and **AUv2** on macOS, with built-in Simplified Chinese, English, and Japanese UI plus automatic self-update checks.

## Quick Start

- **Windows x64**: Download the latest ZIP from [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest), extract it to a writable folder, and run `AOSP.exe` (no .NET runtime required).
- **macOS / Linux**: Install the .NET 10 SDK and run `dotnet run --project src/Aosp.Desktop`.

## Usage

1. Open **Settings** (or **Preferences**) to switch UI language, select plugin formats, and configure one or more install folders (Windows default VST3 path: `C:\Program Files\Common Files\VST3`).
2. Click **Subscribe** to add a repository URL (or edit `subscriptions.json` and press **F5**). Close your audio host before clicking **Install** or **Update**, then rescan plugins afterward.
3. AOSP automatically checks for new AOSP releases in the title bar, system tray, and Settings. On Windows, closing the window minimizes to the tray (right-click to quit). Click **AOSP** at the top left to read the project agreement offline.

## Default Plugin Credits

**Each project retains its original license.** AOSP ships repository links only and downloads packages directly from upstream releases.

- **[J-Sonic Suite (Multi-Compressor)](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#plugin-collection)**: Developed by J-Sonic Team (10 plugins in v0.8.1); rights belong to their respective holders.
- **[Iriscope](https://hachysu.github.io/iriscope/)**: © 2026 Hachysu, proprietary freeware. See the [EULA](https://github.com/hachysu/iriscope/blob/main/EULA.md).

## Main Window

![AOSP main window (English)](docs/aosp-main-en.png)
