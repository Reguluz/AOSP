# AOSP · Alliance of Open-source Sound Plugins

Windows x64 桌面插件管理器，用于订阅公开 Git 仓库、检查版本并安装或更新 VST3 插件。

从 [GitHub Releases](https://github.com/Reguluz/AOSP/releases/latest) 下载 Windows x64 的 ZIP 包，解压到可写目录后运行 `AOSP.exe`。发行版自带 .NET 运行时。移动程序时请同时带走 `subscriptions.json`，以保留自定义订阅。

## 使用

- 选择“添加订阅”并输入公开 Git 仓库地址。支持 GitHub、GitLab.com 和 Codeberg。GitHub 还支持 `作者/仓库名` 和 `git@github.com:作者/仓库名.git`。垃圾桶按钮只移除订阅，保留已经安装的文件。
- 可以在卡片和列表之间切换，按作者或仓库名搜索，或按“已安装”“可更新”筛选。用 **Ctrl+F** 搜索，**F5** 手动检查。
- 打开窗口时立即逐个检查发布版本，窗口可见时每分钟检查一轮。最小化或关闭窗口后驻留系统托盘，每小时检查一轮。同一时间只运行一轮检查。单击托盘图标恢复窗口，右键菜单可检查更新或彻底退出。
- 右上角齿轮可设置安装目录及“开机自启动”。自启动默认关闭。开启后，Windows 用户登录时以 `--background` 参数运行，初始不创建主窗口。若移动程序，请在新位置重新启用此选项。
- 点击“安装”或蓝色“更新”按钮并确认来源、版本和目录。请先关闭正在使用相关插件的宿主程序。更新会替换同名插件，安装后可在宿主中重新扫描。程序只检查和提示更新，不会自动覆盖插件。
- 有下载任务时，仍可以点击其他插件的“安装”或“更新”。确认后按加入顺序逐项执行。每个条目会显示等待位置或当前进度，支持分别“取消”。正在写入插件时，程序会先完成回滚和清理再执行下一个任务。已经提交的安装会保留并记录版本。
- 某项任务失败不会阻塞后续任务。可通过插件条目或底栏“查看任务错误”检查原因。若要更换 AOSP 程序文件，请先在系统托盘右键选择“退出 AOSP”，再更新程序。只关闭主窗口会让进程继续运行。

## 订阅文件

程序始终读写与 `AOSP.exe` 同目录的 `subscriptions.json`。界面中的添加、移除和右下角“编辑 JSON”都使用这份文件。升级 AOSP 时请保留自己的订阅文件，只替换程序。

订阅文件是 UTF-8 字符串数组。保存后按 **F5** 即可重新读取，也会在下次自动检查时生效。格式错误时会保留原文件。空数组 `[]` 代表不订阅任何仓库。

```json
[
  "https://github.com/javelinmaxx/Multi-Compressor",
  "https://github.com/hachysu/iriscope"
]
```

- [Multi-Compressor](https://github.com/javelinmaxx/Multi-Compressor/releases) 的 0.8.1 预发布包是完整的 J-Sonic Suite，包含 10 个 Windows VST3 插件。
- [Iriscope 官网](https://hachysu.github.io/iriscope/) 对应 [hachysu/iriscope](https://github.com/hachysu/iriscope/releases)。作者将该插件标注为[免费闭源软件](https://github.com/hachysu/iriscope#license)。AOSP 只预置订阅地址，用户确认后从上游下载 VST3。

构建、发布或启动时，只有同级文件缺失才会使用[默认订阅](src/Aosp.Core/subscriptions.json)补建。已有文件会保留。旧版用户如需迁移自定义订阅，可将原有订阅文件复制到程序目录。

安装目录和安装记录仍分别保存在 `%LOCALAPPDATA%\AOSP` 下的 `settings.json` 和 `installs.json` 中。自启动项保存在当前用户的 Windows Run 注册表项下。

## 检查和安装范围

默认安装目录为 `C:\Program Files\Common Files\VST3`。也可以选择当前用户可写的目录，并将它加入宿主的扫描路径。更改后会检查新目录，原有文件留在原处。只有写入目标需要管理员权限时才会请求 Windows 授权。若拒绝授权或无法跨账号访问下载文件，请使用当前用户可写的目录。

AOSP 检查公开发布页，优先选取正式版，无正式版时使用预发布版。支持单个 Windows x64 `.vst3` 和包含 VST3 文件或插件目录的 ZIP。对没有兼容附件的发布提供发布页入口。私有仓库、自托管 Git 服务、需要运行安装程序的 EXE / MSI、CLAP 和其他平台的插件不在当前自动安装范围内。GitLab 仅自动选择同站点 HTTPS 附件。

AOSP 先核对安装记录与文件，必要时读取 VST3 模块信息、Windows 文件版本，或用发布包摘要识别单文件插件。手动安装的插件若没有可识别的元数据，可能显示“未知”。手动安装且文件名与仓库名不符、位于其他子目录的插件也可能无法匹配。

下载文件使用 Windows 的“下载”已知文件夹，支持系统重定向。安装时校验可用的长度与 SHA-256 摘要，检查插件二进制架构。下载文件在完成、取消或报错后清理。为支持跨磁盘替换和失败回滚，安装器在目标目录内短暂暂存新旧文件。若回滚本身失败，会保留备份以供恢复。插件由第三方提供，请仅安装可信来源的发布包。

## 从源码构建与验证

使用 Windows x64 和 .NET 10 SDK。在本目录执行以下 PowerShell 命令。

```powershell
dotnet build AOSP.slnx -c Release
dotnet run --project tests/Aosp.Tests -c Release
dotnet run --project tests/Aosp.LayoutTests -c Release
dotnet publish src/Aosp -c Release -r win-x64 --self-contained true -p:PublishProfile=Windows
```

布局测试在内存中加载并排版实际 XAML，无需打开桌面窗口。若需保存测试渲染图，可在布局测试命令末尾追加 `-- .artifacts`。

联网验收可运行 `dotnet run --project tests/Aosp.Tests -c Release -- --live`。该测试在系统“下载”文件夹下建立独立临时目录，将两个默认仓库的发布包加入队列，验证安装、版本识别、覆盖更新和清理。测试不会加载第三方插件，也不改动实际插件目录。
