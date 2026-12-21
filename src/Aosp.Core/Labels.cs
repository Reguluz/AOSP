namespace Aosp.Core;

/// <summary>Shared user-facing strings for the desktop clients and installer.</summary>
public static class Labels
{
    public const string Chinese = "zh-CN";
    public const string English = "en";
    public static string Language { get; private set; } = Chinese;
    public static void Use(string language) => Language = language == Chinese ? Chinese : English;

    public static string SystemLanguage()
    {
        var culture = System.Globalization.CultureInfo.CurrentUICulture;
        // Respect an explicit script before considering regional defaults.
        for (; culture.Name.Length > 0; culture = culture.Parent)
        {
            switch (culture.Name.ToLowerInvariant())
            {
                case "zh-hans": case "zh-cn": case "zh-sg": case "zh": return Chinese;
                case "zh-hant": case "zh-tw": case "zh-hk": case "zh-mo": return English;
            }
        }
        return English;
    }

    public static string About => En ? "About AOSP" : "关于 AOSP";
    public static string Introduction => En
        ? "Alliance of Open-source Sound Plugins helps you follow independent audio projects and install updates in the formats and folders your audio host uses."
        : "AOSP（Alliance of Open-source Sound Plugins）帮助你关注独立音频插件项目，并按宿主所需的格式和目录安装及更新插件。";
    public static IReadOnlyList<string> Languages { get; } = ["简体中文", "English"];
    private static bool En => Language == English;

    public static string StartupFailed => En ? "AOSP could not start" : "AOSP 启动失败";
    public static string Open => En ? "Open AOSP" : "打开 AOSP";
    public static string Check => En ? "Check for updates" : "检查更新";
    public static string Quit => En ? "Quit AOSP" : "退出 AOSP";
    public static string Tray => En ? "AOSP · Audio plugins" : "AOSP · 音频插件";
    public static string TrayUpdates(int count) => En ? $"AOSP · Updates available ({count})" : $"AOSP · {count} 个插件可更新";
    public static string UpdatesAvailable => En ? "Updates available for AOSP plugins" : "AOSP 有可用更新";
    public static string Cleanup => En ? "AOSP · Cleaning up…" : "AOSP · 正在清理安装文件…";
    public static string Remove => En ? "Unsubscribe" : "移除订阅";
    public static string Cancel => En ? "Cancel" : "取消";
    public static string CancelHint => En ? "Cancel this job and continue with the queue" : "取消此任务，继续处理队列中的其他插件";
    public static string Prerelease => En ? "Preview" : "预发布";
    public static string Local => En ? "Installed" : "本地版本";
    public static string Latest => En ? "Latest" : "最新版本";
    public static string Size => En ? "Download" : "下载大小";
    public static string Settings => En ? "Settings" : "设置";
    public static string Minimize => En ? "Minimize to tray" : "最小化到托盘";
    public static string Maximize => En ? "Maximize" : "最大化";
    public static string Close => En ? "Close to tray" : "关闭到托盘";
    public static string All => En ? "All" : "全部插件";
    public static string Installed => En ? "Installed" : "已安装";
    public static string Updates => En ? "Updates" : "可更新";
    public static string Refresh => En ? "Check for updates (F5)" : "检查更新  (F5)";
    public static string Search => En ? "Plugin or author" : "搜索插件或作者";
    public static string Clear => En ? "Clear search" : "清除搜索";
    public static string Cards => En ? "Cards" : "卡片视图";
    public static string Rows => En ? "List" : "列表视图";
    public static string Subscribe => En ? "Subscribe" : "添加订阅";
    public static string ChangePaths => En ? "Edit folders" : "更改路径";
    public static string VstFolder => En ? "VST3 folder" : "VST3 安装目录";
    public static string EditHint => En ? "Edit subscriptions in Notepad" : "在记事本中编辑订阅文件";
    public static string EditJson => En ? "Edit JSON" : "编辑 JSON";
    public static string Repository => En ? "Repository URL" : "Git 仓库地址";
    public static string SupportedHosts => En ? "Public GitHub, GitLab.com and Codeberg repositories are supported." : "支持 GitHub、GitLab.com 和 Codeberg 公开仓库。";
    public static string Example => En ? "Example: https://github.com/hachysu/iriscope or hachysu/iriscope" : "例如 https://github.com/hachysu/iriscope 或 hachysu/iriscope";
    public static string FolderHint => En ? "Select formats and enter one absolute path per line. Each selected format installs to every listed folder." : "勾选要安装的格式，每行输入一个完整目录。安装时会写入所有勾选的路径。";
    public static string Login => En ? "Start in the system tray at sign-in" : "开机自启动并在系统托盘运行";
    public static string Interval => En ? "Checks on opening, every minute when visible and hourly in the tray." : "打开窗口时立即检查，前台每分钟、托盘每小时检查一次。";
    public static string AllCount(int count) => En ? $"All   {count}" : $"全部插件   {count}";
    public static string InstalledCount(int count) => En ? $"Installed   {count}" : $"已安装   {count}";
    public static string UpdateCount(int count) => En ? $"Updates   {count}" : $"可更新   {count}";
    public static string FolderCount(int count) => En ? $"{count} folders" : $"共 {count} 个安装目录";
    public static string Errors(int count) => En ? $"Errors ({count})" : $"查看任务错误 ({count})";
    public static string CheckingUpdates => En ? "Checking for updates…" : "正在检查更新…";
    public static string Preparing => En ? "Preparing to check…" : "准备检查更新…";
    public static string LastCheck(DateTime? time) => En ? $"Last checked  {time:HH:mm:ss}     ·     " : $"上次检查  {time:HH:mm:ss}     ·     ";
    public static string FailedCount(int count) => En ? $"Failed checks: {count}" : $"{count} 个仓库检查失败";
    public static string AvailableCount(int count) => En ? $"Available updates: {count}" : $"{count} 个插件可更新";
    public static string AutoCheck => En ? "Checking every minute" : "每分钟自动检查";
    public static string WaitingCount(int count) => En ? $"  ·  Queued: {count}" : $"  ·  {count} 项等待中";
    public static string BadConfig => En ? "Cannot read settings. Check the JSON format." : "无法读取配置文件，请检查 JSON 格式";
    public static string Reload => En ? "Reload" : "重新加载";
    public static string NoMatch => En ? "No matching plugin or author" : "没有匹配的插件或作者";
    public static string UpToDate => En ? "No updates available" : "暂无可用更新";
    public static string NoLocal => En ? "No plugins installed in these folders" : "当前目录中没有已安装的插件";
    public static string NoSubscriptions => En ? "No subscriptions yet" : "还没有订阅插件";
    public static string ViewAll => En ? "Show all plugins" : "查看全部插件";
    public static string BadUrl => En ? "Invalid URL." : "无效的链接。";
    public static string OpenFailed => En ? "Could not open link" : "打开链接失败";
    public static string FileFailed => En ? "Could not open subscriptions" : "无法打开订阅文件";
    public static string Busy => En ? "Installation in progress" : "任务尚未结束";
    public static string RemoveBusy => En ? "Cancel the job or wait for it to finish before unsubscribing." : "请先取消任务或等待安装完成，再移除订阅。";
    public static string ConfirmRemove => En ? "Unsubscribe" : "确认移除";
    public static string RemovePrompt(string repository) => En ? $"Unsubscribe from {repository}?\nInstalled files will stay in place." : $"移除 {repository} 的订阅？\n已安装的插件文件会保留在原目录。";
    public static string Update => En ? "Update" : "更新";
    public static string Install => En ? "Install" : "安装";
    public static string Enqueue => En ? "Queue" : "加入队列";
    public static string Confirm => En ? "Confirm " : "确认";
    public static string ReleaseTitle(string repository, string version, string preview) => $"{repository}   ·   {version}{preview}\n";
    public static string InstallPrompt(string formats, string targets) => En ? $"{formats}\n\n{targets}\n\nOnly install trusted plugins. Files with the same name will be replaced. Close your audio host first." : $"{formats}\n\n{targets}\n\n仅安装可信来源的插件。将替换同名插件，请先关闭使用它们的宿主程序。";
    public static string DownloadFailed(string message) => En ? $"Download failed. {message}" : $"下载失败。{message}";
    public static string WriteFailed(string message) => En ? $"Check write access to the destination. {message}" : $"请检查安装目录的写入权限。{message}";
    public static string LoadFailed(string message) => En ? $"Quit AOSP from the tray and reopen it. {message}" : $"程序组件无法加载，请从托盘退出 AOSP 后重新打开。{message}";
    public static string TaskErrors => En ? "Installation errors" : "任务错误";
    public static string Reset => En ? "Reset" : "恢复默认";
    public static string AddFolder => En ? "Add folder…" : "添加目录…";
    public static string PickFolder(PluginFormat format) => En ? $"Add a {format} folder" : $"添加 {format} 安装目录";
    public static string Downloads(string path) => En ? $"Temporary files in {path} are removed after installation." : $"临时下载至 {path}，安装后自动清理。";
    public static string Save => En ? "Save settings" : "保存设置";
    public static string Pending => En ? "Wait for queued jobs to finish or cancel them before changing folders." : "请在队列中的任务完成或取消后更改目录。";
    public static string SettingsFailed => En ? "Could not read settings" : "无法读取设置";
    public static string Ok => En ? "OK" : "知道了";
    public static string Restore => En ? "Restore" : "还原";
    public static string NoWindowsPackage => En ? "No compatible Windows x64 package." : "未找到兼容的 Windows x64 发布包。";
    public static string Suite => En ? "J-Sonic effects and synthesizers" : "J-Sonic 音频效果器与合成器套件";
    public static string Iris => En ? "Stereo analysis and isolation · Proprietary freeware" : "立体声声场分析与声音隔离工具  ·  免费闭源";
    public static string Missing => En ? "Not installed" : "未安装";
    public static string Cancelling => En ? "Cancelling…" : "正在取消…";
    public static string QueueNumber(int position) => En ? $"Queued #{position}" : $"等待 #{position}";
    public static string Installing => En ? "Installing…" : "正在安装…";
    public static string Verifying => En ? "Verifying…" : "正在校验…";
    public static string Progress(int percent) => En ? $"Downloading {percent}%" : $"下载  {percent}%";
    public static string CancelState => En ? "Cancelling" : "取消中";
    public static string InstallState => En ? "Installing" : "安装中";
    public static string VerifyState => En ? "Verifying" : "校验中";
    public static string DownloadState => En ? "Downloading" : "下载中";
    public static string Queued => En ? "Queued" : "排队中";
    public static string Failed => En ? "Failed" : "任务失败";
    public static string CheckFailed => En ? "Check failed" : "检查失败";
    public static string CheckState => En ? "Checking" : "正在检查";
    public static string Manual => En ? "Manual" : "手动安装";
    public static string Ready => En ? "Available" : "可安装";
    public static string Retry => En ? "Retry" : "重新检查";
    public static string Checking => En ? "Checking…" : "正在检查…";
    public static string ViewRelease => En ? "Releases" : "查看发布页";
    public static string Current => En ? "Current" : "已是最新";
    public static string Https => En ? "Plugin downloads require HTTPS." : "插件下载链接必须使用 HTTPS。";
    public static string HashFailed => En ? "SHA-256 verification failed. Installation cancelled." : "插件 SHA-256 校验失败，已取消安装。";
    public static string TooLarge => En ? "The plugin package exceeds 1 GB." : "插件安装包超过 1 GB。";
    public static string SizeExceeded => En ? "The download exceeds its expected size." : "下载内容超过预期大小。";
    public static string IncompleteDownload => En ? "Incomplete download. Please retry." : "下载文件不完整，请重试。";
    public static string FullPath => En ? "Choose an absolute installation path." : "请选择完整的安装目录。";
    public static string HelperFailed => En ? "Could not start the administrator installer." : "无法启动管理员安装进程。";
    public static string VerificationFailed => En ? "The administrator installer could not verify the download." : "管理员安装进程未能验证下载的插件。";
    public static string AccessDenied => En ? "Access denied. Choose a different folder." : "没有安装权限，请选择其他目录。";
    public static string InstallFailed => En ? "Installation failed. Close your audio host and check the folder." : "安装失败，请关闭占用插件的宿主程序并检查安装目录。";
    public static string AdminCancelled => En ? "Administrator approval cancelled." : "已取消管理员授权。";
    public static string BadPackage(PluginFormat format) => En ? $"Choose a valid {format} package." : $"请选择有效的 {format} 安装包。";
    public static string TooManyFiles => En ? "Too many files in the archive." : "压缩包文件过多。";
    public static string Links => En ? "The archive contains unsupported links." : "压缩包中包含不支持的链接。";
    public static string ExpandedSize => En ? "The extracted plugins exceed 2 GB." : "插件解压后超过 2 GB。";
    public static string DuplicatePlugin(string name) => En ? $"The package contains multiple plugins named {name}." : $"安装包中存在多个同名插件 {name}。";
    public static string DuplicateFiles => En ? "The archive contains duplicate files." : "压缩包中包含重复文件。";
    public static string NoCompatible(PluginFormat format) => En ? $"The archive has no compatible {format} plugins for this platform." : $"压缩包中没有适用于当前平台的 {format} 插件。";
    public static string UnsafeName => En ? "The package contains an unsafe filename." : "安装包中包含不安全的文件名。";
    public static string IncompleteFile => En ? "Incomplete plugin file." : "插件文件不完整。";
    public static string BadLength => En ? "Unexpected plugin file length." : "插件文件长度异常。";
    public static string Module(string name) => En ? $"Could not identify a unique plugin module for {name}." : $"找不到唯一的插件模块 {name}。";
    public static string InvalidWindows(string name) => En ? $"{name} is not a valid Windows x64 plugin." : $"{name} 不是有效的 Windows x64 插件。";
    public static string Backup(string path) => En ? $"Restore failed. Keep the backup folder {path}." : $"还原旧插件时发生错误，请保留备份目录 {path}。";
    public static string Conflict(string path) => En ? $"A non-plugin folder already exists at {path}." : $"目标中存在同名的非插件目录 {path}。";
    public static string LinkConflict(string path) => En ? $"Cannot overwrite the link at {path}." : $"无法覆盖链接 {path}。";
    public static string InUse(string path) => En ? $"Close the audio host and retry. Plugin in use: {path}" : $"插件正在使用中，请先关闭宿主程序再重试。{path}";
    public static string Architecture => En ? "The plugin format or CPU architecture is incompatible with this system." : "插件格式或处理器架构与当前系统不匹配。";
    public static string Platform(PluginFormat format) => En ? $"This system does not support {format}." : $"当前系统不支持 {format}。";
    public static string ConnectionTimeout => En ? "Connection timed out. Try again later." : "连接超时，请稍后再试。";
    public static string Partial => En ? "Partial install or mixed versions" : "部分安装或版本不同";
    public static string Stale => En ? "Subscription, version or folders changed. Check for updates again." : "订阅、版本或安装位置已变化，请重新检查后再试。";
    public static string DuplicateJob => En ? "This plugin is already queued or installing." : "此插件已有安装任务。";
    public static string Timeout => En ? "Download or installation timed out. Check your connection and retry." : "下载或安装超时，请检查网络后重试。";
    public static string PartialFailed => En ? "These destinations failed. Completed installations were kept.\n" : "以下位置安装失败，其他已完成的安装已保留。\n";
    public static string Unavailable(PluginFormat format) => En ? $"{format} unavailable" : $"{format} 暂无安装包";
    public static string UnsupportedHost => En ? "Unsupported repository host." : "暂不支持此仓库平台。";
    public static string NotFound => En ? "Public repository or release page not found. Check the URL." : "找不到公开仓库或发布页，请核对仓库地址。";
    public static string RateLimit(string host) => En ? $"{host} is limiting requests. Try again later." : $"{host} 暂时限制了请求，请稍后重试。";
    public static string Network(string host) => En ? $"Cannot reach {host}. Check your connection." : $"无法访问 {host}，请检查网络连接。";
    public static string Feed => En ? "Could not read the GitHub release feed." : "无法读取 GitHub 发布订阅源。";
    public static string ReleaseFailed(string host) => En ? $"Could not read release information from {host}." : $"无法读取 {host} 的发布信息。";
    public static string NoReleases => En ? "This repository has no releases yet." : "该仓库尚未发布版本。";
    public static string InvalidRepo => En ? "Enter a GitHub, GitLab.com or Codeberg URL, or owner/repository for GitHub." : "请输入 GitHub、GitLab.com 或 Codeberg 的仓库地址，或使用「作者/仓库名」格式订阅 GitHub。";
    public static string NoDefaults => En ? "Built-in subscriptions are missing." : "找不到内置订阅列表。";
    public static string InvalidEntry(int index, string message) => En ? $"Invalid subscriptions.json entry {index}. {message}" : $"subscriptions.json 第 {index} 项无效。{message}";
    public static string DuplicateEntry(string repository) => En ? $"Duplicate repository in subscriptions.json: {repository}" : $"subscriptions.json 中的仓库 {repository} 重复。";
    public static string AlreadySubscribed(string repository) => En ? $"Already subscribed to {repository}." : $"已订阅 {repository}。";
    public static string SelectTarget => En ? "Choose at least one format and folder." : "请至少选择一种插件格式并设置目录。";
    public static string SelectFolder(PluginFormat format) => En ? $"Choose a folder for {format}." : $"请为 {format} 设置安装目录。";
    public static string SelectFormat => En ? "Select at least one plugin format." : "请至少选择一种插件格式。";
    public static string MissingVersion => En ? "Missing plugin filename or version." : "缺少有效的插件文件名或版本号。";
    public static string MissingAfterInstall(string name) => En ? $"Plugin {name} was not found after installation." : $"安装后未找到插件 {name}。";
    public static string Unknown => En ? "Unknown" : "未知";
    public static string InvalidReceipt => En ? "Invalid installation record in installs.json." : "installs.json 中的安装记录无效。";
    public static string AbsolutePath => En ? "Enter an absolute folder path." : "请输入完整的安装目录路径。";
    public static string InvalidPath => En ? "Invalid installation path." : "安装目录路径无效。";
    public static string PathIsFile => En ? "This path points to a file. Choose a folder." : "安装路径指向文件，请选择目录。";
    public static string InvalidJson(string file, long line) => En ? $"Invalid {file}. Check line {line}." : $"{file} 格式无效，请检查第 {line} 行。";
    public static string Source => En ? "GitHub, GitLab or Codeberg repository URL" : "GitHub、GitLab 或 Codeberg 仓库地址";
    public static string Title => En ? "AOSP · Plugin Manager" : "AOSP · 插件管理器";
    public static string Preferences => En ? "Preferences" : "偏好设置";
    public static string WaitToQuit => En ? "Cancel pending jobs or wait for installation to finish before quitting." : "请取消任务或等待安装完成后退出。";
    public static string Folder(PluginFormat format) => En ? $"{format} installation folder" : $"{format} 安装目录";
    public static string PathHelp => En ? "Select formats and enter one absolute path per line. Each format installs to all its listed folders." : "勾选需要安装的格式。每行填写一个完整路径，安装时会写入该格式下的所有目录。";
    public static string Wait => En ? "Wait for installation to finish." : "请等待安装任务完成。";
    public static string Cancelled => En ? "Job cancelled." : "任务已取消。";
    public static string Summary(string formats, int count) => En ? $"{formats}   ·   Subscriptions: {count}   ·   Close your audio host before installing" : $"{formats}   ·   {count} 个订阅   ·   安装前请关闭音频宿主程序";
    public static string CancelProgress(int percent) => En ? $"Cancel {percent}%" : $"取消 {percent}%";
    public static string CancelQueue(int position) => En ? $"Cancel queued job ({position})" : $"取消排队 ({position})";
    public static string Reinstall => En ? "Reinstall" : "重新安装";
    public static string Success(string files) => En ? $"Installed {files}" : $"已安装 {files}";
    public static string Versions(string local, string latest) => En ? $"Local {local}    Latest {latest}" : $"本地 {local}    最新 {latest}";
    public static string Query => En ? "Looking up releases…" : "正在查询…";
    public static string NoPackage => En ? "No compatible package for this platform" : "没有适用于当前平台的安装包";
    public static string AppUpdateBadge(string version) => En ? $"Update {version}" : $"新版本 {version}";
    public static string AppUpdateBadgeTip(string current, string latest) => En
        ? $"Current v{current}. Click to view AOSP {latest}" : $"当前版本 v{current}，点击查看 AOSP {latest}";
    public static string AppUpdateTitle => En ? "AOSP update available" : "发现 AOSP 新版本";
    public static string OpenReleasePage => En ? "Open release page" : "前往发布页";
    public static string AppUpdatePackage(string name, string size) => En ? $"\nPackage  {name}{size}" : $"\n安装包  {name}{size}";
    public static string AppUpdatePrompt(string current, string latest, string preview, string packageLine) => En
        ? $"Current version  v{current}\nLatest version  {latest}{preview}{packageLine}\n\nOpen the GitHub release page to download the new package. Quit AOSP from the tray before replacing AOSP.exe and keep subscriptions.json."
        : $"当前版本  v{current}\n最新版本  {latest}{preview}{packageLine}\n\n前往 GitHub 发布页下载新版压缩包。替换 AOSP.exe 前，请先从系统托盘退出 AOSP，并保留同目录的 subscriptions.json。";
    public static string AppVersionLabel(string version) => $"AOSP  v{version}";
    public static string CheckingAppUpdate => En ? "Checking for AOSP updates…" : "正在检查 AOSP 新版本…";
    public static string AppUpdateCheckFailed(string error) => En ? $"Update check failed: {error}" : $"检查失败：{error}";
    public static string AppUpdateFound(string version) => En ? $"Update available: {version}" : $"发现新版本 {version}";
    public static string AppUpToDate(DateTime time) => En ? $"Up to date  ·  Checked {time:HH:mm:ss}" : $"已是最新版本  ·  上次检查 {time:HH:mm:ss}";
    public static string AppUpdateIdle => En ? "Checks automatically with plugin updates" : "将在检查插件时自动检测 AOSP 新版本";
    public static string TrayAppUpdateItem(string version) => En ? $"AOSP update available ({version})" : $"发现 AOSP 新版本 ({version})";
    public static string TrayAppUpdate(string version) => En ? $"AOSP · Update {version}" : $"AOSP · 新版本 {version} 可用";
    public static string TrayAppAndPlugins(string version, int count) => En ? $"AOSP {version} · Plugins: {count}" : $"AOSP {version} · {count} 个插件可更新";
    public static string AppAndPluginsUpdatesTitle => En ? "AOSP and plugin updates available" : "AOSP 与插件有可用更新";
    public static string AppAndPluginsUpdatesBody(string version, string plugins) => En
        ? $"AOSP {version} available; plugins: {plugins}" : $"AOSP {version} 可用；插件：{plugins}";
    public static string AppUpdateBalloonBody(string version, string current) => En
        ? $"AOSP {version} is available (current v{current}). Click to view." : $"发现 AOSP {version}（当前 v{current}），点击查看。";
}
