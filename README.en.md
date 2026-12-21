# AOSP · Alliance of Open-source Sound Plugins

[简体中文](README.md) · **English** · [AOSP agreement and license notice](AGREEMENT.md)

AOSP tracks releases from GitHub, GitLab and Codeberg and installs or updates **VST3 and CLAP** on Windows, Linux and macOS, **AAX** on Windows and macOS, and **AUv2** on macOS.

Click **AOSP** at the top left to read the project introduction and agreement offline.

## Change the language

On first launch AOSP remembers your system’s display language. It supports Simplified Chinese and English, and uses English for other languages. Open **偏好设置** (Preferences) on macOS or Linux, or the **设置** (Settings) gear on Windows. Choose **English** under **语言 / Language** and click **保存设置** (Save settings). The interface changes immediately and remembers your choice. Select **简体中文** to switch back.

## Linux and macOS

On the `universal` branch, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run this command from the repository root. Linux requires X11 or XWayland and desktop fonts.

```sh
dotnet run --project src/Aosp.Desktop
```

1. Open **偏好设置** (Preferences). Check the formats you want, enter one absolute path per line or click **添加目录…** (Add folder), then click **保存设置** (Save settings).
2. Paste a repository URL and click **添加订阅** (Subscribe), then **检查更新** (Check for updates).
3. Verify the source and package name. Close your audio host before choosing **安装** (Install) or **更新** (Update). AOSP processes queued jobs one at a time. You can cancel individual jobs.
4. Reopen your host and rescan plugins. Use **移除订阅** (Unsubscribe) to stop tracking a repository.

| Platform | Default VST3 folder | Example module inside a ZIP |
| --- | --- | --- |
| Linux x64 | `~/.vst3` | `Echo.vst3/Contents/x86_64-linux/Echo.so` |
| Linux ARM64 | `~/.vst3` | `Echo.vst3/Contents/aarch64-linux/Echo.so` |
| macOS Intel or Apple silicon | `~/Library/Audio/Plug-Ins/VST3` | `Echo.vst3/Contents/MacOS/Echo` |

AOSP stores subscriptions, settings and installation receipts in the `AOSP` subfolder of .NET’s `LocalApplicationData` directory. Closing the window exits the app once all jobs finish. The system tray and launch-at-login options are exclusive to the Windows WPF app.

Choose a package matching the OS and the architecture of the running app. DMG, PKG and ZIP archives containing symbolic links are unsupported. Some projects publish only Windows builds or omit the platform from filenames. AOSP checks binary headers. This cannot establish signature validity or guarantee compatibility with your host.

### Test and publish

Run both test suites and publish for the current platform. The published app requires the .NET 10 runtime.

```sh
dotnet run --project tests/Aosp.Tests
dotnet run --project tests/Aosp.DesktopTests
dotnet publish src/Aosp.Desktop -c Release --self-contained false -o dist/desktop
```

## Windows x64

1. Install the .NET 10 SDK and run `dotnet run --project src/Aosp` from the root of this branch. The [upstream releases](https://github.com/Reguluz/AOSP/releases/latest) may only support VST3.
2. Open **设置** (Settings), check one or more formats, add the folders for each and click **保存设置** (Save settings). The default VST3 folder is `C:\Program Files\Common Files\VST3`.
3. Close any host using the plugins. Choose **安装** (Install) or **更新** (Update). Jobs run in sequence and can be cancelled individually. Rescan plugins in your host when finished.
4. Click **添加订阅** (Subscribe) and paste a repository URL. Use the trash icon to remove a subscription. You can also edit `subscriptions.json` beside the executable and press **F5** to reload.
5. Closing the window leaves AOSP in the system tray. Right-click its icon and choose **退出 AOSP** (Quit AOSP) to exit.
6. AOSP automatically checks for new AOSP releases and notifies you in the title bar, system tray, and **Settings** (or **About AOSP** on macOS/Linux) with a direct link to the release page.

## Format selection and installation folders

One **Install** or **Update** action covers all enabled formats available in the release. Each checked format installs into **every folder** listed under it. For example, two VST3 paths and one CLAP path create three installations. If a host scans both VST3 folders, it may list duplicates.

Use one absolute path per line. Remove a line to stop using that folder, or uncheck a format to keep its paths for later. Save at least one format. Changing preferences leaves existing files in place. Finish or cancel queued jobs before saving changes.

The app marks formats without a matching release asset. A shared archive downloads once. Each destination commits separately, so a later failure or cancellation leaves completed installations in place. Check the reported path before retrying.

For a mixed ZIP, AOSP extracts only the selected formats. Windows and Linux also accept standalone `.clap` files. Use ZIP bundles for AAX, AUv2 and macOS CLAP. Standalone VST3 files remain supported. AOSP does not convert formats.

CLAP and AU default to the current user’s folder. AAX defaults to the system-wide Pro Tools folder. These are standard locations. Your host must scan the chosen folder.

| Format | Platform | Current user | System-wide |
| --- | --- | --- | --- |
| AAX (`.aaxplugin`) | Windows x64 | — | `C:\Program Files\Common Files\Avid\Audio\Plug-Ins` |
| AAX | macOS | — | `/Library/Application Support/Avid/Audio/Plug-Ins` |
| CLAP (`.clap`) | Windows | `%LOCALAPPDATA%\Programs\Common\CLAP` | `%COMMONPROGRAMFILES%\CLAP` |
| CLAP | macOS | `~/Library/Audio/Plug-Ins/CLAP` | `/Library/Audio/Plug-Ins/CLAP` |
| CLAP | Linux | `~/.clap` | `/usr/lib/clap` |
| AUv2 (`.component`) | macOS | `~/Library/Audio/Plug-Ins/Components` | `/Library/Audio/Plug-Ins/Components` |

AAX requires a valid vendor signature for normal Pro Tools use. Windows may request administrator approval. On macOS the system folder must already be writable. If it is protected, use the vendor installer. AOSP does not sign plugins or change host search paths.

CLAP hosts also search directories listed in `CLAP_PATH`. Separate entries with `;` on Windows and `:` on Linux or macOS. AUv3 extensions ship inside a containing app. Install that app instead of copying files into the AUv2 folder.

Sources include the [CLAP specification](https://github.com/free-audio/clap/blob/main/include/clap/entry.h), [Apple’s Audio Units guide](https://support.apple.com/en-us/102239) and [JUCE’s AAX installation defaults](https://github.com/juce-framework/JUCE/blob/master/extras/Build/CMake/JUCEUtils.cmake).

## Default subscriptions and licensing

**Each project retains its original license.** See the [AOSP agreement and license notice](AGREEMENT.md). AOSP ships repository addresses only. It downloads plugins from the authors’ releases when you install them.

**[J-Sonic Suite (Multi-Compressor)](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#plugin-collection)** is developed by J-Sonic Team. Version 0.8.1 includes Yinyang Compressor, Shun De-Esser, Kuo Stereo, Zao Drive, Ren Transformer, Kuo Velvet, Xuan Phase, Lan Reverb, Nian Saturator and Qin Synth. Copyright belongs to the respective rights holders. The [license section](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#license) covers JUCE and does not specify separate terms for those ten plugins.

**[Iriscope](https://hachysu.github.io/iriscope/)** © 2026 Hachysu. All rights reserved. This closed-source plugin is free for personal and commercial use. Its terms prohibit resale, redistribution, repackaging, reverse engineering and removal or alteration of copyright notices. See the [end-user license agreement](https://github.com/hachysu/iriscope/blob/main/EULA.md).

## Desktop screenshots

The Linux interface below uses fictional subscriptions for illustration.

![Plugin library showing available formats and a release without CLAP](docs/aosp-main-en.png)

![Preferences with two VST3 paths and one CLAP path enabled](docs/aosp-preferences-en.png)
