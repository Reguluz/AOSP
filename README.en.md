# AOSP · Alliance of Open-source Sound Plugins

[简体中文](README.md) · **English**

AOSP tracks releases from GitHub, GitLab and Codeberg and installs or updates **VST3** plugins. The interface is in Chinese. The instructions below include the labels you’ll see in the app.

## Linux and macOS

On the `universal` branch, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run this command from the repository root. Linux requires X11 or XWayland and desktop fonts.

```sh
dotnet run --project src/Aosp.Desktop
```

1. Check the installation folder at the top. If you change it, click **保存目录** (Save folder).
2. Paste a repository URL and click **添加订阅** (Add subscription), then **检查更新** (Check for updates).
3. Verify the source and package name. Close your audio host before choosing **安装** (Install) or **更新** (Update). AOSP processes queued jobs one at a time. You can cancel individual jobs.
4. Reopen your host and rescan plugins. Use **移除订阅** (Remove subscription) to stop tracking a repository.

| Platform | Default VST3 folder | Example module inside a ZIP |
| --- | --- | --- |
| Linux x64 | `~/.vst3` | `Echo.vst3/Contents/x86_64-linux/Echo.so` |
| Linux ARM64 | `~/.vst3` | `Echo.vst3/Contents/aarch64-linux/Echo.so` |
| macOS Intel or Apple silicon | `~/Library/Audio/Plug-Ins/VST3` | `Echo.vst3/Contents/MacOS/Echo` |

AOSP stores subscriptions, settings and installation receipts in the `AOSP` subfolder of .NET’s `LocalApplicationData` directory. Closing the window exits the app once all jobs finish. The system tray and launch-at-login options are exclusive to the Windows WPF app.

Choose a standalone VST3 file or ZIP matching the OS and the architecture of the running app. DMG, PKG and ZIP archives containing symbolic links are unsupported. Some projects publish only Windows builds or omit the platform from filenames. AOSP checks binary headers. This cannot establish signature validity or guarantee compatibility with your host.

### Test and publish

Run both test suites and publish for the current platform. The published app requires the .NET 10 runtime.

```sh
dotnet run --project tests/Aosp.Tests
dotnet run --project tests/Aosp.DesktopTests
dotnet publish src/Aosp.Desktop -c Release --self-contained false -o dist/desktop
```

## Windows x64

1. Download the Windows x64 ZIP from [upstream releases](https://github.com/Reguluz/AOSP/releases/latest), extract it to a writable folder and run `AOSP.exe`.
2. Open **设置** (Settings) in the upper right. The default VST3 folder is `C:\Program Files\Common Files\VST3`.
3. Close any host using the plugins. Choose **安装** (Install) or **更新** (Update). Jobs run in sequence and can be cancelled individually. Rescan plugins in your host when finished.
4. Click **添加订阅** (Add subscription) and paste a repository URL. Use the trash icon to remove a subscription. You can also edit `subscriptions.json` beside the executable and press **F5** to reload.
5. Closing the window leaves AOSP in the system tray. Right-click its icon and choose **退出 AOSP** (Quit AOSP) to exit.

## Other plugin folders

**AOSP installs VST3 only.** These folders help you locate plugins installed by other tools. Changing the VST3 destination does not convert plugins or enable another format. Use the publisher’s installer for these formats.

| Format | Platform | Current user | System-wide |
| --- | --- | --- | --- |
| AAX (`.aaxplugin`) | Windows x64 | — | `C:\Program Files\Common Files\Avid\Audio\Plug-Ins` |
| AAX | macOS | — | `/Library/Application Support/Avid/Audio/Plug-Ins` |
| CLAP (`.clap`) | Windows | `%LOCALAPPDATA%\Programs\Common\CLAP` | `%COMMONPROGRAMFILES%\CLAP` |
| CLAP | macOS | `~/Library/Audio/Plug-Ins/CLAP` | `/Library/Audio/Plug-Ins/CLAP` |
| CLAP | Linux | `~/.clap` | `/usr/lib/clap` |
| AUv2 (`.component`) | macOS | `~/Library/Audio/Plug-Ins/Components` | `/Library/Audio/Plug-Ins/Components` |

CLAP hosts also search directories listed in `CLAP_PATH`. Separate entries with `;` on Windows and `:` on Linux or macOS. AUv3 extensions ship inside a containing app. Install that app instead of copying files into the AUv2 folder.

Sources include the [CLAP specification](https://github.com/free-audio/clap/blob/main/include/clap/entry.h), [Apple’s Audio Units guide](https://support.apple.com/en-us/102239) and [JUCE’s AAX installation defaults](https://github.com/juce-framework/JUCE/blob/master/extras/Build/CMake/JUCEUtils.cmake).

## Default subscriptions and licensing

AOSP ships repository addresses only. It downloads plugins from the authors’ releases when you install them.

**[J-Sonic Suite (Multi-Compressor)](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#plugin-collection)** is developed by J-Sonic Team. Version 0.8.1 includes Yinyang Compressor, Shun De-Esser, Kuo Stereo, Zao Drive, Ren Transformer, Kuo Velvet, Xuan Phase, Lan Reverb, Nian Saturator and Qin Synth. Copyright belongs to the respective rights holders. The [license section](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#license) covers JUCE and does not specify separate terms for those ten plugins.

**[Iriscope](https://hachysu.github.io/iriscope/)** © 2026 Hachysu. All rights reserved. This closed-source plugin is free for personal and commercial use. Its terms prohibit resale, redistribution, repackaging, reverse engineering and removal or alteration of copyright notices. See the [end-user license agreement](https://github.com/hachysu/iriscope/blob/main/EULA.md).

## Windows interface

![AOSP showing installed and latest versions and installation status for Multi-Compressor and Iriscope](docs/aosp-main.png)
