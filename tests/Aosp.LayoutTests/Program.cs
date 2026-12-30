using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Aosp.Core;

namespace Aosp.LayoutTests;

// Measure and render the application's XAML in memory with deterministic data. No window,
// tray, startup registration, network, installed plug-in directory or user settings are used.
internal static class Program
{
    private sealed class LayoutApp : App
    {
        // Pump only the test dispatcher. Do not activate the launcher or its tray instance.
        protected override void OnStartup(StartupEventArgs e) { }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        var root = Directory.CreateTempSubdirectory("AOSP-layout-");
        try
        {
            CrashReportTests.Run(root.FullName).GetAwaiter().GetResult();
            var app = new LayoutApp
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown,
                Resources = new ResourceDictionary { Source = new Uri("/AOSP;component/Theme.xaml", UriKind.Relative) }
            };
            var store = new LibraryStore(root.FullName, root.FullName) { InstallDirectory = root.FullName };
            File.WriteAllText(store.SubscriptionsPath, """["javelinmaxx/J-SONIC-KuoStereo","hachysu/iriscope"]""");
            store.SavePreferences(store.Preferences(), Labels.Chinese);
            static PluginRelease Demo(Repository repo)
            {
                bool stereo = repo.Name == "J-SONIC-KuoStereo";
                var asset = new ReleaseAsset(stereo ? "J-Sonic-KuoStereo-0.8.5-Windows-x64-VST3.zip" : "Iriscope.vst3",
                    repo.Url, stereo ? 2668158 : 4576256, null);
                return new PluginRelease(stereo ? "0.8.5" : "v1.1", repo.Url, false, asset, null)
                {
                    Platforms = stereo ? ReleasePlatform.Win | ReleasePlatform.Mac : ReleasePlatform.Win
                };
            }
            var offline = false;
            app.Configure(store, (_, repo, _) =>
            {
                if (repo == AppUpdateChecker.DefaultRepository)
                {
                    var appAsset = new ReleaseAsset("AOSP-v1.2.0-win-x64.zip", repo.Url + "/releases/download/v1.2.0/AOSP-v1.2.0-win-x64.zip", 30_408_704, "sha256:" + new string('a', 64));
                    return Task.FromResult(new PluginRelease("v1.2.0", repo.Url + "/releases/tag/v1.2.0", false, appAsset, null));
                }
                if (offline) throw new HttpRequestException("Offline test fixture");
                return Task.FromResult(Demo(repo));
            }, currentVersion: "1.1.0");
            Task.Run(() => app.Library.CheckAsync(default)).GetAwaiter().GetResult();
            var window = new MainWindow(app);
            window.Render();
            if (window.AppUpdateButton.Visibility != Visibility.Collapsed)
                throw new Exception("App update badge should be hidden before check");
            Task.Run(() => app.AppUpdate.CheckAsync(default)).GetAwaiter().GetResult();
            window.Render();
            if (window.AppUpdateButton.Visibility != Visibility.Visible || window.AppUpdateBadgeText.Text != "新版本 v1.2.0")
                throw new Exception("App update badge missing after update check");
            CheckLayout(window, 1000, 525, "cards", args);
            window.Unavailable.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.Items.Items.Count != 0 || window.EmptyText.Text != Labels.NoUnavailable)
                throw new Exception("Unavailable filter should exclude both Windows packages");
            window.Available.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.Items.Items.Count != 2) throw new Exception("Available filter");
            window.Mac.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.Items.Items.Count != 1 || window.Items.Items[0] is not PluginTile { Name: "Kuo Stereo", Platforms: "Win · Mac" })
                throw new Exception("Platform filter or display names");
            window.Mac.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.Items.Items.Count != 2) throw new Exception("Reset platform filter");
            window.SettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.SettingsPanel.Visibility != Visibility.Visible || window.AutoDownload.IsChecked != true ||
                !Equals(window.StartAtLogin.Content, Labels.Login)) throw new Exception("Missing download and login options");
            if (window.SettingsActions.Visibility != Visibility.Visible ||
                window.RepositoryLink.NavigateUri?.AbsoluteUri != AppUpdateChecker.DefaultRepository.Url)
                throw new Exception("Settings must link to the AOSP repository");
            window.AutoDownload.IsChecked = false;
            window.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!store.AutoDownload) throw new Exception("Cancel must not change download preferences");
            window.ShowAppUpdateDialog();
            if (window.SettingsActions.Visibility != Visibility.Collapsed)
                throw new Exception("Settings actions visible in app update dialog");
            if (window.Overlay.Visibility != Visibility.Visible || window.DialogTitle.Text != Labels.AppUpdateTitle ||
                !window.Message.Text.Contains("AOSP-v1.2.0-win-x64.zip") || !Equals(window.AcceptButton.Content, Labels.InstallApp))
                throw new Exception("App update dialog content mismatch");
            window.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.Overlay.Visibility != Visibility.Collapsed)
                throw new Exception("App update dialog did not dismiss");
            window.AboutButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!window.Message.Text.Contains(Labels.Introduction) || !window.Message.Text.Contains("每个项目均保留原有许可证"))
                throw new Exception("Missing AOSP introduction or agreement");
            window.AcceptButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Labels.Use(Labels.Japanese);
            window.ApplyLanguage();
            window.Render();
            if (window.AppUpdateButton.Visibility != Visibility.Visible || window.AppUpdateBadgeText.Text != "新版 v1.2.0")
                throw new Exception("Japanese app update badge mismatch");
            window.AboutButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!window.Message.Text.Contains("各プロジェクトはそれぞれの元のライセンスを保持します"))
                throw new Exception("Missing Japanese agreement");
            window.AcceptButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Labels.Use(Labels.Chinese);
            window.ApplyLanguage();
            window.Render();

            var iris = app.Library.Plugins[1];
            File.WriteAllText(Path.Combine(root.FullName, "Iriscope.vst3"), "test");
            store.RecordInstall(iris.Repository, "v1.0", root.FullName, ["Iriscope.vst3"]);
            Task.Run(() => app.Library.CheckAsync(default)).GetAwaiter().GetResult();
            if (args is ["--screenshots", var output])
            {
                app.Configure(store, (_, repo, _) =>
                {
                    if (repo == AppUpdateChecker.DefaultRepository)
                        return Task.FromResult(new PluginRelease("v1.2.1", repo.Url + "/releases/tag/v1.2.1", false, null, null));
                    return Task.FromResult(Demo(repo));
                }, currentVersion: "1.2.1");
                Task.Run(() => Task.WhenAll(app.Library.CheckAsync(default), app.AppUpdate.CheckAsync(default))).GetAwaiter().GetResult();
                var shot = new MainWindow(app);
                foreach (var (lang, fileName) in new[]
                {
                    (Labels.Chinese, "aosp-main"),
                    (Labels.English, "aosp-main-en"),
                    (Labels.Japanese, "aosp-main-ja")
                })
                {
                    Labels.Use(lang);
                    shot.ApplyLanguage();
                    shot.Render();
                    shot.PathText.Text = LibraryStore.DefaultDirectory;
                    CheckLayout(shot, 1000, 525, fileName, [output]);
                    if (lang == Labels.Japanese) continue;
                    shot.SettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    foreach (var field in shot.FormatRows.Children.OfType<TextBox>().Zip(PluginFormats.Supported))
                        field.First.Text = field.Second == PluginFormat.CLAP
                            ? @"C:\Users\Music\AppData\Local\Programs\Common\CLAP" : field.Second.DefaultPath();
                    CheckLayout(shot, 1000, 525, fileName.Replace("-main", "-preferences"), [output]);
                    shot.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                Labels.Use(Labels.Chinese);
                Console.WriteLine("PASS 3-language screenshots");
                return;
            }
            window.SetCompact(true);
            CheckLayout(window, 812, 460, "rows", args);
            if (window.Items.Items[1] is not PluginTile { Updating: true, CanAct: true, Action: "更新" })
                throw new Exception("Incorrect update state");
            window.SetCompact(false);
            CheckLayout(window, 812, 460, "small", args);
            var frame = new DispatcherFrame();
            var test = Dispatcher.CurrentDispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await CheckQueue(app.Library, window, args);
                    await CheckUninstall(app, window, store, root, args, value => offline = value);
                }
                finally { frame.Continue = false; }
            }).Task.Unwrap();
            Dispatcher.PushFrame(frame);
            test.GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(root.FullName, "Kuo Stereo.vst3"), "test");
            store.RecordInstall(Repository.Parse("javelinmaxx/J-SONIC-KuoStereo"), "0.8.4", root.FullName, ["Kuo Stereo.vst3"]);
            File.WriteAllText(store.SubscriptionsPath, """["javelinmaxx/J-SONIC-KuoVelvet","javelinmaxx/J-SONIC-KuoStereo"]""");
            Task.Run(() => app.Library.CheckAsync(default)).GetAwaiter().GetResult();
            window.Render();
            if (window.Items.Items.Count != 1 || window.Items.Items[0] is not PluginTile { IsSuiteCard: true, Updating: true })
                throw new Exception("Expected one suite card");
            window.Frame.Measure(new Size(812, 460));
            window.Frame.Arrange(new Rect(0, 0, 812, 460));
            window.Frame.UpdateLayout();
            Buttons(window.Items).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == Labels.Expand)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var checks = window.SuitePanel.Children.OfType<DockPanel>().SelectMany(row => row.Children.OfType<CheckBox>()).ToArray();
            if (checks.Length != 2 || window.AcceptButton.IsEnabled) throw new Exception("Suite checklist");
            checks[0].IsChecked = true;
            checks[0].RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            window.AcceptButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!Equals(window.AcceptButton.Content, Labels.UpdateSelected) || !window.Message.Text.Contains("0.8.4 → 0.8.5") ||
                !window.Message.Text.Contains("Kuo Stereo") || window.Message.Text.Contains("Kuo Velvet"))
                throw new Exception("Wrong suite selection");
            Console.WriteLine("PASS WPF layout, update, queue, cancel and uninstall controls");
        }
        finally { root.Delete(true); }
    }

    private sealed class PartialStream() : MemoryStream(new byte[2_000_000])
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (Position == Length) await Task.Delay(Timeout.Infinite, token);
            return await base.ReadAsync(buffer, token);
        }
    }

    private sealed class HoldDownload : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new PartialStream()) });
    }

    private static async Task CheckQueue(PluginLibrary library, MainWindow window, string[] args)
    {
        using var http = new HttpClient(new HoldDownload());
        var installer = new PluginInstaller(http);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var suite = (PluginTile)window.Items.Items[0];
        var iris = (PluginTile)window.Items.Items[1];
        Task<string[]> Start(PluginTile tile) =>
            library.InstallAsync(installer, tile.Plugin, tile.Plugin.Release!, library.Directory, timeout.Token);
        var update = Start(iris);
        while (library.Percent < 35 && !update.IsCompleted) await Task.Delay(10, timeout.Token);
        if (!suite.CanAct || !iris.CanCancel || !iris.Active || iris.Percent < 35)
            throw new Exception("Downloading an update blocked an unrelated installation.");
        var install = Start(suite);
        window.Render();
        if (suite.QueuePosition != 1 || !suite.CanCancel) throw new Exception("Missing queued controls");
        CheckLayout(window, 1000, 525, "queue", args);
        window.SetCompact(true);
        CheckLayout(window, 812, 460, "queue-list", args);
        foreach (var (tile, task) in new[] { (suite, install), (iris, update) })
        {
            var button = Buttons(window.Items).Single(b => b.DataContext == tile && b.Content is "取消");
            if (!button.IsEnabled) throw new Exception("Cancellation disabled");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            try { await task; throw new Exception("Expected cancellation"); }
            catch (OperationCanceledException) when (!timeout.IsCancellationRequested) { }
            window.Render();
            if (tile.Busy || !tile.CanAct || tile.InstallError != null) throw new Exception("Tile stuck after cancellation");
        }
        if (library.HasPendingInstalls || !iris.Updating) throw new Exception("Canceled update changed the local version");
    }

    private static async Task CheckUninstall(App app, MainWindow window, LibraryStore store, DirectoryInfo root,
        string[] args, Action<bool> offline)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var repository = Repository.Parse("hachysu/iriscope");
        var previous = root.CreateSubdirectory("previous-install").FullName;
        var installedPaths = new[] { root.FullName, previous }.Select(folder => Path.Combine(folder, "Iriscope.vst3")).ToArray();
        foreach (var path in installedPaths)
        {
            File.WriteAllText(path, "installed plugin fixture");
            store.RecordInstall(repository, "v1.1", Path.GetDirectoryName(path)!, [Path.GetFileName(path)]);
        }
        await app.Library.CheckAsync(timeout.Token);
        window.Render();
        PluginTile Iris() => window.Items.Items.Cast<PluginTile>().Single(t => t.Plugin.Repository == repository);
        if (Iris() is not { Current: true, CanAct: false, CanUninstall: true })
            throw new Exception("A current plugin must still support uninstall");
        async Task WaitFor(Func<bool> ready)
        {
            while (true)
            {
                window.Render();
                window.Frame.UpdateLayout();
                if (ready()) return;
                await Task.Delay(10, timeout.Token);
            }
        }
        async Task OpenUninstall()
        {
            // Filtering replaces item containers. Let WPF realize their templates
            // before looking up the next user action in the visual tree.
            await WaitFor(() => Buttons(window.Items).Any(b => b.Visibility == Visibility.Visible &&
                System.Windows.Automation.AutomationProperties.GetName(b) == Labels.Uninstall));
            var button = Buttons(window.Items).Single(b => b.Visibility == Visibility.Visible &&
                System.Windows.Automation.AutomationProperties.GetName(b) == Labels.Uninstall);
            if (!button.IsEnabled) throw new Exception("Installed plugin uninstall button is disabled");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => window.Overlay.Visibility == Visibility.Visible &&
                Equals(window.AcceptButton.Content, Labels.Uninstall));
            if (installedPaths.Any(path => !window.Message.Text.Contains(path)) ||
                !window.Message.Text.Contains(Labels.UninstallInfo) || installedPaths.Any(path => !File.Exists(path)))
                throw new Exception("Uninstall confirmation must list all paths without deleting files");
        }
        await OpenUninstall();
        window.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (installedPaths.Any(path => !File.Exists(path)) || store.LoadSubscriptions().Count != 2)
            throw new Exception("Canceling uninstall changed installed files or subscriptions");

        store.SavePreferences(store.Preferences(), Labels.English, autoDownload: false);
        Labels.Use(Labels.English);
        window.ApplyLanguage();
        await app.Library.CheckAsync(timeout.Token);
        window.Render();
        CheckLayout(window, 812, 460, "uninstall-manual-en", args);
        if (Iris() is not { Supported: false, CanUninstall: true })
            throw new Exception("Manual download mode must allow uninstall");
        await OpenUninstall();
        window.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        window.All.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        offline(true);
        Labels.Use(Labels.Japanese);
        window.ApplyLanguage();
        await app.Library.CheckAsync(timeout.Token);
        window.Render();
        CheckLayout(window, 812, 460, "uninstall-offline-ja", args);
        if (Iris() is not { Plugin.Error: not null, CanUninstall: true })
            throw new Exception("Offline release checks must not prevent uninstall");
        window.Installed.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await OpenUninstall();
        window.AcceptButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !app.Library.HasPendingInstalls && !app.Library.Checking && window.Items.Items.Count == 0 &&
            Equals(window.Installed.Content, Labels.InstalledCount(0)));
        if (installedPaths.Any(File.Exists) || store.LoadSubscriptions().Count != 2 ||
            !store.LoadSubscriptions().Contains(repository) ||
            store.GetLocalVersion(repository, root.FullName) != null || store.GetLocalVersion(repository, previous) != null)
            throw new Exception("Uninstall did not remove the files and receipts while retaining subscriptions");

        window.All.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Iris().CanUninstall) throw new Exception("Uninstalled plugin still has an uninstall action");
        offline(false);
        store.SavePreferences(store.Preferences(), Labels.Chinese, autoDownload: true);
        Labels.Use(Labels.Chinese);
        window.ApplyLanguage();
        await app.Library.CheckAsync(timeout.Token);
        window.Render();
        if (!Iris().CanAct || Iris().Action != Labels.Install)
            throw new Exception("Uninstalled plugin cannot be installed again");
    }

    private static IEnumerable<Button> Buttons(DependencyObject parent)
    {
        if (parent is Button button) yield return button;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in Buttons(VisualTreeHelper.GetChild(parent, i))) yield return child;
    }

    private static void CheckLayout(MainWindow window, int width, int height, string name, string[] args)
    {
        var frame = window.Frame;
        frame.Measure(new Size(width, height));
        frame.Arrange(new Rect(0, 0, width, height));
        frame.UpdateLayout();
        if (window.Search.ActualWidth < 80)
            throw new Exception($"Search too narrow: {window.Search.ActualWidth} in {name}");
        if (window.Items.Items.Count != 2 || !window.Items.HasItems || window.Items.ActualHeight < 100)
            throw new Exception($"Missing layout for {name}.");
        if (args is [var destination])
        {
            Directory.CreateDirectory(destination);
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            image.Render(frame);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var output = File.Create(Path.Combine(destination, name + ".png"));
            encoder.Save(output);
        }
    }
}
