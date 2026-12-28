# AOSP Bugreport（Windows）

## 在故障机采集

旧版也可用。推荐直接双击 collect-win-crash.cmd，单独一个文件即可。采集完成后自动打开临时目录，复制 events.log。若需跟踪启动，将该文件放到 AOSP.exe 旁，退出托盘后在该目录的终端运行 `.\collect-win-crash.cmd trace`。此工具使用 Windows PowerShell 内置命令，不加载 ps1 文件，也不修改系统执行策略。若单位禁用了 PowerShell，请使用下方事件查看器步骤。

也可以使用 PowerShell 脚本。把 collect-win-crash.ps1 和已解压的 AOSP.exe 放在一起，在该文件夹打开 PowerShell，执行以下命令。

```powershell
.\collect-win-crash.ps1
```

脚本只读取近 14 天的 Application 事件，最多保留最近 40 条与 AOSP.exe 有关的记录。桌面 AOSP-Bugreport-* 目录中的 events.log 包含系统版本、故障模块、异常代码及可用的 .NET 异常栈。若脚本受限，运行 eventvwr.msc，进入「Windows 日志 → 应用程序」，按时间查找 .NET Runtime 1023、1026、Application Error 1000 和 Windows Error Reporting 1001，复制「常规」内容。

如果双击没有窗口、没有应用日志，先从托盘退出 AOSP，再对可信的 EXE 执行以下命令。

```powershell
.\collect-win-crash.ps1 -TraceExe .\AOSP.exe
```

复现一次。如未崩溃，从托盘退出。脚本等待进程结束后收集事件，host.log 记录 .NET 10 宿主启动过程。若系统加载器先失败，文件可能只有标题。脚本不上传文件。分享前检查并遮盖用户名、路径、URL 等隐私内容，同时说明版本、时间、触发操作和复现频率。

## 判断方向

- 1026 中优先查看最内层异常和第一个 Aosp 方法。1000 中只有 KERNELBASE.dll 不足以判断根因。
- 宿主日志显示提取失败时，检查临时目录权限、空间及安全软件的拦截记录。可以在新 PowerShell 窗口设置 `$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = "$env:LOCALAPPDATA\AOSP\BundleTest"` 后重试跟踪命令。关闭该窗口即可恢复。不要删除共享缓存。
- 若事件指向显卡驱动或 wpfgfx，记录显卡型号、驱动版本和是否通过远程桌面启动。原生崩溃、强制结束和宿主启动失败可能绕过托管异常处理。

## 上报和构建

新 Windows 客户端在 %LOCALAPPDATA%\AOSP\CrashReports 保留完整 .log。飞书仅发送同一编号的 .pending 摘要，包含 UTC 时间、程序及系统版本、运行时、架构、阶段、异常类型、HRESULT 和方法名。每份均以 AOSP Bugreport 开头。失败后下次普通启动最多补发 5 份，按编号排查重复。启动时分别保留最新 20 份日志和摘要。启动前设置 AOSP_DISABLE_CRASH_UPLOAD=1 可关闭上传及新摘要生成，已有待发记录保留。

本地构建从仓库根目录 .artifacts/feishu-webhook.txt 读入单行机器人 URL。GitHub Actions 使用仓库 Actions secret AOSP_FEISHU_WEBHOOK，缺失时只记录到本地。不要提交地址。直接上报意味着地址可以从客户端提取，公开分发建议改用服务端中转并配置限流。机器人关键词配置为 AOSP Bugreport，当前未实现签名校验。
