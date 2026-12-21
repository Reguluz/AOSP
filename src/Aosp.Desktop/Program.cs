using System.Diagnostics;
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
    public static string CurrentVersion { get; } = AppVersion.FromAssembly(typeof(LibraryWindow).Assembly);
    private readonly DockPanel main;
    private readonly PluginLibrary library;
    private readonly AppUpdateChecker appUpdate;
    private readonly PluginInstaller installer;
    private readonly LibraryStore store;
    private readonly StackPanel rows = new() { Spacing = 10 };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox source = new();
    private readonly Button aboutButton;
    private readonly Button appUpdateButton;
    private readonly Button preferencesButton;
    private readonly Button checkButton;
    private readonly Button subscribeButton;
    private readonly CancellationTokenSource lifetime = new();

    public LibraryWindow(LibraryStore store, HttpMessageHandler? handler = null, string? currentVersion = null)
    {
        this.store = store;
        store.InitializeLanguage();
        RequestedThemeVariant = ThemeVariant.Dark;
        Background = Brush.Parse("#101722");
        Foreground = Brush.Parse("#F2F6FC");
        http = handler == null ? new HttpClient() : new HttpClient(handler);
        http.Timeout = TimeSpan.FromSeconds(60);
        status.Foreground = Accent;
        message.Foreground = Muted;
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"AOSP/{CurrentVersion}");
        var clients = PluginFormats.Supported.ToDictionary(f => f, f => new ReleaseClient(http, f));
        library = new PluginLibrary(store, (format, repo, token) => clients[format].GetLatestAsync(repo, token));
        appUpdate = new AppUpdateChecker(currentVersion ?? CurrentVersion, (repo, token) => clients[PluginFormat.VST3].GetLatestAsync(repo, token));

        installer = new PluginInstaller(http);
        aboutButton = ActionButton("AOSP", ShowAbout);
        aboutButton.FontSize = 30;
        aboutButton.FontWeight = FontWeight.Bold;
        aboutButton.Padding = new Thickness(0);
        aboutButton.Background = Brushes.Transparent;
        aboutButton.BorderThickness = new Thickness(0);
        aboutButton.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        appUpdateButton = ActionButton("", OpenAppUpdate);
        appUpdateButton.Classes.Add("accent");
        appUpdateButton.IsVisible = false;
        preferencesButton = ActionButton(Labels.Preferences, Preferences);
        checkButton = ActionButton(Labels.Check, Refresh);
        subscribeButton = ActionButton(Labels.Subscribe, async () =>
        {
            store.Add(Repository.Parse(source.Text ?? ""));
            source.Clear();
            await Refresh();
        });
        ApplyLanguage();
        using (var icon = typeof(LibraryWindow).Assembly.GetManifestResourceStream("Aosp.Desktop.Aosp.png"))
            if (icon != null) Icon = new WindowIcon(icon);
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
                        aboutButton,
                        new TextBlock { Text = "Alliance of Open-source Sound Plugins", Foreground = Muted }
                    }},
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children =
                    {
                        appUpdateButton, preferencesButton, checkButton
                    }}),
                new Separator { Margin = new Thickness(0, 4) },
                Line(source, subscribeButton),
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
        appUpdate.Changed += Render;
        Opened += async (_, _) =>
        {
            try { await Refresh(); }
            catch (Exception ex) { message.Text = ex.Message; }
        };
        Closing += (_, e) =>
        {
            if (!library.HasPendingInstalls) return;
            e.Cancel = true;
            message.Text = Labels.WaitToQuit;
        };
        Closed += (_, _) => { lifetime.Cancel(); http.Dispose(); };
    }

    private void ApplyLanguage()
    {
        Title = Labels.Title;
        ToolTip.SetTip(aboutButton, Labels.About);
        source.Watermark = Labels.Source;
        preferencesButton.Content = Labels.Preferences;
        checkButton.Content = Labels.Check;
        subscribeButton.Content = Labels.Subscribe;
        message.Text = "";
    }

    private Task ShowAbout()
    {
        var heading = Line(new TextBlock { Text = Labels.About, FontSize = 26, FontWeight = FontWeight.Bold },
            ActionButton(Labels.Ok, () => { Content = main; aboutButton.Focus(); return Task.CompletedTask; }));
        DockPanel.SetDock(heading, Dock.Top);
        heading.Margin = new Thickness(0, 0, 0, 16);
        string updateText = appUpdate.Checking ? Labels.CheckingAppUpdate
            : appUpdate.Error != null ? Labels.AppUpdateCheckFailed(appUpdate.Error)
            : appUpdate.HasUpdate && appUpdate.LatestRelease is { } latest ? Labels.AppUpdateFound(latest.Version)
            : appUpdate.LastCheck is { } checkedAt ? Labels.AppUpToDate(checkedAt)
            : Labels.AppUpdateIdle;
        var versionRow = new StackPanel { Spacing = 4, Children =
        {
            new TextBlock { Text = Labels.AppVersionLabel(appUpdate.CurrentVersion), FontWeight = FontWeight.SemiBold },
            new TextBlock { Text = updateText, Foreground = Muted, TextWrapping = TextWrapping.Wrap }
        }};
        Control versionHeader = appUpdate.HasUpdate
            ? Line(versionRow, ActionButton(Labels.OpenReleasePage, OpenAppUpdate))
            : versionRow;
        var body = new StackPanel { Spacing = 16, Children =
        {
            versionHeader,
            new TextBlock { Text = Labels.Introduction, Foreground = Accent, TextWrapping = TextWrapping.Wrap }
        }};
        foreach (var paragraph in ProjectAgreement.Text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
            body.Children.Add(new TextBlock { Text = paragraph, TextWrapping = TextWrapping.Wrap });
        Content = new DockPanel { Margin = new Thickness(24), Children =
            { heading, new ScrollViewer { Content = body } } };
        return Task.CompletedTask;
    }

    private Task OpenAppUpdate()
    {
        if (appUpdate.LatestRelease is not { } release) return Task.CompletedTask;
        var uri = new Uri(release.Url);
        if (uri.Scheme != "https") throw new InvalidDataException(Labels.BadUrl);
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return Task.CompletedTask;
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
                Text = preference.Text, Watermark = Labels.Folder(format) };
            var add = ActionButton(Labels.AddFolder, async () =>
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    { Title = Labels.PickFolder(format), AllowMultiple = true });
                foreach (var folder in folders)
                {
                    if (folder.TryGetLocalPath() is { } path)
                        paths.Text = (paths.Text?.Trim() + Environment.NewLine + path).Trim();
                }
            });
            var reset = ActionButton(Labels.Reset, () => { paths.Text = format.DefaultPath(); return Task.CompletedTask; });
            panel.Children.Add(Card(new StackPanel { Spacing = 10, Children =
            {
                Line(enabled, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { reset, add } }),
                paths
            }}));
            fields.Add(() => FormatPreference.FromText(format, enabled.IsChecked == true, paths.Text));
        }
        var language = new ComboBox
        {
            ItemsSource = Labels.Languages, SelectedIndex = Labels.LanguageIndex, Width = 148
        };
        var title = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 20), Children =
        {
            new TextBlock { Text = Labels.Preferences, FontSize = 26, FontWeight = FontWeight.Bold },
            Line(new TextBlock { Text = Labels.LanguageField, VerticalAlignment = VerticalAlignment.Center }, language),
            new TextBlock { Text = Labels.PathHelp,
                Foreground = Muted, TextWrapping = TextWrapping.Wrap }
        }};
        var save = ActionButton(Labels.Save, async () =>
        {
            try
            {
                if (library.HasPendingInstalls) throw new InvalidOperationException(Labels.Wait);
                var selected = Labels.LanguageFromIndex(language.SelectedIndex);
                store.SavePreferences(fields.Select(field => field()), selected);
                Labels.Use(selected);
                ApplyLanguage();
                Render();
                Content = main;
                await Refresh();
            }
            catch (Exception ex) { error.Text = ex.Message; }
        });
        save.Classes.Add("accent");
        var cancel = ActionButton(Labels.Cancel, () => { Content = main; return Task.CompletedTask; });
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

    private Task Refresh() => Task.WhenAll(
        library.CheckAsync(lifetime.Token, force: true),
        appUpdate.CheckAsync(lifetime.Token, force: true));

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
            catch (OperationCanceledException) { message.Text = Labels.Cancelled; }
            catch (Exception ex) { message.Text = ex.Message; }
        };
        return button;
    }

    private void Render()
    {
        if (appUpdate.HasUpdate && appUpdate.LatestRelease is { } appRelease)
        {
            appUpdateButton.Content = Labels.AppUpdateBadge(appRelease.Version);
            ToolTip.SetTip(appUpdateButton, Labels.AppUpdateBadgeTip(appUpdate.CurrentVersion, appRelease.Version));
            appUpdateButton.IsVisible = true;
        }
        else
        {
            appUpdateButton.IsVisible = false;
        }
        status.Text = library.ConfigurationError ?? (library.Checking ? Labels.CheckingUpdates :
            Labels.Summary(library.FormatSummary, library.Plugins.Count));
        rows.Children.Clear();
        foreach (var plugin in library.Plugins)
        {
            var release = plugin.Release;
            var destination = library.Directory;
            int position = library.QueuePosition(plugin);
            bool active = library.Installing == plugin;
            bool busy = active || position > 0;
            string label = active ? Labels.CancelProgress(library.Percent) : position > 0 ? Labels.CancelQueue(position)
                : plugin.HasUpdate ? Labels.Update : plugin.LocalVersion == null ? Labels.Install : Labels.Reinstall;
            var install = ActionButton(label, async () =>
            {
                if (busy) { library.Cancel(plugin); return; }
                var files = await library.InstallAsync(installer, plugin, release!, destination, lifetime.Token);
                message.Text = Labels.Success(string.Join(", ", files));
            }, busy || (release?.Asset != null && plugin.Error == null && library.ConfigurationError == null));
            install.Classes.Add("accent");
            var remove = ActionButton(Labels.Remove, async () =>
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
                    new TextBlock { Text = Labels.Versions(plugin.LocalVersion ?? "—", release?.Version ?? "—") },
                    new TextBlock { Foreground = Accent, Text = plugin.Error ?? release?.FormatSummary ??
                        (library.Checking ? Labels.Query : Labels.NoPackage), TextWrapping = TextWrapping.Wrap }
                }
            };
            rows.Children.Add(Card(Line(info, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { install, remove } })));
        }
    }
}
