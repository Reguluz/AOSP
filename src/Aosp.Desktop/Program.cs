using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Aosp.Core;

namespace Aosp.Desktop;

public sealed class App : Application
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AOSP");
            desktop.MainWindow = new LibraryWindow(new LibraryStore(root, root));
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public sealed class LibraryWindow : Window
{
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly PluginLibrary library;
    private readonly PluginInstaller installer;
    private readonly LibraryStore store;
    private readonly StackPanel rows = new() { Spacing = 10 };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox formats = new() { ItemsSource = PluginFormats.Supported, MinWidth = 104 };
    private readonly TextBox directory = new() { Watermark = "VST3 安装目录" };
    private readonly TextBox source = new() { Watermark = "GitHub、GitLab 或 Codeberg 仓库地址" };
    private readonly CancellationTokenSource lifetime = new();

    public LibraryWindow(LibraryStore store)
    {
        this.store = store;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AOSP/1.1");
        var clients = PluginFormats.Supported.ToDictionary(f => f, f => new ReleaseClient(http, f));
        library = new PluginLibrary(store, (format, repo, token) => clients[format].GetLatestAsync(repo, token));

        formats.SelectionChanged += (_, _) =>
        {
            if (formats.SelectedItem is not PluginFormat format) return;
            directory.Watermark = $"{format} 安装目录";
            try { directory.Text = store.DirectoryFor(format); }
            catch (Exception ex) { directory.Clear(); message.Text = ex.Message; }
            Render();
        };
        DockPanel.SetDock(formats, Dock.Left);
        formats.Margin = new Thickness(0, 0, 10, 0);
        installer = new PluginInstaller(http);
        Title = "AOSP · 插件管理器";
        Width = 860;
        Height = 620;
        MinWidth = 640;
        MinHeight = 460;
        var header = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                Line(new TextBlock { Text = "AOSP   /   插件管理器", FontSize = 26, FontWeight = FontWeight.Bold },
                    ActionButton("检查更新", Refresh)),
                Line(new DockPanel { Children = { formats, directory } }, ActionButton("保存目录", async () =>
                {
                    if (library.HasPendingInstalls) throw new InvalidOperationException("请等待安装完成。");
                    store.SelectFormat((PluginFormat)formats.SelectedItem!, directory.Text ?? "");
                    directory.Text = store.InstallDirectory;
                    await Refresh();
                })),
                Line(source, ActionButton("添加订阅", async () =>
                {
                    store.Add(Repository.Parse(source.Text ?? ""));
                    source.Clear();
                    await Refresh();
                })),
                status, message
            }
        };
        DockPanel.SetDock(header, Dock.Top);
        Content = new DockPanel
        {
            Margin = new Thickness(24),
            Children = { header, new ScrollViewer { Content = rows } }
        };
        library.Changed += Render;
        Opened += async (_, _) =>
        {
            try { formats.SelectedItem = store.Target.Format; await Refresh(); }
            catch (Exception ex) { message.Text = ex.Message; }
        };
        Closing += (_, e) =>
        {
            if (!library.HasPendingInstalls) return;
            e.Cancel = true;
            message.Text = "请取消任务或等待安装完成后退出。";
        };
        Closed += (_, _) => { lifetime.Cancel(); http.Dispose(); };
    }

    private Task Refresh() => library.CheckAsync(lifetime.Token, force: true);

    private static DockPanel Line(Control content, Control actions)
    {
        DockPanel.SetDock(actions, Dock.Right);
        actions.Margin = new Thickness(12, 0, 0, 0);
        return new DockPanel { Children = { actions, content } };
    }

    private Button ActionButton(string label, Func<Task> run, bool enabled = true)
    {
        var button = new Button { Content = label, IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center };
        button.Click += async (_, _) =>
        {
            message.Text = "";
            try { await run(); }
            catch (OperationCanceledException) { message.Text = "任务已取消。"; }
            catch (Exception ex) { message.Text = ex.Message; }
        };
        return button;
    }

    private void Render()
    {
        formats.IsEnabled = !library.HasPendingInstalls;
        bool pending = !Equals(formats.SelectedItem, library.Format);
        status.Text = library.ConfigurationError ?? (pending ? "点击「保存目录」切换插件格式。" :
            library.Checking ? "正在检查更新…" :
            $"{library.Format}   ·   {library.Plugins.Count} 个订阅   ·   安装前请关闭音频宿主程序");
        rows.Children.Clear();
        foreach (var plugin in library.Plugins)
        {
            var release = plugin.Release;
            var destination = library.Directory;
            int position = library.QueuePosition(plugin);
            bool active = library.Installing == plugin;
            bool busy = active || position > 0;
            string label = active ? $"取消 {library.Percent}%" : position > 0 ? $"取消排队 ({position})"
                : plugin.HasUpdate ? "更新" : plugin.LocalVersion == null ? "安装" : "重新安装";
            var install = ActionButton(label, async () =>
            {
                if (busy) { library.Cancel(plugin); return; }
                var files = await library.InstallAsync(installer, plugin, release!, destination, lifetime.Token);
                message.Text = $"已安装 {string.Join(", ", files)}";
            }, busy || (!pending && release?.Asset != null && plugin.Error == null && library.ConfigurationError == null));
            var remove = ActionButton("移除订阅", async () =>
            {
                store.Remove(plugin.Repository);
                await Refresh();
            }, !busy);
            var info = new StackPanel
            {
                Spacing = 5,
                Children =
                {
                    new TextBlock { Text = plugin.Repository.Key, FontSize = 17, FontWeight = FontWeight.SemiBold,
                        TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = $"本地 {plugin.LocalVersion ?? "—"}    最新 {release?.Version ?? "—"}" },
                    new TextBlock { Text = plugin.Error ?? release?.Asset?.Name ??
                        (library.Checking ? "正在查询…" : "没有适用于当前平台的安装包"), TextWrapping = TextWrapping.Wrap }
                }
            };
            rows.Children.Add(new Border
            {
                BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16),
                Child = Line(info, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { install, remove } })
            });
        }
    }
}
