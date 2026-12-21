# AOSP · Alliance of Opensource Sound Plugins

**简体中文** · [English](README.en.md) · [日本語](README.ja.md) · [项目约定与许可声明](AGREEMENT.md#aosp-项目约定与许可声明)

AOSP 是一款轻量级音频插件管理器，支持从 GitHub、GitLab 和 Codeberg 跟踪并安装/更新插件。支持 Windows、Linux 和 macOS 上的 **VST3 / CLAP**，Windows 和 macOS 上的 **AAX**，以及 macOS 上的 **AUv2**。内置简体中文、English、日本語切换与 AOSP 自身版本检测更新。

## 快速开始

- **Windows x64**：从 [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) 下载 `win-x64.zip` 解压到可写目录并运行 `AOSP.exe`（无需 .NET 运行时）。
- **macOS（Apple Silicon / Intel）**：从 [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) 下载对应架构的 `macos-*.zip`，解压得到 `AOSP.app` 后拖入“应用程序”。首次打开若遇未签名拦截，可执行 `xattr -cr /Applications/AOSP.app`。
- **Linux（x64 / arm64）**：从 [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) 下载 `linux-*.tar.gz`，解压后直接运行 `./AOSP`（也可自行通过 .NET 10 SDK 运行 `dotnet run --project src/Aosp.Desktop`）。

## 简单说明

1. 在**设置 / 偏好设置**中可切换界面语言、勾选插件格式并配置多个安装目录（Windows VST3 默认 `C:\Program Files\Common Files\VST3`）。
2. 点击**添加订阅**粘贴仓库地址（也可编辑同目录的 `subscriptions.json` 后按 **F5** 刷新），点击**安装**或**更新**前请先关闭音频宿主，完成后重新扫描插件。
3. AOSP 会自动检测自身新版本并在标题栏、系统托盘和设置中提示；Windows 下关闭窗口会留在托盘，右键可彻底退出。点击左上角 **AOSP** 可离线查看项目约定与许可声明。

## 默认插件版权说明

**每个项目均保留原有许可证。** AOSP 仅预置订阅地址，安装时直接从上游发布页下载。

- **[J-Sonic Suite（Multi-Compressor）](https://github.com/javelinmaxx/Multi-Compressor/blob/0.8.1/README.md#plugin-collection)**：由 J-Sonic Team 开发，0.8.1 版含 10 款插件，版权归相应权利人所有。
- **[Iriscope](https://hachysu.github.io/iriscope/)**：© 2026 Hachysu，免费闭源软件，详见[最终用户许可协议](https://github.com/hachysu/iriscope/blob/main/EULA.md)。

## 主界面截图

![AOSP 主界面（简体中文）](docs/aosp-main.png)

## 微信交流群

使用微信扫描下方二维码，加入「AOSP交流」群。

![AOSP 交流微信群二维码](docs/aosp-wechat.png)
