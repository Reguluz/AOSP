# AOSP · Alliance of Opensource Sound Plugins

[简体中文](README.md) · **English** · [日本語](README.ja.md) · [Agreement & License Notice](AGREEMENT.md)

AOSP is a lightweight audio plugin manager that tracks and installs releases from GitHub, GitLab, and Codeberg, and can uninstall installed plugins. It supports **VST3 / CLAP** on Windows, Linux, and macOS, **AAX** on Windows and macOS, and **AUv2** on macOS, with built-in Simplified Chinese, English, and Japanese UI plus automatic self-update checks.

## Quick Start

- **Windows x64**: Download `win-x64.zip` from [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest), extract it to a writable folder, and run `AOSP.exe` (no .NET runtime required).
- **Windows 10 x64 compatibility build**: If the standard build crashes at launch on older Windows 10 systems, try `win10-x64.zip`. Quit AOSP and replace only `AOSP.exe`, keeping `subscriptions.json`. This build opts AOSP out of CET and stays on the compatibility update channel. Prefer the standard build when it works.
- **macOS (Apple Silicon / Intel)**: From [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest), choose `*-macos-arm64.dmg` for Apple Silicon or `*-macos-x64.dmg` for Intel. Open the DMG, drag **AOSP** onto **Applications**, eject the disk image, then launch AOSP from Applications. For older releases with only a ZIP, unzip it and drag `AOSP.app` into Applications. If macOS blocks the first launch because it cannot verify AOSP, check the download source and checksum as described below. Then go to **System Settings → Privacy & Security** and manually select **Open Anyway** for AOSP.
- **Linux (x64 / arm64)**: Download `linux-*.tar.gz` from [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest), extract it, and run `./AOSP` (or build from source with the .NET 10 SDK via `dotnet run --project src/Aosp.Desktop`).

### First launch on macOS

This build is ad-hoc signed and has not been notarized by Apple. If Apple cannot verify AOSP is free of malware, first check that the DMG or ZIP came from the official release above and its SHA-256 matches `SHA256SUMS.txt` for that release.

1. Double-click `AOSP.app` in Applications and click **Done** in the alert.
2. Go to **System Settings → Privacy & Security**, scroll to **Security** and click **Open Anyway** for AOSP.
3. Authenticate with your password or Touch ID if prompted, then click **Open**.

This exception applies only to AOSP. Stop if macOS says the app is damaged or will harm your computer. See [Apple Support](https://support.apple.com/en-us/102445).

## Usage

The default **Available** view shows plugins with a package for your OS and CPU architecture in the latest release, including manual installers. **Unavailable** lists subscriptions with no matching package. **All** also includes pending and failed checks.

1. Open **Settings** to switch UI language, select plugin formats, and configure one or more install folders (Windows default VST3 path: `C:\Program Files\Common Files\VST3`).
2. Click **Subscribe** to add a repository URL (or use **Edit JSON** to edit `subscriptions.json` and press **F5**). Close your audio host before clicking **Install** or **Update**, then rescan plugins afterward.
3. Click **Win / Mac / Linux** to filter by the platforms listed in release assets, download links and notes. Click again to clear. The filter only changes the list. Downloads follow this device’s OS, CPU architecture and selected plugin formats.
4. Automatic package selection is on by default in **Settings**. Downloads start after confirmation. Your browser handles plugins that require manual installation. Click the AOSP update badge and choose **Update and restart** to verify the download and replace the current version while keeping your subscriptions and settings. If matching is off or no compatible file is found, open the release page to choose a file.
5. Enable startup at login in **Settings** to start in the Windows system tray or macOS menu bar. Linux opens the main window on desktops that support XDG autostart. Click **AOSP** at the top left to read the project agreement offline.
6. In **Installed**, click a plugin's **Uninstall** button and review the listed paths before confirming. Close audio hosts using the plugin first. Uninstall keeps the subscription and neighboring plugins, and also works offline or with automatic package selection disabled. **Unsubscribe** only removes the subscription; it does not delete installed files.

**Upgrading from an earlier version?** Quit AOSP first and keep your existing `subscriptions.json` on Windows. AOSP replaces the old Multi-Compressor or J-SONIC-Processor-Suite entry with 13 individual repositories, preserving other subscriptions and skipping duplicates. You can then unsubscribe from each plugin separately.

In **All**, two or more J-SONIC subscriptions share one suite card. Click **Expand**, tick the plugins you want, then choose **Review selected** to check the files and destinations before installing. Unchecked plugins stay unchanged. Search, **Installed** and **Updates** still show individual plugins.

## Default Plugin Credits

**Each project retains its original license.** AOSP ships repository links only and downloads packages directly from upstream releases.

- **[J-SONIC](https://github.com/javelinmaxx/J-SONIC-Processor-Suite/releases/tag/0.8.5)** by J-Sonic Team has 13 individual default subscriptions. Rights belong to their respective holders. Release 0.8.5 includes Windows x64 and universal macOS builds.
- **[Iriscope](https://hachysu.github.io/iriscope/)**: © 2026 Hachysu, proprietary freeware. See the [EULA](https://github.com/hachysu/iriscope/blob/main/EULA.md).

## Main Window

![AOSP main window (English)](docs/aosp-main-en.png)

## Community

[Join the AOSP community on Discord](https://discord.gg/g4kdjsuQAr)
