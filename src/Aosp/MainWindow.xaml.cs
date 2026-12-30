using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using Aosp.Core;
using Microsoft.Win32;

namespace Aosp;

public partial class MainWindow : Window
{
    public static readonly DependencyProperty ColumnsProperty =
        DependencyProperty.Register(nameof(Columns), typeof(int), typeof(MainWindow), new PropertyMetadata(2));
    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    private readonly App app;
    private PluginLibrary Library => app.Library;
    private AppUpdateChecker AppUpdate => app.AppUpdate;
    private readonly Dictionary<PluginStatus, PluginTile> tiles = [];
    private readonly PluginTile suiteCard;
    private Button selected;
    private Button? platform;
    private bool compact;
    private WindowState restoreState;
    private Action? confirm;
    private IInputElement? previousFocus;

    public MainWindow(App app)
    {
        this.app = app;
        suiteCard = SuiteView.Card(p => new PluginTile(p, Library, app.Http));
        InitializeComponent();
        RepositoryLink.NavigateUri = new Uri(AppUpdate.Repository.Url);
        ApplyLanguage();
        selected = Available;
        Items.ItemTemplate = (DataTemplate)Resources["CardTemplate"];
        SizeChanged += (_, _) => UpdateColumns();
        Library.Changed += () => { if (IsVisible) Render(); };
        AppUpdate.Changed += () => { if (IsVisible) Render(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Render(); };
        JsonLink.ToolTip = app.Store.SubscriptionsPath;
    }

    internal void ApplyLanguage()
    {
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(Labels.Language);
        Resources["Labels.About"] = Labels.About;
        Resources["Labels.Remove"] = Labels.Remove;
        Resources["Labels.Uninstall"] = Labels.Uninstall;
        Resources["Labels.Cancel"] = Labels.Cancel;
        Resources["Labels.CancelHint"] = Labels.CancelHint;
        Resources["Labels.Prerelease"] = Labels.Prerelease;
        Resources["Labels.Local"] = Labels.Local;
        Resources["Labels.Latest"] = Labels.Latest;
        Resources["Labels.Size"] = Labels.Size;
        Resources["Labels.Settings"] = Labels.Settings;
        Resources["Labels.GitHubRepository"] = Labels.GitHubRepository;
        Resources["Labels.Minimize"] = Labels.Minimize;
        Resources["Labels.Maximize"] = Labels.Maximize;
        Resources["Labels.Close"] = Labels.Close;
        Resources["Labels.All"] = Labels.All;
        Resources["Labels.Installed"] = Labels.Installed;
        Resources["Labels.Updates"] = Labels.Updates;
        Resources["Labels.Refresh"] = Labels.Refresh;
        Resources["Labels.Check"] = Labels.Check;
        Resources["Labels.Search"] = Labels.Search;
        Resources["Labels.Clear"] = Labels.Clear;
        Resources["Labels.Cards"] = Labels.Cards;
        Resources["Labels.Rows"] = Labels.Rows;
        Resources["Labels.Subscribe"] = Labels.Subscribe;
        Resources["Labels.ChangePaths"] = Labels.ChangePaths;
        Resources["Labels.VstFolder"] = Labels.VstFolder;
        Resources["Labels.EditHint"] = Labels.EditHint;
        Resources["Labels.EditJson"] = Labels.EditJson;
        Resources["Labels.Repository"] = Labels.Repository;
        Resources["Labels.SupportedHosts"] = Labels.SupportedHosts;
        Resources["Labels.Example"] = Labels.Example;
        Resources["Labels.FolderHint"] = Labels.FolderHint;
        Resources["Labels.Login"] = Labels.Login;
        Resources["Labels.AutoDownload"] = Labels.AutoDownload;
        Resources["Labels.DownloadHint"] = Labels.DownloadHint;
        foreach (var button in new[] { Win, Mac, Linux })
            button.ToolTip = Labels.FilterPlatform(button.Name);
        Resources["Labels.Interval"] = Labels.Interval;
        Resources["Labels.Quit"] = Labels.Quit;
        Resources["Labels.AppUpdateTitle"] = Labels.AppUpdateTitle;
        Resources["Labels.OpenReleasePage"] = Labels.OpenReleasePage;
        MaxButton.ToolTip = WindowState == WindowState.Maximized ? Labels.Restore : Labels.Maximize;
        app.TranslateTray();
    }

    private void UpdateColumns() =>
        Columns = compact ? 1 : Math.Clamp((int)((ActualWidth - 34) / 390), 2, 6);

    internal void Render()
    {
        foreach (var removed in tiles.Keys.Except(Library.Plugins).ToArray()) tiles.Remove(removed);
        foreach (var plugin in Library.Plugins)
        {
            if (!tiles.TryGetValue(plugin, out var tile))
                tiles[plugin] = tile = new PluginTile(plugin, Library, app.Http);
            tile.Compact = compact;
            tile.Update();
        }

        int updates = Library.Plugins.Count(p => p.HasUpdate);
        int installed = Library.Plugins.Count(p => p.HasInstalledFiles);
        Available.Content = Labels.CompatibleCount(Library.Plugins.Count(p => p.AvailableHere == true));
        Unavailable.Content = Labels.IncompatibleCount(Library.Plugins.Count(p => p.AvailableHere == false));
        All.Content = Labels.AllCount(tiles.Count);
        Installed.Content = Labels.InstalledCount(installed);
        Updates.Content = Labels.UpdateCount(updates);
        foreach (var button in new[] { Available, Unavailable, All, Installed, Updates, Win, Mac, Linux, Cards, Rows })
        {
            var active = button == selected || button == platform || button == (compact ? Rows : Cards);
            button.Background = active ? (Brush)FindResource("Ink") : Brushes.Transparent;
            button.Foreground = active ? (Brush)FindResource("Base") :
                (Brush)FindResource(button == Updates && updates > 0 ? "Link" : "Dim");
        }
        RefreshButton.IsEnabled = !Library.Checking && !AppUpdate.Checking;
        if (AppUpdate.HasUpdate && AppUpdate.LatestRelease is { } appRelease)
        {
            AppUpdateBadgeText.Text = Labels.AppUpdateBadge(appRelease.Version);
            AppUpdateButton.ToolTip = Labels.AppUpdateBadgeTip(AppUpdate.CurrentVersion, appRelease.Version);
            AppUpdateButton.Visibility = Visibility.Visible;
        }
        else
        {
            AppUpdateButton.Visibility = Visibility.Collapsed;
        }
        if (SettingsPanel.Visibility == Visibility.Visible) UpdateAppSection();
        FormatLabel.Text = Library.FormatSummary;
        PathText.Text = Library.Targets.Count > 1 ? Labels.FolderCount(Library.Targets.Count) : Library.Directory;
        PathText.ToolTip = string.Join("\n", Library.Targets.Select(t => $"{t.Format} · {t.Directory}"));
        var failures = Library.Plugins.Count(p => p.Error != null);
        int errors = tiles.Values.Count(t => t.InstallError != null);
        ErrorDetails.Visibility = errors > 0 ? Visibility.Visible : Visibility.Collapsed;
        ErrorDetails.Content = Labels.Errors(errors);
        var status = Library.ConfigurationError ?? (Library.Checking ? Labels.CheckingUpdates :
            Library.LastCheck == null ? Labels.Preparing :
            Labels.LastCheck(Library.LastCheck) +
            (failures > 0 ? Labels.FailedCount(failures) : updates > 0 ? Labels.AvailableCount(updates) : Labels.AutoCheck));
        if (Library.Installing is { } current && tiles.TryGetValue(current, out var transfer))
        {
            var waiting = tiles.Values.Count(t => t.QueuePosition > 0);
            status = $"{transfer.Name}  ·  {transfer.TransferLabel}" + (waiting > 0 ? Labels.WaitingCount(waiting) : "");
        }
        Status.Text = status;
        Status.ToolTip = status;
        StatusLight.Fill = Library.ConfigurationError != null || failures > 0 || errors > 0 ? Brushes.SandyBrown :
            Library.Checking || Library.HasPendingInstalls ? (Brush)FindResource("Blue") : Brushes.MediumAquamarine;
        Refilter();
    }

    private void Refilter()
    {
        var query = Search.Text.Trim();
        var os = platform == Win ? ReleasePlatform.Win : platform == Mac ? ReleasePlatform.Mac :
            platform == Linux ? ReleasePlatform.Linux : ReleasePlatform.Unknown;
        var candidates = Library.Plugins.Where(p => selected == Available ? p.AvailableHere == true :
            selected == Unavailable ? p.AvailableHere == false : selected == All ||
            (selected == Installed ? p.HasInstalledFiles : p.HasUpdate)).Select(p => tiles[p]);
        var matches = SuiteView.Filter(candidates, query, os, selected == All || selected == Available, suiteCard);
        if (matches.Contains(suiteCard)) suiteCard.Update();
        if (Items.ItemsSource is not List<PluginTile> old || !old.SequenceEqual(matches))
            Items.ItemsSource = matches;
        Placeholder.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearSearch.Visibility = Search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Library.ConfigurationError != null)
        {
            EmptyText.Text = Labels.BadConfig;
            EmptyAction.Content = Labels.Reload;
        }
        else
        {
            EmptyText.Text = query.Length > 0 || platform != null ? Labels.NoMatch : selected == Updates ? Labels.UpToDate :
                selected == Installed ? Labels.NoLocal : tiles.Count == 0 || selected == All ? Labels.NoSubscriptions :
                Library.Checking ? Labels.CheckingUpdates : selected == Available ? Labels.NoAvailable : Labels.NoUnavailable;
            EmptyAction.Content = tiles.Count == 0 ? Labels.Subscribe : Labels.ViewAll;
        }
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (IsVisible) Refilter();
    }

    private void Clear(object sender, RoutedEventArgs e) => Search.Clear();

    private void Filter(object sender, RoutedEventArgs e)
    {
        selected = (Button)sender;
        Scroll.ScrollToTop();
        Render();
    }

    private void FilterPlatform(object sender, RoutedEventArgs e)
    {
        platform = platform == sender ? null : (Button)sender;
        Scroll.ScrollToTop();
        Render();
    }

    private void SwitchView(object sender, RoutedEventArgs e) => SetCompact(sender == Rows);

    internal void SetCompact(bool value)
    {
        compact = value;
        UpdateColumns();
        Items.ItemTemplate = (DataTemplate)Resources[compact ? "ListTemplate" : "CardTemplate"];
        Render();
    }

    private void EmptyClick(object sender, RoutedEventArgs e)
    {
        if (Library.ConfigurationError != null) app.Refresh(true);
        else if (tiles.Count == 0) Add(sender, e);
        else { platform = null; Search.Clear(); Filter(All, e); }
    }

    private void Refresh(object sender, RoutedEventArgs e) => app.Refresh(true);

    private static PluginTile Tile(object sender) => (PluginTile)((Button)sender).DataContext;

    private void Visit(object sender, RoutedEventArgs e) => Open(Tile(sender).Plugin.Repository.Url);

    private void OpenRepository(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        Open(e.Uri.AbsoluteUri);
    }

    private void Open(string url)
    {
        try
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https") throw new InvalidDataException(Labels.BadUrl);
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) { Info(Labels.OpenFailed, ex.Message); }
    }

    private void EditJson(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"))
                { ArgumentList = { app.Store.SubscriptionsPath } });
        }
        catch (Exception ex) { Info(Labels.FileFailed, ex.Message); }
    }

    private void Add(object sender, RoutedEventArgs e)
    {
        RepoBox.Clear();
        ShowPanel(Labels.Subscribe, Labels.Subscribe, () =>
        {
            app.Store.Add(Repository.Parse(RepoBox.Text));
            platform = null;
            Search.Clear();
            selected = All;
            app.Refresh(true);
            Scroll.ScrollToEnd();
        }, panel: AddPanel);
        RepoBox.Focus();
    }

    private void Remove(object sender, RoutedEventArgs e)
    {
        var tile = Tile(sender);
        if (tile.Busy) { Info(Labels.Busy, Labels.RemoveBusy); return; }
        ShowPanel(Labels.Remove, Labels.ConfirmRemove, () =>
        {
            app.Store.Remove(tile.Plugin.Repository);
            app.Refresh(true);
        }, Labels.RemovePrompt(tile.Plugin.Repository.Key));
    }

    private bool preparingUninstall;

    private async void Uninstall(object sender, RoutedEventArgs e)
    {
        var tile = Tile(sender);
        if (!tile.CanUninstall || preparingUninstall || Overlay.Visibility == Visibility.Visible) return;
        preparingUninstall = true;
        try
        {
            var targets = await Library.PrepareUninstallAsync(tile.Plugin, app.Lifetime);
            if (app.Exiting || Overlay.Visibility == Visibility.Visible) return;
            if (targets.Length == 0) { Info(Labels.Uninstall, Labels.NoInstalledPlugins); return; }
            var paths = string.Join("\n", targets.SelectMany(target => target.PluginNames
                .Select(name => Path.Combine(target.Directory, name))));
            ShowPanel(Labels.Uninstall + " " + tile.Name, Labels.Uninstall,
                () => _ = Uninstall(tile, targets),
                Labels.UninstallConfirm(tile.Name) + "\n\n" + paths + "\n\n" + Labels.UninstallInfo);
            DialogScroll.ScrollToTop();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!app.Exiting && Overlay.Visibility != Visibility.Visible) Info(Labels.UninstallFailed, ex.Message);
        }
        finally { preparingUninstall = false; }
    }

    private async Task Uninstall(PluginTile tile, UninstallTarget[] targets)
    {
        tile.InstallError = null;
        try { await app.UninstallAsync(tile.Plugin, targets); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            tile.InstallError = Labels.UninstallFailed + " " + ex.Message;
            if (!app.Exiting && IsVisible) Render();
        }
    }

    private void ShowSuite()
    {
        SuitePanel.Children.Clear();
        var choices = new Dictionary<CheckBox, PluginTile>();
        foreach (var member in suiteCard.Suite!.Checklist.Cast<PluginTile>())
        {
            var check = new CheckBox { Content = member.Name, IsEnabled = member.Selectable, Opacity = member.Selectable ? 1 : 0.55,
                VerticalAlignment = VerticalAlignment.Center };
            choices.Add(check, member);
            check.Click += (_, _) => AcceptButton.IsEnabled = choices.Keys.Any(c => c.IsChecked == true);
            var link = new Button { Content = "↗", Width = 32, Style = (Style)FindResource("Plain"),
                ToolTip = Labels.ViewRelease + " · " + member.Name };
            link.Click += (_, _) => Open(member.Plugin.Release?.Url ?? member.Plugin.Repository.Url);
            DockPanel.SetDock(link, Dock.Right);
            var version = new TextBlock { Text = member.ChoiceVersion, Width = 132, ToolTip = member.ChoiceVersion,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)FindResource(member.Plugin.HasUpdate ? "Link" : "Dim") };
            var state = new TextBlock { Text = member.ChoiceState, Width = 92,
                FontWeight = member.Updating ? FontWeights.Bold : FontWeights.Normal, ToolTip = member.Detail,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)FindResource(member.Selectable ? "Link" : "Dim") };
            DockPanel.SetDock(state, Dock.Right);
            DockPanel.SetDock(version, Dock.Right);
            SuitePanel.Children.Add(new DockPanel { Children = { link, state, version, check } });
        }
        ShowPanel(suiteCard.Name, Labels.ReviewSelected, () =>
        {
            var jobs = SuiteView.Selection(choices.Where(c => c.Key.IsChecked == true).Select(c => c.Value));
            var directory = Library.Directory;
            var action = jobs.All(j => j.Tile.Updating) ? Labels.UpdateSelected : Labels.InstallSelected;
            ShowPanel(suiteCard.Name, action, () =>
            {
                foreach (var job in jobs) Install(job.Tile, job.Release, directory);
            }, SuiteView.Prompt(jobs.Select(j => j.Tile)));
            DialogScroll.ScrollToTop();
        }, panel: SuitePanel);
        AcceptButton.IsEnabled = false;
        CancelButton.Focus();
        DialogScroll.ScrollToTop();
    }

    private void Act(object sender, RoutedEventArgs e)
    {
        var tile = Tile(sender);
        if (tile == suiteCard) { ShowSuite(); return; }
        if (tile.Busy) return;
        var plugin = tile.Plugin;
        if (plugin.Error != null || plugin.Release is not { } release) { app.Refresh(true); return; }
        if (tile.DownloadOnly is { } download)
        {
            ShowPanel(tile.Name, Labels.DownloadApp, () => Open(download.Url), Labels.DownloadOnly(download.Name));
            return;
        }
        if (!tile.Supported) { Open(release.Url); return; }
        string directory = Library.Directory;
        string action = tile.Updating ? Labels.Update : Labels.Install;
        string targets = string.Join("\n", release.Destinations.Where(d => d.Asset != null)
            .Select(d => $"{d.Target.Format} · {d.Asset!.Name} → {d.Target.Directory}"));
        ShowPanel(action + " " + tile.Name, Library.HasPendingInstalls ? Labels.Enqueue : Labels.Confirm + action,
            () => Install(tile, release, directory),
            Labels.ReleaseTitle(plugin.Repository.Key, release.Version, (release.Prerelease ? $"  ({Labels.Prerelease})" : "")) +
            Labels.InstallPrompt(release.FormatSummary, targets));
    }

    private void CancelTransfer(object sender, RoutedEventArgs e) => Library.Cancel(Tile(sender).Plugin);

    private async void Install(PluginTile tile, PluginRelease release, string directory)
    {
        tile.InstallError = null;
        try
        {
            await app.InstallAsync(tile.Plugin, release, directory);
        }
        catch (OperationCanceledException) { /* Canceling an individual task is expected. */ }
        catch (Exception ex)
        {
            // Do not replace another plug-in's confirmation or interrupt the next download.
            tile.InstallError = ex switch
            {
                HttpRequestException => Labels.DownloadFailed(ex.Message),
                UnauthorizedAccessException => Labels.WriteFailed(ex.Message),
                FileNotFoundException e when e.FileName?.Contains("Version=") == true =>
                    Labels.LoadFailed(ex.Message),
                _ => ex.Message
            };
            if (!app.Exiting && IsVisible) Render();
        }
    }

    private void ShowInstallErrors(object sender, RoutedEventArgs e) =>
        Info(Labels.TaskErrors, string.Join("\n\n", tiles.Values.Where(t => t.InstallError != null)
            .Select(t => $"{t.Name}\n{t.InstallError}")));

    private void Settings(object sender, RoutedEventArgs e)
    {
        if (Overlay.IsVisible) return;
        try
        {
            var startup = LoginStartup.Enabled;
            StartAtLogin.IsChecked = startup;
            AutoDownload.IsChecked = app.Store.AutoDownload;
            LanguageBox.ItemsSource = Labels.Languages;
            LanguageBox.SelectedIndex = Labels.LanguageIndex;
            FormatRows.Children.Clear();
            var fields = new List<Func<FormatPreference>>();
            foreach (var preference in app.Store.Preferences())
            {
                var format = preference.Format;
                var enabled = new CheckBox { Content = format.ToString(), IsChecked = preference.Enabled };
                var paths = new TextBox { Text = preference.Text, AcceptsReturn = true, Height = 58,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top };
                var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 4) };
                var reset = new Button { Content = Labels.Reset, Style = (Style)FindResource("Plain"), Height = 26 };
                reset.Click += (_, _) => paths.Text = format.DefaultPath();
                var browse = new Button { Content = Labels.AddFolder, Style = (Style)FindResource("Plain"), Height = 26 };
                browse.Click += (_, _) =>
                {
                    var picker = new OpenFolderDialog { Title = Labels.PickFolder(format), Multiselect = true };
                    if (picker.ShowDialog(this) == true)
                        paths.Text = string.Join(Environment.NewLine, new[] { paths.Text.Trim() }.Concat(picker.FolderNames)).Trim();
                };
                DockPanel.SetDock(reset, Dock.Right);
                DockPanel.SetDock(browse, Dock.Right);
                buttons.Children.Add(reset);
                buttons.Children.Add(browse);
                buttons.Children.Add(enabled);
                FormatRows.Children.Add(buttons);
                FormatRows.Children.Add(paths);
                fields.Add(() => FormatPreference.FromText(format, enabled.IsChecked == true, paths.Text));
            }
            DownloadsHint.Text = Labels.Downloads(PluginInstaller.DownloadsDirectory);
            DownloadsHint.ToolTip = DownloadsHint.Text;
            UpdateAppSection();
            ShowPanel(Labels.Settings, Labels.Save, () =>
            {
                if (Library.HasPendingInstalls)
                    throw new InvalidOperationException(Labels.Pending);
                var language = Labels.LanguageFromIndex(LanguageBox.SelectedIndex);
                app.Store.SavePreferences(fields.Select(field => field()), language, AutoDownload.IsChecked == true);
                Labels.Use(language);
                ApplyLanguage();
                Render();
                if (StartAtLogin.IsChecked != startup) LoginStartup.Enabled = StartAtLogin.IsChecked == true;
                app.Refresh(true);
            }, panel: SettingsPanel);
            DialogScroll.ScrollToTop();
        }
        catch (Exception ex) { Info(Labels.SettingsFailed, ex.Message); }
    }

    private void ShowAbout(object sender, RoutedEventArgs e)
    {
        if (Overlay.IsVisible) return;
        Info(Labels.About, Labels.AppVersionLabel(AppUpdate.CurrentVersion) + "\n\n" + Labels.Introduction + "\n\n" + ProjectAgreement.Text);
        DialogScroll.ScrollToTop();
    }

    private void UpdateAppSection()
    {
        AppVersionText.Text = Labels.AppVersionLabel(AppUpdate.CurrentVersion);
        CheckAppUpdateButton.IsEnabled = !AppUpdate.Checking;
        CheckAppUpdateButton.Content = AppUpdate.Checking ? Labels.Checking : Labels.Check;
        DownloadAppUpdateButton.Visibility = AppUpdate.HasUpdate ? Visibility.Visible : Visibility.Collapsed;
        DownloadAppUpdateButton.Content = Labels.Update;
        if (AppUpdate.Checking)
        {
            AppUpdateStatus.Text = Labels.CheckingAppUpdate;
            AppUpdateStatus.Foreground = (Brush)FindResource("Link");
        }
        else if (AppUpdate.Error != null)
        {
            AppUpdateStatus.Text = Labels.AppUpdateCheckFailed(AppUpdate.Error);
            AppUpdateStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xAD, 0x89));
        }
        else if (AppUpdate.HasUpdate && AppUpdate.LatestRelease is { } release)
        {
            AppUpdateStatus.Text = Labels.AppUpdateFound(release.Version);
            AppUpdateStatus.Foreground = (Brush)FindResource("Link");
        }
        else if (AppUpdate.LastCheck is { } checkedAt)
        {
            AppUpdateStatus.Text = Labels.AppUpToDate(checkedAt);
            AppUpdateStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x69, 0xD5, 0xAA));
        }
        else
        {
            AppUpdateStatus.Text = Labels.AppUpdateIdle;
            AppUpdateStatus.Foreground = (Brush)FindResource("Dim");
        }
        AppUpdateStatus.ToolTip = AppUpdateStatus.Text;
    }

    private void ShowAppUpdate(object sender, RoutedEventArgs e) => ShowAppUpdateDialog();

    internal void ShowAppUpdateDialog()
    {
        if (updating != null || !AppUpdate.HasUpdate || AppUpdate.LatestRelease is not { } release) return;
        string packageLine = release.Asset is { } asset
            ? Labels.AppUpdatePackage(asset.Name, asset.Size > 0 ? $"  ·  {asset.Size / 1048576d:0.#} MB" : "")
            : "";
        string preview = release.Prerelease ? $"  ({Labels.Prerelease})" : "";
        var auto = Library.AutoDownload;
        var install = auto && AppUpdater.CanInstall(release.Asset);
        var prompt = Labels.AppUpdatePrompt(AppUpdate.CurrentVersion, release.Version, preview, packageLine, install);
        Action accept = install ? () => _ = InstallUpdate(release) : () => Open(release.AppUpdateUrl(auto));
        ShowPanel(Labels.AppUpdateTitle, release.AppUpdateAction(auto), accept, prompt);
    }

    private CancellationTokenSource? updating;

    private async Task InstallUpdate(PluginRelease release)
    {
        if (updating != null) return;
        Dismiss(this, new RoutedEventArgs());
        if (Library.HasPendingInstalls) { Info(Labels.Busy, Labels.Pending); return; }
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(app.Lifetime);
        updating = cancel;
        ShowPanel(Labels.AppUpdateTitle, Labels.Cancel, null, Labels.DownloadState);
        try
        {
            await AppUpdater.InstallAsync(app.Http, release.Asset!, cancel.Token);
            app.Quit();
        }
        catch (Exception ex)
        {
            if (cancel.IsCancellationRequested) return;
            Dismiss(this, new RoutedEventArgs());
            var message = ex.Message + "\n\n" + Labels.ManualAppUpdate;
            ShowPanel(Labels.AppUpdateTitle, Labels.OpenReleasePage, () => Open(release.Url), message);
        }
        finally { updating = null; }
    }

    private void CheckAppUpdate(object sender, RoutedEventArgs e) => app.CheckAppUpdate(true);

    private void OpenAppUpdate(object sender, RoutedEventArgs e)
    {
        ShowAppUpdateDialog();
    }

    private void Info(string title, string text) => ShowPanel(title, Labels.Ok, null, text);

    private void ShowPanel(string title, string action, Action? onAccept, string? text = null, StackPanel? panel = null)
    {
        previousFocus = Keyboard.FocusedElement;
        DialogTitle.Text = title;
        AcceptButton.IsEnabled = true;
        AcceptButton.Content = action;
        SuitePanel.Visibility = panel == SuitePanel ? Visibility.Visible : Visibility.Collapsed;
        confirm = onAccept;
        Message.Text = text;
        Message.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        SettingsPanel.Visibility = SettingsActions.Visibility = panel == SettingsPanel ? Visibility.Visible : Visibility.Collapsed;
        AddPanel.Visibility = panel == AddPanel ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.Visibility = onAccept == null ? Visibility.Collapsed : Visibility.Visible;
        DialogError.Visibility = Visibility.Collapsed;
        Overlay.Visibility = Visibility.Visible;
        if (onAccept != null && panel == null) CancelButton.Focus();
        else AcceptButton.Focus();
    }

    private void Dismiss(object sender, RoutedEventArgs e)
    {
        updating?.Cancel();
        confirm = null;
        Overlay.Visibility = Visibility.Collapsed;
        previousFocus?.Focus();
    }

    private void Accept(object sender, RoutedEventArgs e)
    {
        try
        {
            var action = confirm;
            action?.Invoke();
            if (action == confirm) Dismiss(sender, e);
        }
        catch (Exception ex)
        {
            DialogError.Text = ex.Message;
            DialogError.Visibility = Visibility.Visible;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Overlay.IsVisible)
        {
            if (e.Key == Key.Escape) Dismiss(sender, e);
            return;
        }
        if (e.Key == Key.F5) app.Refresh(true);
        if (e.Key == Key.Escape) Search.Clear();
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); Search.SelectAll(); }
    }

    private void Maximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnWindowState(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            HideWindow(this, new RoutedEventArgs());
            WindowState = restoreState;
            return;
        }
        restoreState = WindowState;
        bool full = WindowState == WindowState.Maximized;
        Frame.Margin = full ? new Thickness(8) : new Thickness(0);
        MaxButton.Content = full ? "\uE923" : "\uE922";
        MaxButton.ToolTip = full ? Labels.Restore : Labels.Maximize;
    }

    private void Minimize(object sender, RoutedEventArgs e) => HideWindow(sender, e);

    private void HideWindow(object sender, RoutedEventArgs e)
    {
        Hide();
        app.SetVisibility(false);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (app.Exiting) return;
        e.Cancel = true;
        HideWindow(this, new RoutedEventArgs());
    }

    private void Exit(object sender, RoutedEventArgs e) => app.Quit();
}
