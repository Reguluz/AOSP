# AOSP · Alliance of Open-source Sound Plugins

**简体中文** · [English](README.en.md)

## Linux 和 macOS 桌面版（universal 分支）

安装 .NET 10 SDK，然后在项目根目录运行以下命令。Linux 需要 X11 或 XWayland、字体和常用桌面依赖。

```sh
dotnet run --project src/Aosp.Desktop
```

在顶部设置安装目录，添加 GitHub、GitLab 或 Codeberg 仓库，然后点击「检查更新」。安装前请关闭音频宿主，核对仓库和安装包来源。安装后请重新扫描插件。关闭窗口将退出程序，Windows 托盘和开机启动功能仅在原 WPF 版中提供。

| 系统 | 默认 VST3 目录 | ZIP 内的模块示例 |
| --- | --- | --- |
| Linux x64 | `~/.vst3` | `Echo.vst3/Contents/x86_64-linux/Echo.so` |
| Linux ARM64 | `~/.vst3` | `Echo.vst3/Contents/aarch64-linux/Echo.so` |
| macOS Intel / Apple silicon | `~/Library/Audio/Plug-Ins/VST3` | `Echo.vst3/Contents/MacOS/Echo` |

订阅、设置和安装记录保存在 .NET 的 LocalApplicationData 目录下的 AOSP 子目录。只支持当前系统和进程架构的原生插件。支持 ZIP 和独立 VST3 文件，不支持 DMG、PKG 或带符号链接的压缩包。未标明平台的文件可能无法安装。默认订阅不一定发布对应平台的插件。程序检查二进制文件头，不能保证宿主兼容性或签名有效性。

运行测试和发布当前平台版本（发布目标需安装 .NET 10 运行时）：

```sh
dotnet run --project tests/Aosp.Tests
dotnet run --project tests/Aosp.DesktopTests
dotnet publish src/Aosp.Desktop -c Release --self-contained false -o dist/desktop
```

## Windows 操作说明

1. 从 [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) 下载 Windows x64 版 ZIP，解压到可写目录，运行 `AOSP.exe`。
2. 在右上角的**设置**中选择 VST3 安装目录，默认是 `C:\Program Files\Common Files\VST3`。
3. 关闭正在使用插件的宿主软件，点击**安装**或**更新**。多个任务会依次执行，可单独取消。完成后，在宿主软件中重新扫描插件。
4. 点击**添加订阅**并粘贴仓库地址，或点击垃圾桶图标移除订阅。也可以编辑与程序同目录的 `subscriptions.json`，保存后按 **F5** 刷新。
5. 关闭窗口后，AOSP 会留在系统托盘。右键点击托盘图标，选择**退出 AOSP** 即可彻底退出。

## 其他插件格式的常用目录

**AOSP 目前仅安装 VST3。** 下表用于查找通过其他工具安装的插件。修改 VST3 目录不会转换插件格式。请使用发布者提供的安装程序安装以下格式。

| 格式 | 系统 | 当前用户 | 所有用户 |
| --- | --- | --- | --- |
| AAX (`.aaxplugin`) | Windows x64 | — | `C:\Program Files\Common Files\Avid\Audio\Plug-Ins` |
| AAX | macOS | — | `/Library/Application Support/Avid/Audio/Plug-Ins` |
| CLAP (`.clap`) | Windows | `%LOCALAPPDATA%\Programs\Common\CLAP` | `%COMMONPROGRAMFILES%\CLAP` |
| CLAP | macOS | `~/Library/Audio/Plug-Ins/CLAP` | `/Library/Audio/Plug-Ins/CLAP` |
| CLAP | Linux | `~/.clap` | `/usr/lib/clap` |
| AUv2 (`.component`) | macOS | `~/Library/Audio/Plug-Ins/Components` | `/Library/Audio/Plug-Ins/Components` |

CLAP 宿主还会搜索 `CLAP_PATH` 中列出的目录。Windows 使用分号分隔路径，Linux 和 macOS 使用冒号。AUv3 扩展随所属应用一起安装，无需复制到 AUv2 目录。

参考资料包括 [CLAP 规范](https://github.com/free-audio/clap/blob/main/include/clap/entry.h)、[Apple 的 Audio Units 说明](https://support.apple.com/en-us/102239) 和 [JUCE 的 AAX 默认安装目录](https://github.com/juce-framework/JUCE/blob/master/extras/Build/CMake/JUCEUtils.cmake)。

## 默认插件版权说明

AOSP 仅预置订阅地址。安装时，程序从作者的发布页下载插件。

**[J-Sonic Suite（Multi-Compressor）](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#plugin-collection)** 由 J-Sonic Team 开发。0.8.1 版包含 Yinyang Compressor、Shun De-Esser、Kuo Stereo、Zao Drive、Ren Transformer、Kuo Velvet、Xuan Phase、Lan Reverb、Nian Saturator 和 Qin Synth。各插件版权归相应权利人所有。该版本的[许可说明](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#license)针对 JUCE 框架，未单独列明这 10 款插件的授权条款。

**[Iriscope](https://hachysu.github.io/iriscope/)** © 2026 Hachysu，保留所有权利。该插件为免费闭源软件，允许在个人和商业项目中免费使用。禁止转售、再分发、重新打包、逆向工程及移除或篡改版权声明。详见[最终用户许可协议](https://github.com/hachysu/iriscope/blob/main/EULA.md)。

## 主界面截图

![AOSP 主界面，显示 Multi-Compressor 和 Iriscope 的本地版本、最新版本及安装状态](docs/aosp-main.png)
