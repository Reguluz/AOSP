using System.Globalization;
using Aosp.Core;
using Aosp.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

if (args is ["--native-rendering"] or ["--native-rendering", "--software"])
{
    NativeRenderingTests.Run(software: args.Contains("--software"));
    return;
}

AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions
{ UseHeadlessDrawing = false }).SetupWithoutStarting();
var root = Directory.CreateTempSubdirectory("aosp-ui-");
try
{
    var original = CultureInfo.CurrentUICulture;
    foreach (var (locale, expected) in new[] { ("zh-CN", "zh-CN"), ("zh-SG", "zh-CN"),
        ("zh-Hans", "zh-CN"), ("zh-TW", "en"), ("zh-Hant", "en"), ("ja", "ja"), ("ja-JP", "ja"), ("en-GB", "en"), ("fr-FR", "en"), ("", "en") })
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(locale);
        var folder = root.CreateSubdirectory("locale-" + locale).FullName;
        var fresh = new LibraryStore(folder, folder);
        fresh.InitializeLanguage();
        if (Labels.Language != expected) throw new Exception($"Unexpected language for {locale}");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(expected == "en" ? "zh-CN" : "fr-FR");
        new LibraryStore(folder, folder).InitializeLanguage();
        if (Labels.Language != expected) throw new Exception("Detection repeated after launch");
    }
    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
    var store = new LibraryStore(root.FullName, root.FullName);
    File.WriteAllText(store.SubscriptionsPath, "[]");
    var window = new LibraryWindow(store);
    window.Show();
    CultureInfo.CurrentUICulture = original;
    T[] Controls<T>() => window.GetVisualDescendants().OfType<T>().ToArray();
    void CheckDialogLayout()
    {
        if (Controls<TextBlock>().Any(t => t.Text?.Contains("\n\n") == true))
            throw new Exception("Render dialog paragraphs separately to avoid runaway text layout");
        window.UpdateLayout();
    }
    void CheckRepositoryLink(string label)
    {
        var link = Controls<HyperlinkButton>().Single(b => b.IsEffectivelyVisible && Equals(b.Content, label));
        if (link.NavigateUri?.AbsoluteUri != AppUpdateChecker.DefaultRepository.Url)
            throw new Exception("Settings must link to the AOSP repository");
    }
    void Click(string label)
    {
        var visible = Controls<Button>().Where(b => b.IsEffectivelyVisible);
        var target = visible.SingleOrDefault(b => Equals(b.Content, label)) ??
            visible.Single(b => Equals(Avalonia.Automation.AutomationProperties.GetName(b), label));
        target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
    Click("AOSP");
    CheckDialogLayout();
    if (Controls<HyperlinkButton>().Any(b => b.IsEffectivelyVisible && Equals(b.Content, Labels.GitHubRepository)))
        throw new Exception("Settings link visible in About");
    if (!Controls<TextBlock>().Any(t => t.Text?.Contains("每个项目均保留原有许可证") == true))
        throw new Exception("Chinese project agreement");
    Click("知道了");
    TextBox PathBox(string format) => Controls<TextBox>().Single(t => t.Watermark == $"{format} 安装目录");
    Click("设置");
    CheckRepositoryLink("GitHub 仓库");
    if (Controls<CheckBox>().Single(b => Equals(b.Content, Labels.AutoDownload)).IsChecked != true ||
        !Controls<CheckBox>().Any(b => Equals(b.Content, Labels.Login)))
        throw new Exception("Startup and native download choices");
    Controls<CheckBox>().Single(b => Equals(b.Content, Labels.AutoDownload)).IsChecked = false;
    var vst = PathBox("VST3");
    var clap = PathBox("CLAP");
    if (vst.Text != LibraryStore.DefaultDirectory || clap.Text != PluginFormat.CLAP.DefaultPath())
        throw new Exception("Default folders");
    var extra = Path.Combine(root.FullName, "second");
    vst.Text = root.FullName + Environment.NewLine + extra;
    clap.Text = Path.Combine(root.FullName, "clap");
    Controls<CheckBox>().Single(c => Equals(c.Content, "CLAP")).IsChecked = true;
    Click("保存设置");
    if (store.Targets().Length != 3 || store.Targets()[1].Directory != extra ||
        store.Targets()[2] != new InstallTarget(PluginFormat.CLAP, clap.Text!)) throw new Exception("Saved targets");
    Click("设置");
    if (store.AutoDownload || Controls<CheckBox>().Single(b => Equals(b.Content, Labels.AutoDownload)).IsChecked != false)
        throw new Exception("Manual release selection was not persisted");
    if (PathBox("VST3").Text != vst.Text || PathBox("CLAP").Text != clap.Text) throw new Exception("Reload paths");
    foreach (var box in Controls<CheckBox>()) box.IsChecked = false;
    Click("保存设置");
    if (store.Targets().Length != 3 || Controls<CheckBox>().Length == 0) throw new Exception("Reject empty selection");
    Click("取消");
    Click("设置");
    Controls<ComboBox>().Single().SelectedIndex = 1;
    Click("保存设置");
    Click("AOSP");
    CheckDialogLayout();
    var agreement = string.Join("\n", Controls<TextBlock>().Select(t => t.Text));
    if (!agreement.Contains("Each project keeps its original license.") || agreement.Contains("**")
        || agreement.Contains("简体中文") || !Controls<TextBlock>().Any(t => t.Text == Labels.Introduction))
        throw new Exception("English introduction or agreement");
    Click("OK");
    if (window.Title != "AOSP · Plugin Manager" || store.Language != "en" || store.Targets().Length != 3)
        throw new Exception("Switch language immediately without changing paths");
    window.Close();
    Labels.Use(Labels.Chinese);
    window = new LibraryWindow(new LibraryStore(root.FullName, root.FullName));
    window.Show();
    Click("Settings");
    CheckRepositoryLink("GitHub repository");
    if (Controls<ComboBox>().Single().SelectedIndex != 1) throw new Exception("Language after restart");
    Controls<ComboBox>().Single().SelectedIndex = 0;
    Click("Cancel");
    Click("Settings");
    if (Controls<ComboBox>().Single().SelectedIndex != 1) throw new Exception("Cancelled language change");
    foreach (var box in Controls<CheckBox>()) box.IsChecked = false;
    Click("Save settings");
    if (!Controls<TextBlock>().Any(t => t.Text == "Select at least one plugin format."))
        throw new Exception("English validation error");
    Click("Cancel");
    Click("Settings");
    Controls<ComboBox>().Single().SelectedIndex = 0;
    Click("Save settings");
    if (store.Language != "zh-CN" || window.Title != "AOSP · 插件管理器") throw new Exception("Switch back");
    window.Close();

    store.SavePreferences([new(PluginFormat.VST3, true, [root.FullName])], autoDownload: true);
    var updateWindow = new LibraryWindow(store, new SelfUpdateFeed(), currentVersion: "1.1.0");
    window = updateWindow;
    updateWindow.Show();
    for (int i = 0; i < 300 && !Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, "新版本 v1.2.0")); i++)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(10);
    }
    if (!Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, "新版本 v1.2.0")))
        throw new Exception("Desktop self-update badge missing");
    Click("新版本 v1.2.0");
    if (!Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, Labels.InstallApp)))
        throw new Exception("Missing automatic update action");
    CheckDialogLayout();
    if (!Controls<TextBlock>().Any(t => t.Text?.Contains("v1.2.0") == true && t.Text.Contains("1.1.0")))
        throw new Exception("Update confirmation missing versions");
    Click(Labels.Cancel);
    Click("设置");
    Controls<ComboBox>().Single().SelectedIndex = 1;
    Click("保存设置");
    if (!Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, "Update v1.2.0")))
        throw new Exception("English desktop self-update badge missing");
    Click("AOSP");
    CheckDialogLayout();
    if (!Controls<TextBlock>().Any(t => t.Text == "AOSP  v1.1.0") ||
        !Controls<TextBlock>().Any(t => t.Text == "Update available: v1.2.0"))
        throw new Exception("About view missing version or update status");
    Click("OK");
    Click("Settings");
    Controls<ComboBox>().Single().SelectedIndex = 2;
    Click("Save settings");
    if (store.Language != "ja" || window.Title != "AOSP · プラグイン管理")
        throw new Exception("Switch to Japanese failed");
    if (!Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, "新版 v1.2.0")))
        throw new Exception("Japanese desktop self-update badge missing");
    Click("AOSP");
    CheckDialogLayout();
    var jaAgreement = string.Join("\n", Controls<TextBlock>().Select(t => t.Text));
    if (!jaAgreement.Contains("各プロジェクトはそれぞれの元のライセンスを保持します") ||
        !Controls<TextBlock>().Any(t => t.Text == "新バージョン v1.2.0 が利用可能"))
        throw new Exception("Japanese agreement or update status missing");
    Click("OK");
    Click("設定");
    CheckRepositoryLink("GitHub リポジトリ");
    Controls<ComboBox>().Single().SelectedIndex = 0;
    Click("設定を保存");
    if (store.Language != "zh-CN" || window.Title != "AOSP · 插件管理器") throw new Exception("Switch back from Japanese");
    window.Close();
    File.WriteAllText(store.SubscriptionsPath, """["javelinmaxx/J-SONIC-KuoStereo","hachysu/iriscope"]""");
    store.SavePreferences([new(PluginFormat.VST3, true, [root.FullName])], autoDownload: true);
    File.WriteAllText(Path.Combine(root.FullName, "Iriscope.vst3"), "test");
    store.RecordInstall(Repository.Parse("hachysu/iriscope"), "v1.0", root.FullName, ["Iriscope.vst3"]);
    var feed = new DemoFeed();
    window = new LibraryWindow(store, feed);
    window.Show();
    void WaitFor(Func<bool> ready)
    {
        for (int i = 0; i < 300; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (ready()) return;
            Thread.Sleep(10);
        }
        throw new Exception("Timed out waiting for desktop state");
    }
    Border[] Tiles() => Controls<Border>().Where(b => b.DataContext is PluginTileState && b.Parent is Avalonia.Controls.Primitives.UniformGrid).ToArray();
    WaitFor(() => Controls<Button>().Any(b => Equals(b.Content, Labels.UpdateCount(1))));
    Click(Labels.IncompatibleCount(0));
    if (Tiles().Length != 0) throw new Exception("Compatible releases shown as unavailable");
    Click(Labels.CompatibleCount(2));
    if (Tiles().Length != 2 || Tiles()[1].DataContext is not PluginTileState { Updating: true, CanAct: true })
        throw new Exception("Expected two cards and one available update");
    void Capture(string name)
    {
        if (args is not ["--screenshots", var output]) return;
        Directory.CreateDirectory(output);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        using var bitmap = window.CaptureRenderedFrame() ?? throw new Exception("Render failed");
        bitmap.Save(Path.Combine(output, name));
    }
    window.UpdateLayout();
    var first = Tiles()[0].Bounds;
    var second = Tiles()[1].Bounds;
    if (first.Width < 380 || first.Height < 275 || first.Right > second.Left || first.Y != second.Y)
        throw new Exception($"Invalid two-column layout: {first}, {second}");
    Capture("aosp-main.png");
    var extraPlatform = OperatingSystem.IsMacOS() ? "Win" : "Mac";
    Click(extraPlatform);
    if (Tiles().Length != 1 || Tiles()[0].DataContext is not PluginTileState { Name: "Kuo Stereo" })
        throw new Exception("Filter releases by OS");
    Click(extraPlatform);
    if (Tiles().Length != 2) throw new Exception("Clear platform filter");
    Click(Labels.Settings);
    Capture("aosp-preferences.png");
    Click(Labels.Cancel);
    Click(Labels.Rows);
    window.UpdateLayout();
    if (Tiles()[0].Bounds.Bottom > Tiles()[1].Bounds.Top || Tiles()[0].Bounds.Height > 100)
        throw new Exception("List rows overlap or are too tall");
    Capture("aosp-rows.png");
    if (Tiles().Any(b => b.DataContext is not PluginTileState { Compact: true })) throw new Exception("List mode");
    Click(Labels.UpdateCount(1));
    if (Tiles().Length != 1) throw new Exception("Update filter");
    Click(Labels.Update);
    CheckDialogLayout();
    if (!Controls<TextBlock>().Any(t => t.Text?.Contains(root.FullName) == true)) throw new Exception("Install target missing");
    Click(Labels.Cancel);
    Click(Labels.Remove);
    Click(Labels.Cancel);
    if (store.LoadSubscriptions().Count != 2) throw new Exception("Cancelled unsubscribe");
    Click(Labels.AllCount(2));
    Click(Labels.Cards);
    var search = Controls<TextBox>().Single(t => t.Watermark == Labels.Search);
    search.Text = "JAVELIN";
    WaitFor(() => Tiles().Length == 1);
    if (Tiles()[0].DataContext is not PluginTileState { Name: "Kuo Stereo" }) throw new Exception("Author filter");
    search.Text = "no results";
    WaitFor(() => Tiles().Length == 0);
    Click(Labels.ViewAll);
    WaitFor(() => Tiles().Length == 2);
    Click(Labels.Install);
    CheckDialogLayout();
    Click(Labels.Confirm + Labels.Install);
    WaitFor(() => Controls<ProgressBar>().Length == 1);
    Click(Labels.Update);
    CheckDialogLayout();
    Click(Labels.Enqueue);
    WaitFor(() => Controls<ProgressBar>().Length == 2);
    Capture("aosp-queue.png");
    foreach (var tile in Tiles().Reverse())
    {
        var cancel = tile.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Labels.Cancel));
        cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
    WaitFor(() => Controls<ProgressBar>().Length == 0);
    feed.FailDownload = true;
    Click(Labels.Install);
    CheckDialogLayout();
    Click(Labels.Confirm + Labels.Install);
    WaitFor(() => Controls<Button>().Any(b => b.IsEffectivelyVisible && Equals(b.Content, Labels.Errors(1))));
    Click(Labels.Errors(1));
    if (!Controls<TextBlock>().Any(t => t.Text == Labels.TaskErrors)) throw new Exception("Error details missing");
    Click(Labels.Ok);
    Click(Labels.InstalledCount(1));
    Click(Labels.Remove);
    Click(Labels.ConfirmRemove);
    WaitFor(() => store.LoadSubscriptions().Count == 1 && Tiles().Length == 0);
    Click("＋  " + Labels.Subscribe);
    Controls<TextBox>().Single(t => t.Watermark == Labels.Source).Text = "hachysu/iriscope";
    Click(Labels.Subscribe);
    WaitFor(() => Tiles().Length == 2);
    Click(Labels.Settings);
    Controls<ComboBox>().Single().SelectedIndex = 1;
    Click(Labels.Save);
    WaitFor(() => Controls<Button>().Any(b => Equals(b.Content, "All   2")));
    Capture("aosp-main-en.png");
    Click(Labels.Settings);
    Capture("aosp-preferences-en.png");
    Click(Labels.Cancel);
    window.Close();
    window = new LibraryWindow(store, new DemoFeed { ForeignOnly = true }) { Width = 812 };
    window.Show();
    WaitFor(() => Controls<Button>().Any(b => Equals(b.Content, Labels.IncompatibleCount(1))) &&
        Controls<Button>().Any(b => Equals(b.Content, Labels.CompatibleCount(1))));
    window.UpdateLayout();
    if (Tiles().Length != 1 || Tiles()[0].DataContext is not PluginTileState { Name: "Kuo Stereo" })
        throw new Exception("Default view should show only local packages");
    var searchWidth = Controls<TextBox>().Single(t => t.Watermark == Labels.Search).Bounds.Width;
    if (searchWidth < 80)
        throw new Exception($"Search too narrow: {searchWidth} at window width {window.Bounds.Width}");
    Click(Labels.IncompatibleCount(1));
    if (Tiles().Length != 1 || Tiles()[0].DataContext is not PluginTileState foreign ||
        foreign.Name != "Iriscope" || foreign.State != Labels.NotAvailable || foreign.Action != Labels.ViewRelease)
        throw new Exception("Foreign package missing or installable");
    Click(Labels.AllCount(2));
    if (Tiles().Length != 2) throw new Exception("All subscriptions should remain accessible");
    window.Close();
    // Use the bundled subscriptions to cover the full suite next to a standalone plugin.
    File.Delete(store.SubscriptionsPath);
    File.WriteAllText(Path.Combine(root.FullName, "Kuo Velvet.vst3"), "test");
    store.RecordInstall(Repository.Parse("javelinmaxx/J-SONIC-KuoVelvet"), "0.8.4", root.FullName, ["Kuo Velvet.vst3"]);
    window = new LibraryWindow(store, new DemoFeed());
    window.Show();
    bool SuiteReady() => Tiles().Length == 2 && Tiles()[0].DataContext is PluginTileState
        { Suite.Members.Count: 13, CanAct: true } && Tiles()[1].DataContext is PluginTileState { Name: "Iriscope", CanAct: true };
    WaitFor(SuiteReady);
    WaitFor(() => Tiles()[0].DataContext is PluginTileState { Updating: true, Suite.UpdateCount: 1 });
    if (!Controls<Button>().Any(b => Equals(b.Content, Labels.UpdateCount(2))))
        throw new Exception("Expected one suite and one standalone update");
    Capture("suite-card.png");
    Click(Labels.Expand);
    var checks = Controls<CheckBox>();
    var review = Controls<Button>().Single(b => Equals(b.Content, Labels.ReviewSelected));
    if (checks.Length != 13 || review.IsEnabled || checks.Any(c => c.IsChecked == true))
        throw new Exception("Expected 13 unselected suite members");
    if (!Equals(checks[0].Content, "Kuo Velvet") ||
        !Controls<TextBlock>().Any(t => t.Text == "0.8.4 → 0.8.5"))
        throw new Exception("Expected outdated member first with version change");
    checks[0].IsChecked = true;
    Capture("suite-checklist.png");
    Click(Labels.ReviewSelected);
    if (!Controls<Button>().Any(b => Equals(b.Content, Labels.UpdateSelected)))
        throw new Exception("Expected update-only confirmation");
    Click(Labels.Cancel);
    Click(Labels.Expand);
    checks = Controls<CheckBox>();
    review = Controls<Button>().Single(b => Equals(b.Content, Labels.ReviewSelected));
    checks[0].IsChecked = checks[1].IsChecked = checks[2].IsChecked = true;
    checks[2].IsChecked = false;
    if (!review.IsEnabled) throw new Exception("Review disabled");
    Click(Labels.ReviewSelected);
    CheckDialogLayout();
    string prompt = string.Join("\n", Controls<TextBlock>().Select(t => t.Text));
    if (!prompt.Contains("ANG Vocal Tuner") || !prompt.Contains("Kuo Velvet") || prompt.Contains("Kuo Stereo") ||
        !prompt.Contains(root.FullName)) throw new Exception("Incorrect suite confirmation");
    Click(Labels.InstallSelected);
    WaitFor(() => Controls<ProgressBar>().Length == 2);
    var transfers = Tiles().Where(b => b.DataContext is PluginTileState { Busy: true }).ToArray();
    if (!transfers.Select(b => ((PluginTileState)b.DataContext!).Name).SequenceEqual(["ANG Vocal Tuner", "Kuo Velvet"]))
        throw new Exception("Wrong suite members queued");
    foreach (var view in transfers.Reverse())
    {
        var stop = view.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Labels.Cancel));
        stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
    WaitFor(SuiteReady);
    Click(Labels.Rows);
    Click(Labels.Expand);
    Click(Labels.Cancel);
    search = Controls<TextBox>().Single(t => t.Watermark == Labels.Search);
    search.Text = "Kuo";
    WaitFor(() => Tiles().Length == 2 && Tiles().All(t => t.DataContext is PluginTileState { Suite: null }));
    search.Text = "";
    WaitFor(SuiteReady);
    window.Close();

    var uninstallRoot = root.CreateSubdirectory("uninstall");
    var currentFolder = uninstallRoot.CreateSubdirectory("current").FullName;
    var previousFolder = uninstallRoot.CreateSubdirectory("previous").FullName;
    var uninstallStore = new LibraryStore(uninstallRoot.FullName, uninstallRoot.FullName);
    File.WriteAllText(uninstallStore.SubscriptionsPath, """["hachysu/iriscope"]""");
    uninstallStore.SavePreferences([new(PluginFormat.VST3, true, [currentFolder])], Labels.Chinese, autoDownload: true);
    var repository = Repository.Parse("hachysu/iriscope");
    var installedPaths = new[] { currentFolder, previousFolder }.Select(folder => Path.Combine(folder, "Iriscope.vst3")).ToArray();
    foreach (var path in installedPaths)
    {
        File.WriteAllText(path, "installed plugin fixture");
        uninstallStore.RecordInstall(repository, "v1.1", Path.GetDirectoryName(path)!, [Path.GetFileName(path)]);
    }
    var uninstallFeed = new DemoFeed();
    window = new LibraryWindow(uninstallStore, uninstallFeed);
    window.Show();
    WaitFor(() => Tiles().Length == 1 && Tiles()[0].DataContext is PluginTileState { Current: true, CanAct: false, CanUninstall: true });
    void OpenUninstall()
    {
        var button = Controls<Button>().Single(b => b.IsEffectivelyVisible &&
            Avalonia.Automation.AutomationProperties.GetName(b) == Labels.Uninstall);
        if (!button.IsEnabled) throw new Exception("Uninstall must be enabled for installed plugins");
        // A second click while preparing must not skip the confirmation or start another operation.
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(() => Controls<TextBlock>().Any(t => t.Text == Labels.UninstallConfirm("Iriscope")));
        CheckDialogLayout();
        var text = string.Join("\n", Controls<TextBlock>().Select(t => t.Text));
        if (installedPaths.Any(path => !text.Contains(path)) || !text.Contains(Labels.UninstallInfo))
            throw new Exception("Uninstall confirmation must include every current and historical installation path");
        if (installedPaths.Any(path => !File.Exists(path))) throw new Exception("Uninstall ran before confirmation");
    }
    OpenUninstall();
    Click(Labels.Cancel);
    if (installedPaths.Any(path => !File.Exists(path)) || uninstallStore.LoadSubscriptions().Count != 1)
        throw new Exception("Cancelled uninstall changed installed files or subscriptions");
    Click(Labels.Settings);
    Controls<ComboBox>().Single().SelectedIndex = 1;
    Controls<CheckBox>().Single(c => Equals(c.Content, Labels.AutoDownload)).IsChecked = false;
    Click(Labels.Save);
    WaitFor(() => Tiles()[0].DataContext is PluginTileState { Supported: false, CanUninstall: true });
    if (Labels.Language != Labels.English) throw new Exception("Uninstall language did not change to English");
    OpenUninstall();
    Click(Labels.Cancel);
    Click(Labels.InstalledCount(1));
    uninstallFeed.FailLookup = true;
    Click(Labels.Settings);
    Controls<ComboBox>().Single().SelectedIndex = 2;
    Click(Labels.Save);
    WaitFor(() => Tiles()[0].DataContext is PluginTileState { Plugin.Error: not null, CanUninstall: true });
    if (Labels.Language != Labels.Japanese) throw new Exception("Uninstall language did not change to Japanese");
    OpenUninstall();
    Click(Labels.Uninstall);
    WaitFor(() => Tiles().Length == 0 && Controls<Button>().Any(b => Equals(b.Content, Labels.InstalledCount(0))));
    if (installedPaths.Any(File.Exists) || uninstallStore.LoadSubscriptions().Single() != repository ||
        uninstallStore.GetLocalVersion(repository, currentFolder) != null ||
        uninstallStore.GetLocalVersion(repository, previousFolder) != null)
        throw new Exception("Uninstall must delete the approved files and receipts while retaining the subscription");
    Click(Labels.AllCount(1));
    WaitFor(() => Tiles().Length == 1 && Tiles()[0].DataContext is PluginTileState { Plugin.LocalVersion: null, CanUninstall: false });
    uninstallFeed.FailLookup = false;
    Click(Labels.Settings);
    Controls<CheckBox>().Single(c => Equals(c.Content, Labels.AutoDownload)).IsChecked = true;
    Click(Labels.Save);
    WaitFor(() => Tiles()[0].DataContext is PluginTileState tile && tile.CanAct && tile.Action == Labels.Install);
    window.Close();
    Console.WriteLine("PASS DesktopTests");
}
finally { root.Delete(true); }

sealed class SelfUpdateFeed : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith(".atom"))
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotModified));
        var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var suffix = OperatingSystem.IsWindows() ? "win-x64.zip" : OperatingSystem.IsMacOS()
            ? $"macos-{arch}.zip" : $"linux-{arch}.tar.gz";
        var asset = new { name = "AOSP-v1.2.0-" + suffix, size = 30000000, digest = "sha256:" + new string('a', 64) };
        var data = new[] { new { tag_name = "v1.2.0", assets = new[] { asset } } };
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(data))
        });
    }
}

sealed class DemoFeed : HttpMessageHandler
{
    public bool ForeignOnly { get; init; }
    public bool FailDownload { get; set; }
    public bool FailLookup { get; set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith(".atom"))
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotModified));
        if (request.RequestUri.AbsolutePath.Contains("/releases/download/"))
            return FailDownload ? Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)) : HoldDownload(token);
        if (FailLookup)
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
        bool suite = request.RequestUri.Segments[^2].TrimEnd('/').StartsWith("J-SONIC-");
        var platform = OperatingSystem.IsMacOS() ? "macos-universal" : OperatingSystem.IsWindows() ? "win-x64" : "linux";
        if (ForeignOnly && !suite) platform = OperatingSystem.IsWindows() ? "macos-universal" : "win-x64";
        var version = suite ? "0.8.5" : "v1.1";
        var size = suite ? 2668158 : 4576256;
        var extra = suite ? (OperatingSystem.IsMacOS() ? """,{"name":"Demo-win-x64.zip"}""" : """,{"name":"Demo-macOS.zip"}""") : "";
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent($$$"""[{"tag_name":"{{{version}}}","assets":[{"name":"Demo-{{{platform}}}-VST3.zip","size":{{{size}}}}{{{extra}}}]}]""")
        });
    }

    private static async Task<HttpResponseMessage> HoldDownload(CancellationToken token)
    {
        await Task.Delay(Timeout.Infinite, token);
        throw new InvalidOperationException();
    }
}
