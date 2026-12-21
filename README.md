# AOSP · Alliance of Open-source Sound Plugins

**简体中文** · [English](README.en.md) · [AOSP 项目约定与许可声明](AGREEMENT.md#aosp-项目约定与许可声明)

AOSP 支持在 Windows、Linux 和 macOS 上安装 VST3 和 CLAP，在 Windows 和 macOS 上安装 AAX，并在 macOS 上安装 AUv2。

点击左上角的 **AOSP** 即可离线查看项目介绍和许可约定。

## 切换语言

AOSP 首次启动时会检测并保存系统显示语言。支持简体中文和英语，其他语言默认使用英语。在 macOS 或 Linux 上打开「偏好设置」，在 Windows 上点击「设置」齿轮。在「语言 / Language」中选择「简体中文」或「English」，然后点击「保存设置」。切换立即生效，重新启动后仍会保留。英文界面中的对应选项为 Preferences（Windows 为 Settings）和 Save settings。

## Linux 和 macOS 桌面版（universal 分支）

安装 .NET 10 SDK，然后在项目根目录运行以下命令。Linux 需要 X11 或 XWayland、字体和常用桌面依赖。

```sh
dotnet run --project src/Aosp.Desktop
```

打开「偏好设置」，勾选所需格式，每行输入一个完整路径或点击「添加目录…」，然后点击「保存设置」。添加 GitHub、GitLab 或 Codeberg 仓库，然后点击「检查更新」。安装前请关闭音频宿主，核对仓库和安装包来源。安装后请重新扫描插件。关闭窗口将退出程序，Windows 托盘和开机启动功能仅在原 WPF 版中提供。

| 系统 | 默认 VST3 目录 | ZIP 内的模块示例 |
| --- | --- | --- |
| Linux x64 | `~/.vst3` | `Echo.vst3/Contents/x86_64-linux/Echo.so` |
| Linux ARM64 | `~/.vst3` | `Echo.vst3/Contents/aarch64-linux/Echo.so` |
| macOS Intel / Apple silicon | `~/Library/Audio/Plug-Ins/VST3` | `Echo.vst3/Contents/MacOS/Echo` |

订阅、设置和安装记录保存在 .NET 的 LocalApplicationData 目录下的 AOSP 子目录。只支持当前系统和进程架构的原生插件。支持 ZIP 和部分独立插件文件，不支持 DMG、PKG 或带符号链接的压缩包。未标明平台的文件可能无法安装。默认订阅不一定发布对应平台的插件。程序检查二进制文件头，不能保证宿主兼容性或签名有效性。

运行测试和发布当前平台版本（发布目标需安装 .NET 10 运行时）：

```sh
dotnet run --project tests/Aosp.Tests
dotnet run --project tests/Aosp.DesktopTests
dotnet publish src/Aosp.Desktop -c Release --self-contained false -o dist/desktop
```

## Windows 操作说明

1. 安装 .NET 10 SDK，在本分支项目根目录运行 `dotnet run --project src/Aosp`。[上游发布版](https://github.com/Reguluz/AOSP/releases/latest) 可能仅支持 VST3。
2. 在右上角的**设置**中勾选一种或多种格式并分别添加安装目录，点击**保存设置**。VST3 默认目录是 `C:\Program Files\Common Files\VST3`。
3. 关闭正在使用插件的宿主软件，点击**安装**或**更新**。多个任务会依次执行，可单独取消。完成后，在宿主软件中重新扫描插件。
4. 点击**添加订阅**并粘贴仓库地址，或点击垃圾桶图标移除订阅。也可以编辑与程序同目录的 `subscriptions.json`，保存后按 **F5** 刷新。
5. 关闭窗口后，AOSP 会留在系统托盘。右键点击托盘图标，选择**退出 AOSP** 即可彻底退出。
6. AOSP 会自动检测自身的新版本，并在标题栏、系统托盘和**设置**（macOS/Linux 为**关于 AOSP**）中提示，点击即可前往发布页下载更新。

## 插件格式与安装目录

点击一次「安装」或「更新」，程序会将当前版本提供的勾选格式安装到各自列出的**所有目录**。例如，两个 VST3 路径和一个 CLAP 路径会产生三份安装。若宿主同时扫描两个 VST3 目录，可能显示重复插件。

每行填写一个完整路径。删除某一行即可停用该目录。取消勾选可停用某种格式并保留路径。请至少勾选一种格式。更改设置不会移动或删除已有文件。保存前请等待安装队列完成或取消任务。

程序会标明缺少对应安装包的格式。同一压缩包只下载一次。各目录独立安装，后续失败或取消不会撤销已完成的安装。重试前请核对出错的路径。

对于包含多种格式的 ZIP，程序只提取选中的格式。Windows 和 Linux 还支持独立的 `.clap` 文件。AAX、AUv2 和 macOS CLAP 请使用包含完整插件包的 ZIP。仍支持独立 VST3 文件。程序不会转换插件格式。

CLAP 和 AU 默认使用当前用户目录，AAX 默认使用系统级 Pro Tools 目录。请确认宿主会扫描所选路径。

| 格式 | 系统 | 当前用户 | 所有用户 |
| --- | --- | --- | --- |
| AAX (`.aaxplugin`) | Windows x64 | — | `C:\Program Files\Common Files\Avid\Audio\Plug-Ins` |
| AAX | macOS | — | `/Library/Application Support/Avid/Audio/Plug-Ins` |
| CLAP (`.clap`) | Windows | `%LOCALAPPDATA%\Programs\Common\CLAP` | `%COMMONPROGRAMFILES%\CLAP` |
| CLAP | macOS | `~/Library/Audio/Plug-Ins/CLAP` | `/Library/Audio/Plug-Ins/CLAP` |
| CLAP | Linux | `~/.clap` | `/usr/lib/clap` |
| AUv2 (`.component`) | macOS | `~/Library/Audio/Plug-Ins/Components` | `/Library/Audio/Plug-Ins/Components` |

Pro Tools 通常需要带有效厂商签名的 AAX 插件。Windows 可能请求管理员授权。macOS 需要目标目录已有写入权限，如受保护请使用厂商安装程序。AOSP 不会为插件签名或修改宿主搜索路径。

CLAP 宿主还会搜索 `CLAP_PATH` 中列出的目录。Windows 使用分号分隔路径，Linux 和 macOS 使用冒号。AUv3 扩展随所属应用一起安装，无需复制到 AUv2 目录。

参考资料包括 [CLAP 规范](https://github.com/free-audio/clap/blob/main/include/clap/entry.h)、[Apple 的 Audio Units 说明](https://support.apple.com/en-us/102239) 和 [JUCE 的 AAX 默认安装目录](https://github.com/juce-framework/JUCE/blob/master/extras/Build/CMake/JUCEUtils.cmake)。

## 默认插件版权说明

**每个项目均保留原有许可证。** 详见 [AOSP 项目约定与许可声明](AGREEMENT.md#aosp-项目约定与许可声明)。AOSP 仅预置订阅地址。安装时，程序从作者的发布页下载插件。

**[J-Sonic Suite（Multi-Compressor）](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#plugin-collection)** 由 J-Sonic Team 开发。0.8.1 版包含 Yinyang Compressor、Shun De-Esser、Kuo Stereo、Zao Drive、Ren Transformer、Kuo Velvet、Xuan Phase、Lan Reverb、Nian Saturator 和 Qin Synth。各插件版权归相应权利人所有。该版本的[许可说明](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#license)针对 JUCE 框架，未单独列明这 10 款插件的授权条款。

**[Iriscope](https://hachysu.github.io/iriscope/)** © 2026 Hachysu，保留所有权利。该插件为免费闭源软件，允许在个人和商业项目中免费使用。禁止转售、再分发、重新打包、逆向工程及移除或篡改版权声明。详见[最终用户许可协议](https://github.com/hachysu/iriscope/blob/main/EULA.md)。

## 桌面版截图

以下 Linux 界面使用虚构的订阅项目进行演示。

![插件列表展示了可用的格式，以及未提供 CLAP 的版本](docs/aosp-main.png)

![偏好设置中勾选了两个 VST3 路径和一个 CLAP 路径](docs/aosp-preferences.png)
