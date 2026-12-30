using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Aosp.Core;

namespace Aosp.Desktop;

public sealed partial class LibraryWindow
{
    private Control? overlay;
    private IInputElement? previous;
    private Action? updateSection;

    private static StackPanel DialogText(string text)
    {
        // Blank lines inside a wrapped Avalonia TextBlock can exhaust memory during layout.
        var body = new StackPanel { Spacing = 14 };
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
            body.Children.Add(Text(paragraph, 14, wrap: true));
        return body;
    }

    private Button? Dialog(string title, Control body, string accept, Action? confirm = null, bool preferences = false)
    {
        if (overlay != null) return null;
        previous = FocusManager?.GetFocusedElement();
        var error = Text("", 13, Warning, true);
        error.IsVisible = false;
        var close = Symbol("×", Labels.Cancel, Dismiss, true);
        var heading = Text(title, 18);
        heading.FontWeight = FontWeight.SemiBold;
        var header = Rule(Columns("*,Auto", heading, close), new(0, 2, 0, 0), new(22, 0, 10, 0));
        header.Background = Brush.Parse("#192232");
        header.BorderBrush = Blue;
        header.Height = 55;
        var ok = ButtonFor(accept, () =>
        {
            try
            {
                var current = overlay;
                confirm?.Invoke();
                if (current == overlay) Dismiss();
            }
            catch (Exception ex) { error.Text = ex.Message; error.IsVisible = true; }
        }, accent: true);
        ok.MinWidth = 92;
        ok.IsDefault = true;
        var cancel = ButtonFor(Labels.Cancel, Dismiss);
        cancel.MinWidth = 78;
        cancel.Margin = new(0, 0, 10, 0);
        cancel.IsVisible = confirm != null;
        var quit = ButtonFor(Labels.Quit, () => { Dismiss(); Quit(); }, true);
        var repository = new HyperlinkButton
        {
            Content = Labels.GitHubRepository,
            NavigateUri = new Uri(appUpdate.Repository.Url),
            Foreground = Link,
            Margin = new(16, 0, 0, 0),
            Padding = new(0),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(repository, appUpdate.Repository.Url);
        var settingsActions = Row(quit, repository);
        settingsActions.IsVisible = preferences;
        var footer = Rule(Columns("*,Auto,Auto", settingsActions, cancel, ok), new(0, 1, 0, 0), new(18, 13, 22, 14));
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        var content = new StackPanel { Margin = new(22, 18), Spacing = 12, Children = { body, error } };
        var panel = new DockPanel { Children = { header, footer, new ScrollViewer { Content = content } } };
        var box = new Border
        {
            Width = 532,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brush.Parse("#17191E"),
            BorderThickness = new(1),
            BorderBrush = Brush.Parse("#424754"),
            CornerRadius = new(3),
            Child = panel
        };
        overlay = new Grid { Margin = new(0, 52, 0, 0), Background = Brush.Parse("#A6000000"), Children = { box } };
        KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
        root.Children.Add(overlay);
        main.IsHitTestVisible = false;
        (confirm != null && !preferences ? cancel : ok).Focus();
        return ok;
    }

    private void Dismiss()
    {
        if (overlay == null) return;
        updating?.Cancel();
        root.Children.Remove(overlay);
        overlay = null;
        updateSection = null;
        main.IsHitTestVisible = true;
        previous?.Focus();
        previous = null;
    }

    private void Info(string title, string text) => Dialog(title, DialogText(text), Labels.Ok);

    private void Subscribe()
    {
        var input = new TextBox { Watermark = Labels.Source };
        Dialog(Labels.Subscribe, new StackPanel
        {
            Spacing = 9,
            Children =
        {
            Text(Labels.Repository),input,Text(Labels.SupportedHosts,12,Dim,true),Text(Labels.Example,12,Dim,true)
        }
        }, Labels.Subscribe, () =>
        {
            store.Add(Repository.Parse(input.Text ?? ""));
            platform = ReleasePlatform.Unknown;
            search.Clear();
            selected = all;
            _ = Refresh();
            scroll.ScrollToEnd();
        });
        input.Focus();
    }

    private void Remove(DesktopTile tile)
    {
        Dialog(Labels.Remove, Text(Labels.RemovePrompt(tile.Plugin.Repository.Key), 14, wrap: true), Labels.ConfirmRemove, () =>
        {
            if (tile.Busy) throw new InvalidOperationException(Labels.RemoveBusy);
            store.Remove(tile.Plugin.Repository);
            _ = Refresh();
        });
    }

    private void EditJson()
    {
        try
        {
            if (OperatingSystem.IsMacOS())
                Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-t", store.SubscriptionsPath } });
            else Process.Start(new ProcessStartInfo(store.SubscriptionsPath) { UseShellExecute = true });
        }
        catch (Exception ex) { Info(Labels.FileFailed, ex.Message); }
    }

    private void Open(string url)
    {
        try
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https") throw new InvalidDataException(Labels.BadUrl);
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (overlay == null) { Info(Labels.OpenFailed, ex.Message); }
    }

    private void ShowUpdate()
    {
        if (!appUpdate.HasUpdate || appUpdate.LatestRelease is not { } release) return;
        var package = release.Asset is { } asset
            ? Labels.AppUpdatePackage(asset.Name, asset.Size > 0 ? $"  ·  {asset.Size / 1048576d:0.#} MB" : "") : "";
        var auto = library.AutoDownload;
        var install = auto && AppUpdater.CanInstall(release.Asset);
        var prompt = Labels.AppUpdatePrompt(appUpdate.CurrentVersion, release.Version, release.Prerelease ? $"  ({Labels.Prerelease})" : "", package, install);
        Action accept = install ? () => _ = InstallUpdate(release) : () => Open(release.AppUpdateUrl(auto));
        Dialog(Labels.AppUpdateTitle, DialogText(prompt), release.AppUpdateAction(auto), accept);
    }

    private CancellationTokenSource? updating;

    private async Task InstallUpdate(PluginRelease release)
    {
        if (updating != null) return;
        Dismiss();
        if (library.HasPendingInstalls) { Info(Labels.Busy, Labels.Pending); return; }
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        updating = cancel;
        Dialog(Labels.AppUpdateTitle, DialogText(Labels.DownloadState), Labels.Cancel);
        try
        {
            await AppUpdater.InstallAsync(http, release.Asset!, cancel.Token);
            Quit();
        }
        catch (Exception ex)
        {
            if (cancel.IsCancellationRequested) return;
            Dismiss();
            var message = ex.Message + "\n\n" + Labels.ManualAppUpdate;
            Dialog(Labels.AppUpdateTitle, DialogText(message), Labels.OpenReleasePage, () => Open(release.Url));
        }
        finally { updating = null; }
    }

    private Control VersionSection(bool allowCheck)
    {
        var version = Text(Labels.AppVersionLabel(appUpdate.CurrentVersion));
        var info = Text("", 12, Dim, true);
        var download = ButtonFor(Labels.OpenReleasePage, () =>
        {
            if (!appUpdate.HasUpdate) return;
            Dismiss();
            ShowUpdate();
        }, accent: true);
        var checkApp = ButtonFor(Labels.Check, () => _ = appUpdate.CheckAsync(lifetime.Token, true));
        checkApp.IsVisible = allowCheck;
        checkApp.Margin = new(8, 0, 0, 0);
        updateSection = () =>
        {
            checkApp.IsEnabled = !appUpdate.Checking;
            checkApp.Content = appUpdate.Checking ? Labels.Checking : Labels.Check;
            download.IsVisible = appUpdate.HasUpdate;
            download.Content = Labels.Update;
            info.Foreground = appUpdate.Error != null ? Warning : appUpdate.HasUpdate ? Link : Dim;
            info.Text = appUpdate.Checking ? Labels.CheckingAppUpdate
                : appUpdate.Error != null ? Labels.AppUpdateCheckFailed(appUpdate.Error)
                : appUpdate.HasUpdate && appUpdate.LatestRelease is { } latest ? Labels.AppUpdateFound(latest.Version)
                : appUpdate.LastCheck is { } at ? Labels.AppUpToDate(at) : Labels.AppUpdateIdle;
        };
        updateSection();
        return Columns("*,Auto,Auto", new StackPanel { Spacing = 4, Children = { version, info } }, download, checkApp);
    }

    private void ShowAbout()
    {
        var body = new StackPanel
        {
            Spacing = 16,
            Children =
            { VersionSection(false), Text(Labels.Introduction,14,Link,true), DialogText(ProjectAgreement.Text) }
        };
        Dialog(Labels.About, body, Labels.Ok);
    }

    private void Preferences()
    {
        try { SettingsDialog(); }
        catch (Exception ex) { Info(Labels.SettingsFailed, ex.Message); }
    }

    private void SettingsDialog()
    {
        var fields = new List<Func<FormatPreference>>();
        var language = new ComboBox { ItemsSource = Labels.Languages, SelectedIndex = Labels.LanguageIndex, Width = 150 };
        var originalStartup = LoginStartup.Enabled;
        var startup = new CheckBox { Content = Labels.Login, IsChecked = originalStartup };
        var autoDownload = new CheckBox { Content = Labels.AutoDownload, IsChecked = store.AutoDownload };
        var panel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Columns("*,Auto", Text(Labels.LanguageField), language),
                startup, autoDownload, Text(Labels.DownloadHint, 12, Dim, true), new Separator(),
                Text(Labels.FolderHint, 12, Dim, true)
            }
        };
        foreach (var preference in store.Preferences())
        {
            var format = preference.Format;
            var enabled = new CheckBox { Content = format.ToString(), IsChecked = preference.Enabled };
            var paths = new TextBox { AcceptsReturn = true, Height = 58, Text = preference.Text, Watermark = Labels.Folder(format) };
            var browse = ButtonFor(Labels.AddFolder, async () =>
            {
                try
                {
                    var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    { Title = Labels.PickFolder(format), AllowMultiple = true });
                    foreach (var folder in folders)
                        if (folder.TryGetLocalPath() is { } path)
                            paths.Text = (paths.Text?.Trim() + Environment.NewLine + path).Trim();
                }
                catch (Exception ex) { Dismiss(); Info(Labels.FileFailed, ex.Message); }
            }, true);
            browse.Margin = new(0, 0, 14, 0);
            var reset = ButtonFor(Labels.Reset, () => paths.Text = format.DefaultPath(), true);
            panel.Children.Add(Columns("*,Auto,Auto", enabled, browse, reset));
            panel.Children.Add(paths);
            fields.Add(() => FormatPreference.FromText(format, enabled.IsChecked == true, paths.Text));
        }
        panel.Children.Add(new Separator());
        panel.Children.Add(Text(tray == null ? Labels.AutoCheck : Labels.Interval, 12, Dim, true));
        panel.Children.Add(Text(Labels.Downloads(PluginInstaller.DownloadsDirectory), 12, Dim, true));
        panel.Children.Add(new Separator());
        panel.Children.Add(VersionSection(true));
        Dialog(Labels.Settings, panel, Labels.Save, () =>
        {
            if (library.HasPendingInstalls) throw new InvalidOperationException(Labels.Pending);
            var selectedLanguage = Labels.LanguageFromIndex(language.SelectedIndex);
            store.SavePreferences(fields.Select(field => field()), selectedLanguage, autoDownload.IsChecked == true);
            Labels.Use(selectedLanguage);
            ApplyLanguage();
            Render();
            _ = Refresh();
            if (startup.IsChecked != originalStartup) LoginStartup.Enabled = startup.IsChecked == true;
        }, preferences: true);
    }
}
