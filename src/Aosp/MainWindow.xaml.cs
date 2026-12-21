using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
    private readonly Dictionary<PluginStatus, PluginTile> tiles = [];
    private Button selected;
    private bool compact;
    private WindowState restoreState;
    private Action? confirm;
    private IInputElement? previousFocus;

    public MainWindow(App app)
    {
        this.app = app;
        InitializeComponent();
        selected = All;
        Items.ItemTemplate = (DataTemplate)Resources["CardTemplate"];
        SizeChanged += (_, _) => UpdateColumns();
        Library.Changed += () => { if (IsVisible) Render(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Render(); };
        JsonLink.ToolTip = app.Store.SubscriptionsPath;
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
        int installed = Library.Plugins.Count(p => p.LocalVersion != null);
        All.Content = $"全部插件   {tiles.Count}";
        Installed.Content = $"已安装   {installed}";
        Updates.Content = $"可更新   {updates}";
        foreach (var button in new[] { All, Installed, Updates, Cards, Rows })
        {
            var active = button == selected || button == (compact ? Rows : Cards);
            button.Background = active ? (Brush)FindResource("Ink") : Brushes.Transparent;
            button.Foreground = active ? (Brush)FindResource("Base") :
                (Brush)FindResource(button == Updates && updates > 0 ? "Link" : "Dim");
        }
        RefreshButton.IsEnabled = !Library.Checking;
        FormatLabel.Text = Library.FormatSummary;
        PathText.Text = Library.Targets.Count > 1 ? $"共 {Library.Targets.Count} 个安装目录" : Library.Directory;
        PathText.ToolTip = string.Join("\n", Library.Targets.Select(t => $"{t.Format} · {t.Directory}"));
        var failures = Library.Plugins.Count(p => p.Error != null);
        int errors = tiles.Values.Count(t => t.InstallError != null);
        ErrorDetails.Visibility = errors > 0 ? Visibility.Visible : Visibility.Collapsed;
        ErrorDetails.Content = $"查看任务错误 ({errors})";
        var status = Library.ConfigurationError ?? (Library.Checking ? "正在检查更新…" :
            Library.LastCheck == null ? "准备检查更新…" :
            $"上次检查  {Library.LastCheck:HH:mm:ss}     ·     " +
            (failures > 0 ? $"{failures} 个仓库检查失败" : updates > 0 ? $"{updates} 个插件可更新" : "每分钟自动检查"));
        if (Library.Installing is { } current && tiles.TryGetValue(current, out var transfer))
        {
            var waiting = tiles.Values.Count(t => t.QueuePosition > 0);
            status = $"{transfer.Name}  ·  {transfer.TransferLabel}" + (waiting > 0 ? $"  ·  {waiting} 项等待中" : "");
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
        var matches = Library.Plugins.Where(p =>
                (selected == All || (selected == Installed ? p.LocalVersion != null : p.HasUpdate)) &&
                p.Repository.Key.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(p => tiles[p]).ToList();
        if (Items.ItemsSource is not List<PluginTile> old || !old.SequenceEqual(matches))
            Items.ItemsSource = matches;
        Placeholder.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearSearch.Visibility = Search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Library.ConfigurationError != null)
        {
            EmptyText.Text = "无法读取配置文件，请检查 JSON 格式";
            EmptyAction.Content = "重新加载";
        }
        else
        {
            EmptyText.Text = query.Length > 0 ? "没有匹配的插件或作者" : selected == Updates ? "暂无可用更新" :
                selected == Installed ? "当前目录中没有已安装的插件" : "还没有订阅插件";
            EmptyAction.Content = tiles.Count == 0 ? "添加订阅" : "查看全部插件";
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
        else { Search.Clear(); Filter(All, e); }
    }

    private void Refresh(object sender, RoutedEventArgs e) => app.Refresh(true);

    private static PluginTile Tile(object sender) => (PluginTile)((Button)sender).DataContext;

    private void Visit(object sender, RoutedEventArgs e) => Open(Tile(sender).Plugin.Repository.Url);

    private void Open(string url)
    {
        try
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https") throw new InvalidDataException("无效的链接。");
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) { Info("打开链接失败", ex.Message); }
    }

    private void EditJson(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"))
                { ArgumentList = { app.Store.SubscriptionsPath } });
        }
        catch (Exception ex) { Info("无法打开订阅文件", ex.Message); }
    }

    private void Add(object sender, RoutedEventArgs e)
    {
        RepoBox.Clear();
        ShowPanel("添加订阅", "添加订阅", () =>
        {
            app.Store.Add(Repository.Parse(RepoBox.Text));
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
        if (tile.Busy) { Info("任务尚未结束", "请先取消任务或等待安装完成，再移除订阅。"); return; }
        ShowPanel("移除订阅", "确认移除", () =>
        {
            app.Store.Remove(tile.Plugin.Repository);
            app.Refresh(true);
        }, $"移除 {tile.Plugin.Repository.Key} 的订阅？\n已安装的插件文件会保留在原目录。");
    }

    private void Act(object sender, RoutedEventArgs e)
    {
        var tile = Tile(sender);
        if (tile.Busy) return;
        var plugin = tile.Plugin;
        if (plugin.Error != null || plugin.Release is not { } release) { app.Refresh(true); return; }
        if (release.Asset == null) { Open(release.Url); return; }
        string directory = Library.Directory;
        string action = tile.Updating ? "更新" : "安装";
        string targets = string.Join("\n", release.Destinations.Where(d => d.Asset != null)
            .Select(d => $"{d.Target.Format} · {d.Asset!.Name} → {d.Target.Directory}"));
        ShowPanel(action + " " + tile.Name, Library.HasPendingInstalls ? "加入队列" : "确认" + action,
            () => Install(tile, release, directory),
            $"{plugin.Repository.Key}   ·   {release.Version}{(release.Prerelease ? "  (预发布)" : "")}\n" +
            $"{release.FormatSummary}\n\n{targets}\n\n仅安装可信来源的插件。将替换同名插件，请先关闭使用它们的宿主程序。");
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
                HttpRequestException => $"下载失败。{ex.Message}",
                UnauthorizedAccessException => $"请检查安装目录的写入权限。{ex.Message}",
                FileNotFoundException e when e.FileName?.Contains("Version=") == true =>
                    $"程序组件无法加载，请从托盘退出 AOSP 后重新打开。{ex.Message}",
                _ => ex.Message
            };
            if (!app.Exiting && IsVisible) Render();
        }
    }

    private void ShowInstallErrors(object sender, RoutedEventArgs e) =>
        Info("任务错误", string.Join("\n\n", tiles.Values.Where(t => t.InstallError != null)
            .Select(t => $"{t.Name}\n{t.InstallError}")));

    private void Settings(object sender, RoutedEventArgs e)
    {
        if (Overlay.IsVisible) return;
        try
        {
            var startup = LoginStartup.Enabled;
            StartAtLogin.IsChecked = startup;
            FormatRows.Children.Clear();
            var fields = new List<Func<FormatPreference>>();
            foreach (var preference in app.Store.Preferences())
            {
                var format = preference.Format;
                var enabled = new CheckBox { Content = format.ToString(), IsChecked = preference.Enabled };
                var paths = new TextBox { Text = preference.Text, AcceptsReturn = true, Height = 58,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top };
                var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 4) };
                var reset = new Button { Content = "恢复默认", Style = (Style)FindResource("Plain"), Height = 26 };
                reset.Click += (_, _) => paths.Text = format.DefaultPath();
                var browse = new Button { Content = "添加目录…", Style = (Style)FindResource("Plain"), Height = 26 };
                browse.Click += (_, _) =>
                {
                    var picker = new OpenFolderDialog { Title = $"添加 {format} 安装目录", Multiselect = true };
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
            DownloadsHint.Text = $"临时下载至 {PluginInstaller.DownloadsDirectory}，安装后自动清理。";
            DownloadsHint.ToolTip = DownloadsHint.Text;
            ShowPanel("设置", "保存设置", () =>
            {
                if (Library.HasPendingInstalls)
                    throw new InvalidOperationException("请在队列中的任务完成或取消后更改目录。");
                app.Store.SavePreferences(fields.Select(field => field()));
                if (StartAtLogin.IsChecked != startup) LoginStartup.Enabled = StartAtLogin.IsChecked == true;
                app.Refresh(true);
            }, panel: SettingsPanel);
        }
        catch (Exception ex) { Info("无法读取设置", ex.Message); }
    }

    private void Info(string title, string text) => ShowPanel(title, "知道了", null, text);

    private void ShowPanel(string title, string action, Action? onAccept, string? text = null, StackPanel? panel = null)
    {
        previousFocus = Keyboard.FocusedElement;
        DialogTitle.Text = title;
        AcceptButton.Content = action;
        confirm = onAccept;
        Message.Text = text;
        Message.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        SettingsPanel.Visibility = ExitButton.Visibility = panel == SettingsPanel ? Visibility.Visible : Visibility.Collapsed;
        AddPanel.Visibility = panel == AddPanel ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.Visibility = onAccept == null ? Visibility.Collapsed : Visibility.Visible;
        DialogError.Visibility = Visibility.Collapsed;
        Overlay.Visibility = Visibility.Visible;
        if (onAccept != null && panel == null) CancelButton.Focus();
        else AcceptButton.Focus();
    }

    private void Dismiss(object sender, RoutedEventArgs e)
    {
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
        MaxButton.ToolTip = full ? "还原" : "最大化";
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
