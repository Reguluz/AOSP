using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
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
    private readonly HttpClient http;
    private static readonly IBrush Accent = Brush.Parse("#87D9FF");
    private static readonly IBrush Muted = Brush.Parse("#ACBBD0");
    private readonly DockPanel main;
    private readonly PluginLibrary library;
    private readonly PluginInstaller installer;
    private readonly LibraryStore store;
    private readonly StackPanel rows = new() { Spacing = 10 };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox source = new() { Watermark = "GitHub、GitLab 或 Codeberg 仓库地址" };
    private readonly CancellationTokenSource lifetime = new();

    public LibraryWindow(LibraryStore store, HttpMessageHandler? handler = null)
    {
        this.store = store;
        RequestedThemeVariant = ThemeVariant.Dark;
        Background = Brush.Parse("#101722");
        Foreground = Brush.Parse("#F2F6FC");
        http = handler == null ? new HttpClient() : new HttpClient(handler);
        http.Timeout = TimeSpan.FromSeconds(60);
        status.Foreground = Accent;
        message.Foreground = Muted;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AOSP/1.1");
        var clients = PluginFormats.Supported.ToDictionary(f => f, f => new ReleaseClient(http, f));
        library = new PluginLibrary(store, (format, repo, token) => clients[format].GetLatestAsync(repo, token));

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
                Line(new StackPanel { Spacing = 2, Children =
                    {
                        new TextBlock { Text = "AOSP", FontSize = 30, FontWeight = FontWeight.Bold },
                        new TextBlock { Text = "Alliance of Open-source Sound Plugins", Foreground = Muted }
                    }},
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children =
                    {
                        ActionButton("偏好设置", Preferences), ActionButton("检查更新", Refresh)
                    }}),
                new Separator { Margin = new Thickness(0, 4) },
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
        main = new DockPanel
        {
            Margin = new Thickness(24),
            Children = { header, new ScrollViewer { Content = rows } }
        };
        Content = main;
        library.Changed += Render;
        Opened += async (_, _) =>
        {
            try { await Refresh(); }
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

    private Task Preferences()
    {
        var fields = new List<Func<FormatPreference>>();
        var panel = new StackPanel { Spacing = 14 };
        var error = new TextBlock { Foreground = Brushes.Salmon, TextWrapping = TextWrapping.Wrap };
        foreach (var preference in store.Preferences())
        {
            var format = preference.Format;
            var enabled = new CheckBox { Content = format.ToString(), IsChecked = preference.Enabled, FontWeight = FontWeight.Bold };
            var paths = new TextBox { AcceptsReturn = true, MinHeight = 64, MaxHeight = 126,
                Text = preference.Text, Watermark = $"{format} 安装目录" };
            var add = ActionButton("添加目录…", async () =>
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    { Title = $"添加 {format} 安装目录", AllowMultiple = true });
                foreach (var folder in folders)
                {
                    if (folder.TryGetLocalPath() is { } path)
                        paths.Text = (paths.Text?.Trim() + Environment.NewLine + path).Trim();
                }
            });
            var reset = ActionButton("恢复默认", () => { paths.Text = format.DefaultPath(); return Task.CompletedTask; });
            panel.Children.Add(Card(new StackPanel { Spacing = 10, Children =
            {
                Line(enabled, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { reset, add } }),
                paths
            }}));
            fields.Add(() => FormatPreference.FromText(format, enabled.IsChecked == true, paths.Text));
        }
        var title = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 20), Children =
        {
            new TextBlock { Text = "偏好设置", FontSize = 26, FontWeight = FontWeight.Bold },
            new TextBlock { Text = "勾选需要安装的格式。每行填写一个完整路径，安装时会写入该格式下的所有目录。",
                Foreground = Muted, TextWrapping = TextWrapping.Wrap }
        }};
        var save = ActionButton("保存设置", async () =>
        {
            try
            {
                if (library.HasPendingInstalls) throw new InvalidOperationException("请等待安装任务完成。");
                store.SavePreferences(fields.Select(field => field()));
                Content = main;
                await Refresh();
            }
            catch (Exception ex) { error.Text = ex.Message; }
        });
        save.Classes.Add("accent");
        var cancel = ActionButton("取消", () => { Content = main; return Task.CompletedTask; });
        var footer = Line(error, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, save } });
        footer.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(24), Children = { title, footer, new ScrollViewer { Content = panel } } };
        return Task.CompletedTask;
    }

    private static Border Card(Control content) => new()
    {
        Background = Brush.Parse("#192535"), BorderBrush = Brush.Parse("#314055"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10), Padding = new Thickness(18), Child = content
    };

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
        status.Text = library.ConfigurationError ?? (library.Checking ? "正在检查更新…" :
            $"{library.FormatSummary}   ·   {library.Plugins.Count} 个订阅   ·   安装前请关闭音频宿主程序");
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
            }, busy || (release?.Asset != null && plugin.Error == null && library.ConfigurationError == null));
            install.Classes.Add("accent");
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
                    new TextBlock { Foreground = Accent, Text = plugin.Error ?? release?.FormatSummary ??
                        (library.Checking ? "正在查询…" : "没有适用于当前平台的安装包"), TextWrapping = TextWrapping.Wrap }
                }
            };
            rows.Children.Add(Card(Line(info, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { install, remove } })));
        }
    }
}
