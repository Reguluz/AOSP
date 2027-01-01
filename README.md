# AOSP · Alliance of Opensource Sound Plugins

**简体中文** · [English](README.en.md) · [日本語](README.ja.md) · [项目约定与许可声明](AGREEMENT.md#aosp-项目约定与许可声明)

AOSP 是一款轻量级音频插件管理器，支持从 GitHub、GitLab 和 Codeberg 跟踪并安装/更新插件，也可卸载已安装的插件。支持 Windows、Linux 和 macOS 上的 **VST3 / CLAP**，Windows 和 macOS 上的 **AAX**，以及 macOS 上的 **AUv2**。内置简体中文、English、日本語切换与 AOSP 自身版本检测更新。

## 快速开始

- **Windows x64**：从 [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) 下载 `win-x64.zip` 解压到可写目录并运行 `AOSP.exe`（无需 .NET 运行时）。
- **Windows 10 x64 兼容版**：如果标准版在较旧的 Windows 10 上启动时崩溃，请尝试 `win10-x64.zip`。退出 AOSP 后只替换 `AOSP.exe`，保留 `subscriptions.json`。兼容版为 AOSP 关闭了 CET，后续也会更新到兼容版。标准版能正常运行时，请优先使用标准版。
- **macOS（Apple Silicon / Intel）**：从 [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) 下载 `*-macos-arm64.dmg`（Apple Silicon）或 `*-macos-x64.dmg`（Intel）。打开 DMG，将 **AOSP** 拖到 **Applications（应用程序）** 文件夹，推出磁盘映像后，从“应用程序”启动 AOSP。旧版本若仅提供 ZIP，请解压后将 `AOSP.app` 拖入“应用程序”。首次打开时，如果 macOS 因无法验证 AOSP 而拦截启动，请先按下方说明核对下载来源和校验值，再前往“系统设置 → 隐私与安全性”，为 AOSP 手动选择**“仍要打开”**。
- **Linux（x64 / arm64）**：从 [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) 下载 `linux-*.tar.gz`，解压后直接运行 `./AOSP`（也可自行通过 .NET 10 SDK 运行 `dotnet run --project src/Aosp.Desktop`）。

### macOS 首次打开

当前版本使用临时签名，未经 Apple 公证。如果出现“Apple 无法验证 AOSP 是否包含恶意软件”，请先确认 DMG 或 ZIP 来自上方官方发布页，且 SHA-256 与同一版本的 `SHA256SUMS.txt` 一致。

1. 双击“应用程序”里的 `AOSP.app`，看到提示后点“完成”。
2. 打开“系统设置 → 隐私与安全性”，向下滚动到“安全性”，找到 AOSP，点“仍要打开”。
3. 按提示用密码或触控 ID 确认，再点“打开”。

此操作仅对 AOSP 生效。如果系统提示应用已损坏或会损害电脑，请停止操作。参见 [Apple 官方说明](https://support.apple.com/zh-cn/102445)。

## 简单说明

默认的 **可用** 面板显示最新发布中有本机系统和 CPU 架构匹配包的插件，包括需手动安装的插件。**不可用** 列出未匹配到本机包的订阅。**全部插件** 还会显示检查中或检查失败的订阅。

1. 在**设置**中可切换界面语言、勾选插件格式并配置多个安装目录（Windows VST3 默认 `C:\Program Files\Common Files\VST3`）。
2. 点击**添加订阅**粘贴仓库地址（也可点击右下角的**编辑 JSON** 修改 `subscriptions.json` 后按 **F5** 刷新），点击**安装**或**更新**前请先关闭音频宿主，完成后重新扫描插件。
3. 点击 **Win / Mac / Linux** 筛选最新 Release 支持的平台，再点一次取消。平台标记来自附件、下载链接和发布说明。筛选只影响列表，下载始终按本机系统、架构和所选插件格式匹配。
4. **设置**中的自动匹配默认开启。确认安装或更新后才开始下载。需要手动安装的插件包由浏览器下载。发现 AOSP 新版本时，点击版本提示并选择 **更新并重启**，即可校验下载包、覆盖当前版本并保留订阅和设置。缺少匹配包或关闭自动匹配时，可前往发布页自行选择。
5. 可在**设置**中开启登录自启。Windows 会启动到托盘，macOS 会启动到菜单栏，Linux 在登录支持 XDG 自启动的桌面后打开主窗口。点击左上角 **AOSP** 可离线查看项目约定与许可声明。
6. 在**已安装**列表中点击插件的**卸载**按钮，核对将删除的路径后确认。请先关闭使用该插件的音频宿主；卸载会保留订阅及目录中的其他插件，离线或关闭自动匹配时也可使用。**移除订阅**仍只取消订阅，不删除已安装文件。

**从旧版升级**时请先退出 AOSP。Windows 请保留原有的 `subscriptions.json`。首次读取到旧版 Multi-Compressor 或 J-SONIC-Processor-Suite 订阅时，AOSP 会将其替换为 13 个独立仓库，保留其他订阅并跳过已有项目。此后可单独移除任一插件。

订阅两款及以上 J-SONIC 插件时，「全部插件」中会显示一张套件卡片。点击「展开」，勾选需要的插件，再点击「查看所选插件」核对文件和安装路径后安装。未勾选的插件保持不变。搜索结果、「已安装」和「可更新」仍逐项显示。

## 默认插件版权说明

**每个项目均保留原有许可证。** AOSP 仅预置订阅地址，安装时直接从上游发布页下载。

- **[J-SONIC 系列](https://github.com/javelinmaxx/J-SONIC-Processor-Suite/releases/tag/0.8.5)** 由 J-Sonic Team 开发。默认分别订阅 13 款插件，版权归相应权利人所有。0.8.5 提供 Windows x64 和 macOS 通用包。
- **[Iriscope](https://hachysu.github.io/iriscope/)**：© 2026 Hachysu，免费闭源软件，详见[最终用户许可协议](https://github.com/hachysu/iriscope/blob/main/EULA.md)。

## 主界面截图

![AOSP 主界面（简体中文）](docs/aosp-main.png)

## 微信交流群

使用微信扫描下方二维码，加入「AOSP交流」群。

![AOSP 交流微信群二维码](docs/aosp-wechat.png)
