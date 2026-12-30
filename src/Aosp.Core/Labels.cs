namespace Aosp.Core;

/// <summary>Shared user-facing strings for the desktop clients and installer.</summary>
public static class Labels
{
    public const string Chinese = "zh-CN";
    public const string English = "en";
    public const string Japanese = "ja";
    public static string Language { get; private set; } = Chinese;
    public static void Use(string language) => Language = language switch
    {
        Chinese => Chinese,
        Japanese => Japanese,
        _ => English
    };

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
                case "ja": case "ja-jp": return Japanese;
            }
        }
        return English;
    }

    public static IReadOnlyList<string> Languages { get; } = ["简体中文", "English", "日本語"];
    public static int LanguageIndex => Language switch { English => 1, Japanese => 2, _ => 0 };
    public static string LanguageFromIndex(int index) => index switch { 1 => English, 2 => Japanese, _ => Chinese };
    public const string LanguageField = "语言 / Language / 言語";

    private static string Pick(string zh, string en, string ja) => Language switch
    {
        Chinese => zh,
        Japanese => ja,
        _ => en
    };

    public static string About => Pick("关于 AOSP", "About AOSP", "AOSP について");
    public static string Introduction => Pick(
        "AOSP（Alliance of Open-source Sound Plugins）帮助你关注独立音频插件项目，并按宿主所需的格式和目录安装及更新插件。",
        "Alliance of Open-source Sound Plugins helps you follow independent audio projects and install updates in the formats and folders your audio host uses.",
        "AOSP（Alliance of Open-source Sound Plugins）は、独立系オーディオプラグインの更新を追跡し、DAW が使用する形式とフォルダへ導入・更新できるツールです。");

    public static string StartupFailed => Pick("AOSP 启动失败", "AOSP could not start", "AOSP を起動できませんでした");
    public static string Open => Pick("打开 AOSP", "Open AOSP", "AOSP を開く");
    public static string Check => Pick("检查更新", "Check for updates", "更新を確認");
    public static string Quit => Pick("退出 AOSP", "Quit AOSP", "AOSP を終了");
    public static string Tray => Pick("AOSP · 音频插件", "AOSP · Audio plugins", "AOSP · オーディオプラグイン");
    public static string TrayUpdates(int count) => Pick($"AOSP · {count} 个插件可更新", $"AOSP · Updates available ({count})", $"AOSP · {count} 件の更新あり");
    public static string UpdatesAvailable => Pick("AOSP 有可用更新", "Updates available for AOSP plugins", "AOSP プラグインの更新があります");
    public static string Cleanup => Pick("AOSP · 正在清理安装文件…", "AOSP · Cleaning up…", "AOSP · 一時ファイルを整理中…");
    public static string Remove => Pick("移除订阅", "Unsubscribe", "購読解除");
    public static string Uninstall => Pick("卸载", "Uninstall", "アンインストール");
    public static string Uninstalling => Pick("正在卸载…", "Uninstalling…", "削除中…");
    public static string UninstallState => Pick("卸载中", "Uninstalling", "削除中");
    public static string OtherLocation => Pick("其他位置", "Other path", "別の場所");
    public static string UninstallConfirm(string name) => Pick($"卸载 {name}？", $"Uninstall {name}?", $"{name} をアンインストールしますか？");
    public static string UninstallInfo => Pick(
        "将删除下列插件文件，订阅和设置会保留。请先关闭使用这些插件的宿主程序。",
        "The plugin files listed below will be removed. Subscriptions and settings will be kept. Close audio hosts using these plugins first.",
        "以下のプラグインファイルを削除します。購読と設定は保持されます。これらのプラグインを使用する DAW を先に終了してください。");
    public static string UninstallFailed => Pick("卸载失败", "Uninstall failed", "アンインストール失敗");
    public static string NoInstalledPlugins => Pick("未发现可卸载的插件文件。", "No installed plugin files were found.", "削除できるプラグインファイルが見つかりません。");
    public static string InvalidUninstallTarget => Pick("卸载文件列表或目录无效。", "Invalid uninstall file list or folder.", "削除対象のファイル一覧またはフォルダが無効です。");
    public static string UninstallDirectoryChanged => Pick("安装目录已发生变化，请重新确认卸载列表。", "The installation folder changed. Review the uninstall list again.", "導入先フォルダが変更されました。削除対象を再確認してください。");
    public static string UninstallPartialFailed => Pick("以下位置卸载失败，已完成的卸载已保留。\n", "These destinations failed. Completed removals were kept.\n", "以下の場所で削除に失敗しました。完了済みの削除は保持されています。\n");
    public static string UninstallReceiptFailed => Pick("插件文件已卸载，但安装记录更新失败。重新检查可刷新本地状态。", "Plugin files were removed, but the installation record could not be updated. Check again to refresh the local status.", "ファイルは削除されましたが、導入記録を更新できませんでした。再確認するとローカル状態が更新されます。");
    public static string UninstallRollbackFailed(string path) => Pick($"无法恢复全部插件文件，备份保留在：{path}", $"Some plugin files could not be restored. Backups remain at: {path}", $"一部のファイルを復元できませんでした。バックアップ先: {path}");
    public static string UninstallCleanupFailed(string path) => Pick($"插件已从安装目录移除，但备份清理失败。剩余备份位于：{path}", $"Plugins were removed from the installation folder, but backup cleanup failed. Remaining files: {path}", $"導入先から削除しましたが、バックアップを消去できませんでした。残りのファイル: {path}");
    public static string Cancel => Pick("取消", "Cancel", "キャンセル");
    public static string CancelHint => Pick("取消此任务，继续处理队列中的其他插件", "Cancel this job and continue with the queue", "この処理を中止し、次のキューへ進みます");
    public static string Prerelease => Pick("预发布", "Preview", "先行版");
    public static string Local => Pick("本地版本", "Installed", "導入版");
    public static string Latest => Pick("最新版本", "Latest", "最新版");
    public static string Size => Pick("下载大小", "Download", "サイズ");
    public static string Settings => Pick("设置", "Settings", "設定");
    public static string GitHubRepository => Pick("GitHub 仓库", "GitHub repository", "GitHub リポジトリ");
    public static string Minimize => Pick("最小化到托盘", "Minimize to tray", "トレイに最小化");
    public static string Maximize => Pick("最大化", "Maximize", "最大化");
    public static string Close => Pick("关闭到托盘", "Close to tray", "トレイに格納");
    public static string All => Pick("全部插件", "All", "すべて");
    public static string Installed => Pick("已安装", "Installed", "導入済み");
    public static string Updates => Pick("可更新", "Updates", "更新あり");
    public static string Refresh => Pick("检查更新  (F5)", "Check for updates (F5)", "更新を確認  (F5)");
    public static string Search => Pick("搜索插件或作者", "Plugin or author", "プラグインや作者を検索");
    public static string Clear => Pick("清除搜索", "Clear search", "検索をクリア");
    public static string Cards => Pick("卡片视图", "Cards", "カード表示");
    public static string Rows => Pick("列表视图", "List", "リスト表示");
    public static string Subscribe => Pick("添加订阅", "Subscribe", "購読追加");
    public static string ChangePaths => Pick("更改路径", "Edit folders", "フォルダ変更");
    public static string VstFolder => Pick("VST3 安装目录", "VST3 folder", "VST3 フォルダ");
    public static string EditHint => Pick("在记事本中编辑订阅文件", "Edit subscriptions in Notepad", "メモ帳で購読ファイルを編集");
    public static string EditJson => Pick("编辑 JSON", "Edit JSON", "JSON 編集");
    public static string Repository => Pick("Git 仓库地址", "Repository URL", "リポジトリ URL");
    public static string SupportedHosts => Pick("支持 GitHub、GitLab.com 和 Codeberg 公开仓库。", "Public GitHub, GitLab.com and Codeberg repositories are supported.", "GitHub・GitLab.com・Codeberg の公開リポジトリに対応しています。");
    public static string Example => Pick("例如 https://github.com/hachysu/iriscope 或 hachysu/iriscope", "Example: https://github.com/hachysu/iriscope or hachysu/iriscope", "例: https://github.com/hachysu/iriscope または hachysu/iriscope");
    public static string FolderHint => Pick("勾选要安装的格式，每行输入一个完整目录。安装时会写入所有勾选的路径。", "Select formats and enter one absolute path per line. Each selected format installs to every listed folder.", "導入する形式にチェックを入れ、絶対パスを 1 行ずつ入力してください。選択した全フォルダへ導入されます。");
    public static string Login => OperatingSystem.IsLinux()
        ? Pick("登录桌面时自动启动 AOSP", "Start AOSP at desktop login", "デスクトップへのログイン時に AOSP を自動起動")
        : OperatingSystem.IsMacOS()
        ? Pick("登录时自动启动并在菜单栏运行", "Start in the menu bar at login", "ログイン時にメニューバーで自動起動")
        : Pick("开机自启动并在系统托盘运行", "Start in the system tray at sign-in", "サインイン時にシステムトレイで自動起動");
    public static string AutoDownload => Pick("自动匹配并下载本机版本", "Automatically select and download packages for this device", "この端末用のパッケージを自動選択してダウンロード")
        + $"  ({ReleasePackage.Current} {(ReleasePackage.Arm ? "arm64" : "x64")})";
    public static string DownloadHint => Pick("确认安装或更新后开始下载。关闭此选项后，可前往发布页手动下载。",
        "Downloads start after confirmation. Turn this off to choose files on the release page.",
        "確認後にダウンロードを開始します。オフにするとリリースページから手動で選択できます。");
    public static string ManualDownload => Pick("已关闭自动匹配，请前往发布页下载。", "Choose a download on the release page.", "リリースページでファイルを選択してください。");
    public static string UnknownPlatform => Pick("平台未标明", "OS unspecified", "OS 未記載");
    public static string FilterPlatform(string os) => Pick($"筛选支持 {os} 的发布版本，再次点击取消筛选",
        $"Show releases for {os}. Click again to clear.", $"{os} 対応のリリースを表示。もう一度押すと解除します。");
    public static string DownloadApp => Pick("下载本机版", "Download", "ダウンロード");
    public static string DownloadOnly(string name) => Pick(
        $"将通过浏览器下载 {name}。此格式需要手动安装。",
        $"Your browser will download {name}. Install this package manually.",
        $"ブラウザーで {name} をダウンロードします。インストールは手動で行ってください。");
    public static string Interval => OperatingSystem.IsMacOS()
        ? Pick("打开窗口时立即检查，前台每分钟、后台每小时检查一次。", "Checks on opening, every minute when visible and hourly in the background.", "起動時に即時確認し、表示中は毎分、バックグラウンドでは毎時確認します。")
        : Pick("打开窗口时立即检查，前台每分钟、托盘每小时检查一次。", "Checks on opening, every minute when visible and hourly in the tray.", "起動時に即時確認し、表示中は毎分、トレイ格納中は毎時確認します。");
    public static string Expand => Pick("展开", "Expand", "展開");
    public static string ReviewSelected => Pick("查看所选插件", "Review selected", "選択内容を確認");
    public static string UpdateSelected => Pick("更新所选插件", "Update selected", "選択したプラグインを更新");
    public static string InstallSelected => Pick("安装所选插件", "Install selected", "選択したプラグインを導入");
    public static string SuiteCount(int count) => Pick($"{count} 款插件", $"Plugins   {count}", $"{count} 件のプラグイン");
    public static string NotAvailable => Pick("不可用", "Unavailable", "利用不可");
    public static string CompatibleCount(int count) => Pick($"可用   {count}", $"Available   {count}", $"利用可能   {count}");
    public static string IncompatibleCount(int count) => $"{NotAvailable}   {count}";
    public static string NoAvailable => Pick("未找到适用于本机的插件", "No compatible plugins found", "この端末で利用できるプラグインはありません");
    public static string NoUnavailable => Pick("没有标记为不可用的插件", "No plugins marked unavailable", "利用不可のプラグインはありません");
    public static string AllCount(int count) => Pick($"全部插件   {count}", $"All   {count}", $"すべて   {count}");
    public static string InstalledCount(int count) => Pick($"已安装   {count}", $"Installed   {count}", $"導入済み   {count}");
    public static string UpdateCount(int count) => Pick($"可更新   {count}", $"Updates   {count}", $"更新あり   {count}");
    public static string FolderCount(int count) => Pick($"共 {count} 个安装目录", $"{count} folders", $"{count} 箇所のフォルダ");
    public static string Errors(int count) => Pick($"查看任务错误 ({count})", $"Errors ({count})", $"エラー ({count})");
    public static string CheckingUpdates => Pick("正在检查更新…", "Checking for updates…", "更新を確認中…");
    public static string Preparing => Pick("准备检查更新…", "Preparing to check…", "確認を準備中…");
    public static string LastCheck(DateTime? time) => Pick($"上次检查  {time:HH:mm:ss}     ·     ", $"Last checked  {time:HH:mm:ss}     ·     ", $"最終確認  {time:HH:mm:ss}     ·     ");
    public static string FailedCount(int count) => Pick($"{count} 个仓库检查失败", $"Failed checks: {count}", $"確認失敗: {count} 件");
    public static string AvailableCount(int count) => Pick($"{count} 个插件可更新", $"Available updates: {count}", $"更新可能: {count} 件");
    public static string AutoCheck => Pick("每分钟自动检查", "Checking every minute", "毎分自動確認");
    public static string WaitingCount(int count) => Pick($"  ·  {count} 项等待中", $"  ·  Queued: {count}", $"  ·  待機中: {count} 件");
    public static string BadConfig => Pick("无法读取配置文件，请检查 JSON 格式", "Cannot read settings. Check the JSON format.", "設定を読み込めません。JSON 形式を確認してください");
    public static string Reload => Pick("重新加载", "Reload", "再読み込み");
    public static string NoMatch => Pick("没有匹配的插件或作者", "No matching plugin or author", "一致するプラグインや作者がありません");
    public static string UpToDate => Pick("暂无可用更新", "No updates available", "利用可能な更新はありません");
    public static string NoLocal => Pick("当前目录中没有已安装的插件", "No plugins installed in these folders", "このフォルダに導入済みのプラグインはありません");
    public static string NoSubscriptions => Pick("还没有订阅插件", "No subscriptions yet", "購読中のプラグインがありません");
    public static string ViewAll => Pick("查看全部插件", "Show all plugins", "すべて表示");
    public static string BadUrl => Pick("无效的链接。", "Invalid URL.", "無効なリンクです。");
    public static string OpenFailed => Pick("打开链接失败", "Could not open link", "リンクを開けませんでした");
    public static string FileFailed => Pick("无法打开订阅文件", "Could not open subscriptions", "購読ファイルを開けませんでした");
    public static string Busy => Pick("任务尚未结束", "Installation in progress", "処理が進行中です");
    public static string RemoveBusy => Pick("请先取消任务或等待安装完成，再移除订阅。", "Cancel the job or wait for it to finish before unsubscribing.", "処理を中止するか完了を待ってから購読を解除してください。");
    public static string ConfirmRemove => Pick("确认移除", "Unsubscribe", "解除する");
    public static string RemovePrompt(string repository) => Pick(
        $"移除 {repository} 的订阅？\n已安装的插件文件会保留在原目录。",
        $"Unsubscribe from {repository}?\nInstalled files will stay in place.",
        $"{repository} の購読を解除しますか？\n導入済みのプラグインファイルはそのまま残ります。");
    public static string Update => Pick("更新", "Update", "更新");
    public static string Install => Pick("安装", "Install", "インストール");
    public static string Enqueue => Pick("加入队列", "Queue", "キューに追加");
    public static string Confirm => Pick("确认", "Confirm ", "実行: ");
    public static string ReleaseTitle(string repository, string version, string preview) => $"{repository}   ·   {version}{preview}\n";
    public static string InstallPrompt(string formats, string targets) => Pick(
        $"{formats}\n\n{targets}\n\n仅安装可信来源的插件。将替换同名插件，请先关闭使用它们的宿主程序。",
        $"{formats}\n\n{targets}\n\nOnly install trusted plugins. Files with the same name will be replaced. Close your audio host first.",
        $"{formats}\n\n{targets}\n\n信頼できる配布元のプラグインのみ導入してください。同名ファイルは上書きされます。事前に DAW を終了してください。");
    public static string DownloadFailed(string message) => Pick($"下载失败。{message}", $"Download failed. {message}", $"ダウンロードに失敗しました。{message}");
    public static string WriteFailed(string message) => Pick($"请检查安装目录的写入权限。{message}", $"Check write access to the destination. {message}", $"導入先フォルダの書き込み権限を確認してください。{message}");
    public static string LoadFailed(string message) => Pick($"程序组件无法加载，请从托盘退出 AOSP 后重新打开。{message}", $"Quit AOSP from the tray and reopen it. {message}", $"コンポーネントを読み込めません。トレイから AOSP を終了して再起動してください。{message}");
    public static string TaskErrors => Pick("任务错误", "Installation errors", "導入エラー");
    public static string Reset => Pick("恢复默认", "Reset", "初期値に戻す");
    public static string AddFolder => Pick("添加目录…", "Add folder…", "フォルダ追加…");
    public static string PickFolder(PluginFormat format) => Pick($"添加 {format} 安装目录", $"Add a {format} folder", $"{format} 導入フォルダを追加");
    public static string Downloads(string path) => Pick($"临时下载至 {path}，安装后自动清理。", $"Temporary files in {path} are removed after installation.", $"一時ファイルは {path} に保存され、導入後に自動削除されます。");
    public static string Save => Pick("保存设置", "Save settings", "設定を保存");
    public static string Pending => Pick("请在队列中的任务完成或取消后更改目录。", "Wait for queued jobs to finish or cancel them before changing folders.", "待機中の処理が完了または中止されてからフォルダを変更してください。");
    public static string SettingsFailed => Pick("无法读取设置", "Could not read settings", "設定を読み込めませんでした");
    public static string Ok => Pick("知道了", "OK", "OK");
    public static string Restore => Pick("还原", "Restore", "元のサイズに戻す");
    public static string OtherFormats => Pick("本机有其他格式可用，请检查格式设置或查看发布页。", "Other formats are available. Check your settings or the release page.", "別の形式が利用できます。設定またはリリースページを確認してください。");
    public static string Suite => Pick("J-Sonic 音频效果器与合成器套件", "J-Sonic effects and synthesizers", "J-Sonic エフェクト＆シンセサイザースイート");
    public static string Iris => Pick("立体声声场分析与声音隔离工具  ·  免费闭源", "Stereo analysis and isolation · Proprietary freeware", "ステレオ音場解析・分離ツール  ·  無料クローズドソース");
    public static string Missing => Pick("未安装", "Not installed", "未導入");
    public static string Cancelling => Pick("正在取消…", "Cancelling…", "中止中…");
    public static string QueueNumber(int position) => Pick($"等待 #{position}", $"Queued #{position}", $"待機 #{position}");
    public static string Installing => Pick("正在安装…", "Installing…", "導入中…");
    public static string Verifying => Pick("正在校验…", "Verifying…", "検証中…");
    public static string Progress(int percent) => Pick($"下载  {percent}%", $"Downloading {percent}%", $"取得中 {percent}%");
    public static string CancelState => Pick("取消中", "Cancelling", "中止中");
    public static string InstallState => Pick("安装中", "Installing", "導入中");
    public static string VerifyState => Pick("校验中", "Verifying", "検証中");
    public static string DownloadState => Pick("下载中", "Downloading", "取得中");
    public static string Queued => Pick("排队中", "Queued", "待機中");
    public static string Failed => Pick("任务失败", "Failed", "失敗");
    public static string CheckFailed => Pick("检查失败", "Check failed", "確認失敗");
    public static string CheckState => Pick("正在检查", "Checking", "確認中");
    public static string Manual => Pick("手动安装", "Manual", "手動導入");
    public static string Ready => Pick("可安装", "Available", "利用可能");
    public static string Retry => Pick("重新检查", "Retry", "再確認");
    public static string Checking => Pick("正在检查…", "Checking…", "確認中…");
    public static string ViewRelease => Pick("查看发布页", "Releases", "リリースを見る");
    public static string Current => Pick("已是最新", "Current", "最新");
    public static string Https => Pick("插件下载链接必须使用 HTTPS。", "Plugin downloads require HTTPS.", "ダウンロードリンクは HTTPS である必要があります。");
    public static string HashFailed => Pick("SHA-256 校验失败，已取消安装。", "SHA-256 verification failed. Installation cancelled.", "SHA-256 検証に失敗したため導入を中止しました。");
    public static string TooLarge => Pick("插件安装包超过 1 GB。", "The plugin package exceeds 1 GB.", "パッケージサイズが 1 GB を超えています。");
    public static string SizeExceeded => Pick("下载内容超过预期大小。", "The download exceeds its expected size.", "ダウンロードサイズが想定を超えました。");
    public static string IncompleteDownload => Pick("下载文件不完整，请重试。", "Incomplete download. Please retry.", "ダウンロードが不完全です。再試行してください。");
    public static string FullPath => Pick("请选择完整的安装目录。", "Choose an absolute installation path.", "絶対パスで導入フォルダを指定してください。");
    public static string HelperFailed => Pick("无法启动管理员安装进程。", "Could not start the administrator installer.", "管理者権限インストーラーを起動できませんでした。");
    public static string VerificationFailed => Pick("管理员安装进程未能验证下载的插件。", "The administrator installer could not verify the download.", "管理者プロセスでダウンロードを検証できませんでした。");
    public static string AccessDenied => Pick("没有安装权限，请选择其他目录。", "Access denied. Choose a different folder.", "書き込み権限がありません。別のフォルダを選択してください。");
    public static string InstallFailed => Pick("安装失败，请关闭占用插件的宿主程序并检查安装目录。", "Installation failed. Close your audio host and check the folder.", "導入に失敗しました。DAW を終了し導入先フォルダを確認してください。");
    public static string AdminCancelled => Pick("已取消管理员授权。", "Administrator approval cancelled.", "管理者権限の承認がキャンセルされました。");
    public static string BadPackage(PluginFormat format) => Pick($"请选择有效的 {format} 安装包。", $"Choose a valid {format} package.", $"有効な {format} パッケージを指定してください。");
    public static string TooManyFiles => Pick("压缩包文件过多。", "Too many files in the archive.", "アーカイブ内のファイル数が多すぎます。");
    public static string Links => Pick("压缩包中包含不支持的链接。", "The archive contains unsupported links.", "アーカイブに非対応のリンクが含まれています。");
    public static string ExpandedSize => Pick("插件解压后超过 2 GB。", "The extracted plugins exceed 2 GB.", "展開後のサイズが 2 GB を超えています。");
    public static string DuplicatePlugin(string name) => Pick($"安装包中存在多个同名插件 {name}。", $"The package contains multiple plugins named {name}.", $"パッケージ内に同名のプラグイン {name} が複数あります。");
    public static string DuplicateFiles => Pick("压缩包中包含重复文件。", "The archive contains duplicate files.", "アーカイブに重複ファイルが含まれています。");
    public static string NoCompatible(PluginFormat format) => Pick($"压缩包中没有适用于当前平台的 {format} 插件。", $"The archive has no compatible {format} plugins for this platform.", $"アーカイブ内にこのプラットフォーム対応の {format} プラグインがありません。");
    public static string UnsafeName => Pick("安装包中包含不安全的文件名。", "The package contains an unsafe filename.", "パッケージに安全でないファイル名が含まれています。");
    public static string IncompleteFile => Pick("插件文件不完整。", "Incomplete plugin file.", "プラグインファイルが不完全です。");
    public static string BadLength => Pick("插件文件长度异常。", "Unexpected plugin file length.", "プラグインファイルのサイズが不正です。");
    public static string Module(string name) => Pick($"找不到唯一的插件模块 {name}。", $"Could not identify a unique plugin module for {name}.", $"プラグインモジュール {name} を一意に特定できませんでした。");
    public static string InvalidWindows(string name) => Pick($"{name} 不是有效的 Windows x64 插件。", $"{name} is not a valid Windows x64 plugin.", $"{name} は有効な Windows x64 プラグインではありません。");
    public static string Backup(string path) => Pick($"还原旧插件时发生错误，请保留备份目录 {path}。", $"Restore failed. Keep the backup folder {path}.", $"復元に失敗しました。バックアップフォルダ {path} を保持してください。");
    public static string Conflict(string path) => Pick($"目标中存在同名的非插件目录 {path}。", $"A non-plugin folder already exists at {path}.", $"導入先に同名の非プラグインフォルダ {path} が存在します。");
    public static string LinkConflict(string path) => Pick($"无法覆盖链接 {path}。", $"Cannot overwrite the link at {path}.", $"リンク {path} を上書きできません。");
    public static string InUse(string path) => Pick($"插件正在使用中，请先关闭宿主程序再重试。{path}", $"Close the audio host and retry. Plugin in use: {path}", $"プラグインが使用中です。DAW を終了してから再試行してください。{path}");
    public static string Architecture => Pick("插件格式或处理器架构与当前系统不匹配。", "The plugin format or CPU architecture is incompatible with this system.", "プラグイン形式または CPU アーキテクチャがこのシステムと一致しません。");
    public static string Platform(PluginFormat format) => Pick($"当前系统不支持 {format}。", $"This system does not support {format}.", $"このシステムは {format} に対応していません。");
    public static string ConnectionTimeout => Pick("连接超时，请稍后再试。", "Connection timed out. Try again later.", "接続がタイムアウトしました。しばらくしてから再試行してください。");
    public static string Partial => Pick("部分安装或版本不同", "Partial install or mixed versions", "一部のみ導入またはバージョン混在");
    public static string Stale => Pick("订阅、版本或安装位置已变化，请重新检查后再试。", "Subscription, version or folders changed. Check for updates again.", "購読・バージョン・フォルダが変更されました。再度更新を確認してください。");
    public static string DuplicateJob => Pick("此插件已有安装任务。", "This plugin is already queued or installing.", "このプラグインはすでに処理中または待機中です。");
    public static string Timeout => Pick("下载或安装超时，请检查网络后重试。", "Download or installation timed out. Check your connection and retry.", "ダウンロードまたは導入がタイムアウトしました。接続を確認して再試行してください。");
    public static string PartialFailed => Pick("以下位置安装失败，其他已完成的安装已保留。\n", "These destinations failed. Completed installations were kept.\n", "以下の導入先で失敗しました。完了済みの導入は保持されています。\n");
    public static string Unavailable(PluginFormat format) => Pick($"{format} 暂无安装包", $"{format} unavailable", $"{format} パッケージなし");
    public static string UnsupportedHost => Pick("暂不支持此仓库平台。", "Unsupported repository host.", "未対応のリポジトリホストです。");
    public static string NotFound => Pick("找不到公开仓库或发布页，请核对仓库地址。", "Public repository or release page not found. Check the URL.", "公開リポジトリまたはリリースが見つかりません。URL を確認してください。");
    public static string RateLimit(string host) => Pick($"{host} 暂时限制了请求，请稍后重试。", $"{host} is limiting requests. Try again later.", $"{host} のリクエスト制限に達しました。しばらくしてから再試行してください。");
    public static string Network(string host) => Pick($"无法访问 {host}，请检查网络连接。", $"Cannot reach {host}. Check your connection.", $"{host} に接続できません。ネットワークを確認してください。");
    public static string Feed => Pick("无法读取 GitHub 发布订阅源。", "Could not read the GitHub release feed.", "GitHub のリリースフィードを読み込めませんでした。");
    public static string ReleaseFailed(string host) => Pick($"无法读取 {host} 的发布信息。", $"Could not read release information from {host}.", $"{host} のリリース情報を読み込めませんでした。");
    public static string NoReleases => Pick("该仓库尚未发布版本。", "This repository has no releases yet.", "このリポジトリにはまだリリースがありません。");
    public static string InvalidRepo => Pick("请输入 GitHub、GitLab.com 或 Codeberg 的仓库地址，或使用「作者/仓库名」格式订阅 GitHub。", "Enter a GitHub, GitLab.com or Codeberg URL, or owner/repository for GitHub.", "GitHub・GitLab.com・Codeberg の URL、または GitHub の「所有者/リポジトリ名」を入力してください。");
    public static string NoDefaults => Pick("找不到内置订阅列表。", "Built-in subscriptions are missing.", "内蔵の購読リストが見つかりません。");
    public static string InvalidEntry(int index, string message) => Pick($"subscriptions.json 第 {index} 项无效。{message}", $"Invalid subscriptions.json entry {index}. {message}", $"subscriptions.json の {index} 番目が無効です。{message}");
    public static string DuplicateEntry(string repository) => Pick($"subscriptions.json 中的仓库 {repository} 重复。", $"Duplicate repository in subscriptions.json: {repository}", $"subscriptions.json にリポジトリ {repository} が重複しています。");
    public static string AlreadySubscribed(string repository) => Pick($"已订阅 {repository}。", $"Already subscribed to {repository}.", $"{repository} はすでに購読中です。");
    public static string SelectTarget => Pick("请至少选择一种插件格式并设置目录。", "Choose at least one format and folder.", "プラグイン形式とフォルダを 1 つ以上設定してください。");
    public static string SelectFolder(PluginFormat format) => Pick($"请为 {format} 设置安装目录。", $"Choose a folder for {format}.", $"{format} の導入フォルダを設定してください。");
    public static string SelectFormat => Pick("请至少选择一种插件格式。", "Select at least one plugin format.", "プラグイン形式を 1 つ以上選択してください。");
    public static string MissingVersion => Pick("缺少有效的插件文件名或版本号。", "Missing plugin filename or version.", "有効なプラグインファイル名またはバージョンが不足しています。");
    public static string MissingAfterInstall(string name) => Pick($"安装后未找到插件 {name}。", $"Plugin {name} was not found after installation.", $"導入後にプラグイン {name} が見つかりませんでした。");
    public static string Unknown => Pick("未知", "Unknown", "不明");
    public static string InvalidReceipt => Pick("installs.json 中的安装记录无效。", "Invalid installation record in installs.json.", "installs.json の導入記録が無効です。");
    public static string AbsolutePath => Pick("请输入完整的安装目录路径。", "Enter an absolute folder path.", "導入フォルダを絶対パスで入力してください。");
    public static string InvalidPath => Pick("安装目录路径无效。", "Invalid installation path.", "導入フォルダのパスが無効です。");
    public static string PathIsFile => Pick("安装路径指向文件，请选择目录。", "This path points to a file. Choose a folder.", "指定されたパスはファイルです。フォルダを選択してください。");
    public static string InvalidJson(string file, long line) => Pick($"{file} 格式无效，请检查第 {line} 行。", $"Invalid {file}. Check line {line}.", $"{file} の形式が無効です。{line} 行目を確認してください。");
    public static string Source => Pick("GitHub、GitLab 或 Codeberg 仓库地址", "GitHub, GitLab or Codeberg repository URL", "GitHub・GitLab・Codeberg のリポジトリ URL");
    public static string Title => Pick("AOSP · 插件管理器", "AOSP · Plugin Manager", "AOSP · プラグイン管理");
    public static string Preferences => Pick("偏好设置", "Preferences", "環境設定");
    public static string WaitToQuit => Pick("请取消任务或等待安装完成后退出。", "Cancel pending jobs or wait for installation to finish before quitting.", "処理を中止するか完了を待ってから終了してください。");
    public static string Folder(PluginFormat format) => Pick($"{format} 安装目录", $"{format} installation folder", $"{format} 導入フォルダ");
    public static string PathHelp => Pick("勾选需要安装的格式。每行填写一个完整路径，安装时会写入该格式下的所有目录。", "Select formats and enter one absolute path per line. Each format installs to all its listed folders.", "導入する形式にチェックを入れ、絶対パスを 1 行ずつ入力してください。各形式の全フォルダへ導入されます。");
    public static string Wait => Pick("请等待安装任务完成。", "Wait for installation to finish.", "導入処理の完了をお待ちください。");
    public static string Cancelled => Pick("任务已取消。", "Job cancelled.", "処理を中止しました。");
    public static string Summary(string formats, int count) => Pick(
        $"{formats}   ·   {count} 个订阅   ·   安装前请关闭音频宿主程序",
        $"{formats}   ·   Subscriptions: {count}   ·   Close your audio host before installing",
        $"{formats}   ·   購読数: {count}   ·   導入前に DAW を終了してください");
    public static string CancelProgress(int percent) => Pick($"取消 {percent}%", $"Cancel {percent}%", $"中止 {percent}%");
    public static string CancelQueue(int position) => Pick($"取消排队 ({position})", $"Cancel queued job ({position})", $"待機中止 ({position})");
    public static string Reinstall => Pick("重新安装", "Reinstall", "再導入");
    public static string Success(string files) => Pick($"已安装 {files}", $"Installed {files}", $"導入完了: {files}");
    public static string Versions(string local, string latest) => Pick($"本地 {local}    最新 {latest}", $"Local {local}    Latest {latest}", $"導入版 {local}    最新版 {latest}");
    public static string Query => Pick("正在查询…", "Looking up releases…", "リリースを確認中…");
    public static string NoPackage => Pick("没有适用于当前平台的安装包", "No compatible package for this platform", "このプラットフォーム対応のパッケージがありません");
    public static string AppUpdateBadge(string version) => Pick($"新版本 {version}", $"Update {version}", $"新版 {version}");
    public static string AppUpdateBadgeTip(string current, string latest) => Pick(
        $"当前版本 v{current}，点击查看 AOSP {latest}",
        $"Current v{current}. Click to view AOSP {latest}",
        $"現在 v{current} · クリックして AOSP {latest} を確認");
    public static string AppUpdateTitle => Pick("发现 AOSP 新版本", "AOSP update available", "AOSP の新バージョンがあります");
    public static string OpenReleasePage => Pick("前往发布页", "Open release page", "リリースページを開く");
    public static string AppUpdatePackage(string name, string size) => Pick($"\n安装包  {name}{size}", $"\nPackage  {name}{size}", $"\nパッケージ  {name}{size}");
    public static string InstallApp => Pick("更新并重启", "Update and restart", "更新して再起動");
    public static string ManualAppUpdate => Pick("请手动下载并安装新版本。", "Download and install the update manually.", "新しいバージョンを手動でダウンロードしてインストールしてください。");
    public static string AppUpdatePrompt(string current, string latest, string preview, string packageLine, bool install) =>
        AppVersionLabel(current) + "\n" + AppUpdateFound(latest) + preview + packageLine + "\n\n" +
        (install ? Pick("确认后将下载并校验安装包，覆盖当前版本并自动重启。订阅和设置将保留。",
            "AOSP will download and verify the package, replace this version and restart. Your subscriptions and settings will be kept.",
            "パッケージをダウンロードして検証し、現在のバージョンを上書きして再起動します。購読と設定は保持されます。") : ManualAppUpdate);
    public static string AppVersionLabel(string version) => $"AOSP  v{version}";
    public static string CheckingAppUpdate => Pick("正在检查 AOSP 新版本…", "Checking for AOSP updates…", "AOSP の更新を確認中…");
    public static string AppUpdateCheckFailed(string error) => Pick($"检查失败：{error}", $"Update check failed: {error}", $"確認失敗: {error}");
    public static string AppUpdateFound(string version) => Pick($"发现新版本 {version}", $"Update available: {version}", $"新バージョン {version} が利用可能");
    public static string AppUpToDate(DateTime time) => Pick($"已是最新版本  ·  上次检查 {time:HH:mm:ss}", $"Up to date  ·  Checked {time:HH:mm:ss}", $"最新バージョンです  ·  確認 {time:HH:mm:ss}");
    public static string AppUpdateIdle => Pick("将在检查插件时自动检测 AOSP 新版本", "Checks automatically with plugin updates", "プラグイン更新確認時に AOSP 本体の更新も自動確認します");
    public static string TrayAppUpdateItem(string version) => Pick($"发现 AOSP 新版本 ({version})", $"AOSP update available ({version})", $"AOSP 新バージョン ({version})");
    public static string TrayAppUpdate(string version) => Pick($"AOSP · 新版本 {version} 可用", $"AOSP · Update {version}", $"AOSP · 新版 {version} あり");
    public static string TrayAppAndPlugins(string version, int count) => Pick($"AOSP {version} · {count} 个插件可更新", $"AOSP {version} · Plugins: {count}", $"AOSP {version} · プラグイン更新 {count} 件");
    public static string AppAndPluginsUpdatesTitle => Pick("AOSP 与插件有可用更新", "AOSP and plugin updates available", "AOSP 本体とプラグインの更新があります");
    public static string AppAndPluginsUpdatesBody(string version, string plugins) => Pick(
        $"AOSP {version} 可用；插件：{plugins}",
        $"AOSP {version} available; plugins: {plugins}",
        $"AOSP {version} が利用可能。プラグイン: {plugins}");
    public static string AppUpdateBalloonBody(string version, string current) => Pick(
        $"发现 AOSP {version}（当前 v{current}），点击查看。",
        $"AOSP {version} is available (current v{current}). Click to view.",
        $"AOSP {version} が利用可能です（現在 v{current}）。クリックして確認。");
}
