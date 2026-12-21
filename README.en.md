# AOSP · Alliance of Opensource Sound Plugins

[简体中文](README.md) · **English** · [日本語](README.ja.md) · [Agreement & License Notice](AGREEMENT.md)

AOSP is a lightweight audio plugin manager that tracks and installs releases from GitHub, GitLab, and Codeberg. It supports **VST3 / CLAP** on Windows, Linux, and macOS, **AAX** on Windows and macOS, and **AUv2** on macOS, with built-in Simplified Chinese, English, and Japanese UI plus automatic self-update checks.

## Quick Start

- **Windows x64**: Download `win-x64.zip` from [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest), extract it to a writable folder, and run `AOSP.exe` (no .NET runtime required).
- **macOS (Apple Silicon / Intel)**: Download the matching `macos-*.zip` from [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) and move `AOSP.app` to `/Applications`. If macOS blocks the first launch because it cannot verify AOSP, check the download source and checksum as described below. Then go to **System Settings → Privacy & Security** and manually select **Open Anyway** for AOSP.
- **Linux (x64 / arm64)**: Download `linux-*.tar.gz` from [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest), extract it, and run `./AOSP` (or build from source with the .NET 10 SDK via `dotnet run --project src/Aosp.Desktop`).

### First launch on macOS

This build is ad-hoc signed and has not been notarized by Apple. If Apple cannot verify AOSP is free of malware, first check that the ZIP came from the official release above and its SHA-256 matches `SHA256SUMS.txt` for that release.

1. Double-click `AOSP.app` in Applications and click **Done** in the alert.
2. Go to **System Settings → Privacy & Security**, scroll to **Security** and click **Open Anyway** for AOSP.
3. Authenticate with your password or Touch ID if prompted, then click **Open**.

This exception applies only to AOSP. Stop if macOS says the app is damaged or will harm your computer. See [Apple Support](https://support.apple.com/en-us/102445).

## Usage

1. Open **Settings** to switch UI language, select plugin formats, and configure one or more install folders (Windows default VST3 path: `C:\Program Files\Common Files\VST3`).
2. Click **Subscribe** to add a repository URL (or use **Edit JSON** to edit `subscriptions.json` and press **F5**). Close your audio host before clicking **Install** or **Update**, then rescan plugins afterward.
3. AOSP automatically checks for new AOSP releases in the title bar, system tray, and Settings. Closing the window keeps AOSP in the Windows system tray or macOS menu bar. Quit from that menu or Settings. Click **AOSP** at the top left to read the project agreement offline.

## Default Plugin Credits

**Each project retains its original license.** AOSP ships repository links only and downloads packages directly from upstream releases.

- **[J-Sonic Suite (Multi-Compressor)](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#plugin-collection)**: Developed by J-Sonic Team (10 plugins in v0.8.1); rights belong to their respective holders.
- **[Iriscope](https://hachysu.github.io/iriscope/)**: © 2026 Hachysu, proprietary freeware. See the [EULA](https://github.com/hachysu/iriscope/blob/main/EULA.md).

## Main Window

![AOSP main window (English)](docs/aosp-main-en.png)

## Community

[Join the AOSP community on Discord](https://discord.gg/g4kdjsuQAr)
