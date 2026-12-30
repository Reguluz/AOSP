using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Aosp.Core;

namespace Aosp.Desktop;

public sealed partial class LibraryWindow : Window
{
    public static string CurrentVersion { get; } = AppVersion.FromAssembly(typeof(LibraryWindow).Assembly);
    private readonly HttpClient http;
    private readonly PluginLibrary library;
    private readonly AppUpdateChecker appUpdate;
    private readonly PluginInstaller installer;
    private readonly LibraryStore store;
    private readonly CancellationTokenSource lifetime = new();
    private readonly DispatcherTimer timer = new();
    private readonly Dictionary<PluginStatus, DesktopTile> tiles = [];
    private readonly Grid root = new();
    private readonly Grid main = new() { RowDefinitions = new("52,78,*,52,34") };
    private readonly DesktopTile suiteCard;
    private readonly UniformGrid items = new() { Columns = 2, VerticalAlignment = VerticalAlignment.Top };
    private readonly ScrollViewer scroll = new() { Margin = new(22, 0, 10, 0) };
    private readonly TextBox search = new()
    {
        Height = 36,
        Padding = new(31, 0, 30, 0),
        Background = Brush.Parse("#0C0D10"),
        BorderBrush = Stroke,
        VerticalContentAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock status = Text("", 12, Dim), paths = Text("", 13, Dim), formats = Text(""), emptyText = Text("", 15);
    private readonly Border light = Dot(Link);
    private readonly StackPanel empty = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Spacing = 15
    };
    private readonly Button about, available, unavailable, all, installed, updates, cards, rows, clear, check, add, settings, json, change, errors, emptyAction, badge;
    private Button selected;
    private readonly Dictionary<Button, ReleasePlatform> platforms = [];
    private ReleasePlatform platform;
    private bool compact;

    public LibraryWindow(LibraryStore store, HttpMessageHandler? handler = null, string? currentVersion = null)
    {
        this.store = store;
        store.InitializeLanguage();
        RequestedThemeVariant = ThemeVariant.Dark;
        Background = BaseColor;
        Foreground = Ink;
        FontSize = 13;
        Width = 1000;
        Height = 525;
        MinWidth = 812;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        http = handler == null ? new HttpClient() : new HttpClient(handler);
        http.Timeout = TimeSpan.FromSeconds(40);
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"AOSP/{CurrentVersion}");
        var clients = PluginFormats.Supported.ToDictionary(f => f, f => new ReleaseClient(http, f));
        library = new PluginLibrary(store, (format, repo, token) => clients[format].GetLatestAsync(repo, token));
        appUpdate = new AppUpdateChecker(currentVersion ?? CurrentVersion, ReleaseClient.ForAppUpdates(http).GetLatestAsync);
        installer = new PluginInstaller(http);

        using var icon = typeof(LibraryWindow).Assembly.GetManifestResourceStream("Aosp.Desktop.Aosp.png")!;
        var logo = new Bitmap(icon);
        Icon = new WindowIcon(logo);
        about = ButtonFor("AOSP", ShowAbout, plain: true);
        about.FontSize = 21;
        about.FontWeight = FontWeight.Black;
        about.Foreground = Ink;
        var brand = Row(new Image { Source = logo, Width = 27, Height = 27, Margin = new(0, 0, 10, 0) }, about);
        var title = Text("ALLIANCE OF OPEN-SOURCE SOUND PLUGINS", 12, Dim);
        title.FontFamily = Mono;
        title.LetterSpacing = 0.65;
        title.Margin = new(20, 0, 12, 0);
        settings = Symbol("⚙", Labels.Settings, Preferences, true);
        settings.Width = 50;
        settings.Height = 50;
        settings.FontSize = 21;
        badge = ButtonFor("", ShowUpdate, accent: true);
        badge.Height = 28;
        badge.Margin = new(10, 0, 0, 0);
        Button Filter()
        {
            var button = ButtonFor("", null);
            button.Padding = new(6, 0);
            button.Click += (_, _) => { selected = button; scroll.ScrollToHome(); Render(); };
            return button;
        }
        selected = available = Filter();
        unavailable = Filter();
        all = Filter();
        installed = Filter();
        updates = Filter();
        foreach (var os in new[] { ReleasePlatform.Win, ReleasePlatform.Mac, ReleasePlatform.Linux })
        {
            var button = ButtonFor(os.ToString(), () =>
            {
                platform = platform == os ? ReleasePlatform.Unknown : os;
                scroll.ScrollToHome();
                Render();
            });
            button.Padding = new(9, 0);
            if (os == ReleasePlatform.Win) button.Margin = new(12, 0, 0, 0);
            platforms.Add(button, os);
        }
        check = Symbol("", Labels.Check, () => _ = Refresh());
        check.Content = new Avalonia.Controls.Shapes.Path
        {
            Stroke = Ink,
            StrokeThickness = 1,
            Data = Geometry.Parse("M15,6 A7,7 0 1 0 14,12 M15,1 V6 H10")
        };
        check.Margin = new(12, 0, 0, 0);
        cards = Symbol("", Labels.Cards, () => SwitchView(false));
        cards.Content = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 H6 V6 H0 Z M8,0 H14 V6 H8 Z M0,8 H6 V14 H0 Z M8,8 H14 V14 H8 Z"),
            [!Avalonia.Controls.Shapes.Shape.FillProperty] = cards[!ForegroundProperty]
        };
        rows = Symbol("", Labels.Rows, () => SwitchView(true));
        rows.Content = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M0,1 H2 M4,1 H16 M0,6 H2 M4,6 H16 M0,11 H2 M4,11 H16"),
            StrokeThickness = 1,
            [!Avalonia.Controls.Shapes.Shape.StrokeProperty] = rows[!ForegroundProperty]
        };
        cards.Margin = new(12, 0, 0, 0);
        var header = Columns("Auto,*,Auto,Auto,Auto", Rule(brand, new(0, 0, 1, 0), new(22, 0)),
            title, Row([.. platforms.Keys, cards, rows]), badge, settings);
        AddRow(0, Rule(header, new(0, 0, 0, 1), new(0)));

        add = ButtonFor("", Subscribe, accent: true);
        clear = Symbol("×", Labels.Clear, search.Clear, true);
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        clear.Width = 28;
        var lens = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M11,6 A5,5 0 1 1 1,6 A5,5 0 1 1 11,6 M10,10 L14,14"),
            Stroke = Dim,
            StrokeThickness = 1,
            Margin = new(10, 11, 0, 0),
            IsHitTestVisible = false
        };
        var find = new Grid { Height = 36, Children = { search, lens, clear } };
        var slot = new Grid { Margin = new(14, 0, 12, 0), Children = { find } };
        slot.SizeChanged += (_, e) => find.Margin = new(Math.Max(0, e.NewSize.Width - 205), 0, 0, 0);
        search.TextChanged += (_, _) => Refilter();
        var toolbar = Columns("Auto,*,Auto", Row(available, unavailable, all, installed, updates, check), slot, add);
        toolbar.Margin = new(22, 0);
        AddRow(1, toolbar);
        suiteCard = SuiteView.Card(p => new DesktopTile(p, library));
        scroll.Content = items;
        emptyAction = ButtonFor("", EmptyClick);
        emptyAction.HorizontalAlignment = HorizontalAlignment.Center;
        emptyText.TextAlignment = TextAlignment.Center;
        empty.Children.Add(emptyText);
        empty.Children.Add(emptyAction);
        AddRow(2, new Grid { Children = { scroll, empty } });
        change = ButtonFor("", Preferences, true);
        change.Foreground = Link;
        paths.FontFamily = Mono;
        formats.Margin = new(10, 0, 16, 0);
        var folder = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M1,2 H7 L9,5 H17 V15 H1 Z M1,6 H17"),
            Stroke = Dim,
            StrokeThickness = 1,
            Width = 18,
            Height = 17,
            VerticalAlignment = VerticalAlignment.Center
        };
        var footer = Rule(Columns("Auto,Auto,*,Auto", folder, formats, paths, change), new(0, 1, 0, 0), new(0));
        footer.Margin = new(22, 0);
        AddRow(3, footer);
        json = ButtonFor("", EditJson, true);
        ToolTip.SetTip(json, store.SubscriptionsPath);
        errors = ButtonFor("", ShowErrors, true);
        errors.Margin = new(0, 0, 14, 0);
        errors.Foreground = Warning;
        json.Height = errors.Height = 27;
        json.FontSize = errors.FontSize = 12;
        var bottom = Rule(Columns("Auto,*,Auto,Auto", light, status, errors, json), new(0, 1, 0, 0), new(22, 0));
        bottom.Background = Brush.Parse("#131418");
        AddRow(4, bottom);
        root.Children.Add(main);
        Content = root;
        ApplyLanguage();
        SizeChanged += (_, _) => UpdateColumns();
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        library.Changed += Render;
        appUpdate.Changed += Render;
        timer.Tick += (_, _) => _ = Refresh(false);
        Opened += (_, _) => { Schedule(true); _ = Refresh(); };
        Closing += OnClosing;
        Closed += (_, _) => { timer.Stop(); lifetime.Cancel(); http.Dispose(); tray?.Dispose(); };
        Render();

        void AddRow(int index, Control control)
        {
            Grid.SetRow(control, index);
            main.Children.Add(control);
        }
    }

    private void ApplyLanguage()
    {
        Title = Labels.Title;
        Hint(about, Labels.About);
        Hint(settings, Labels.Settings);
        Hint(check, Labels.Refresh);
        foreach (var (button, os) in platforms)
            ToolTip.SetTip(button, Labels.FilterPlatform(os.ToString()));
        Hint(cards, Labels.Cards);
        Hint(rows, Labels.Rows);
        Hint(clear, Labels.Clear);
        search.Watermark = Labels.Search;
        add.Content = "＋  " + Labels.Subscribe;
        change.Content = Labels.ChangePaths;
        json.Content = "{ }  " + Labels.EditJson;
    }

    private void Schedule(bool visible)
    {
        timer.Stop();
        timer.Interval = PluginLibrary.Interval(visible);
        timer.Start();
    }

    private Task Refresh(bool force = true) => Task.WhenAll(
        library.CheckAsync(lifetime.Token, force), appUpdate.CheckAsync(lifetime.Token, force));

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (overlay != null)
        {
            if (e.Key == Key.Escape) { Dismiss(); e.Handled = true; }
            return;
        }
        if (e.Key == Key.F5) _ = Refresh();
        else if (e.Key == Key.Escape) search.Clear();
        else if (e.Key == Key.F && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)
        { search.Focus(); search.SelectAll(); }
        else return;
        e.Handled = true;
    }

    private void UpdateColumns() => items.Columns = compact ? 1 : Math.Clamp((int)((Bounds.Width - 34) / 390), 2, 6);

    private void SwitchView(bool list)
    {
        compact = list;
        UpdateColumns();
        Render();
    }

    private void Render()
    {
        if (lifetime.IsCancellationRequested) return;
        foreach (var removed in tiles.Keys.Except(library.Plugins).ToArray()) tiles.Remove(removed);
        foreach (var plugin in library.Plugins)
        {
            if (!tiles.TryGetValue(plugin, out var tile)) tiles[plugin] = tile = new DesktopTile(plugin, library);
            tile.Compact = compact;
            _ = tile.LoadAsync(http, lifetime.Token, Render);
        }
        int count = library.Plugins.Count(p => p.HasUpdate);
        available.Content = Labels.CompatibleCount(library.Plugins.Count(p => p.AvailableHere == true));
        unavailable.Content = Labels.IncompatibleCount(library.Plugins.Count(p => p.AvailableHere == false));
        all.Content = Labels.AllCount(tiles.Count);
        installed.Content = Labels.InstalledCount(library.Plugins.Count(p => p.HasInstalledFiles));
        updates.Content = Labels.UpdateCount(count);
        foreach (var button in new[] { available, unavailable, all, installed, updates, cards, rows })
            Highlight(button, button == selected || button == (compact ? rows : cards), button == updates && count > 0);
        foreach (var (button, os) in platforms) Highlight(button, os == platform, false);
        check.IsEnabled = !library.Checking && !appUpdate.Checking;
        badge.IsVisible = appUpdate.HasUpdate;
        if (appUpdate.HasUpdate && appUpdate.LatestRelease is { } release)
        {
            badge.Content = Labels.AppUpdateBadge(release.Version);
            Hint(badge, Labels.AppUpdateBadgeTip(appUpdate.CurrentVersion, release.Version));
        }
        updateSection?.Invoke();
        UpdateMenu(count);
        formats.Text = library.FormatSummary;
        paths.Text = library.Targets.Count > 1 ? Labels.FolderCount(library.Targets.Count) : library.Directory;
        ToolTip.SetTip(paths, string.Join("\n", library.Targets.Select(t => $"{t.Format} · {t.Directory}")));
        int failures = library.Plugins.Count(p => p.Error != null);
        int failed = tiles.Values.Count(t => t.InstallError != null);
        errors.IsVisible = failed > 0;
        errors.Content = Labels.Errors(failed);
        status.Text = library.ConfigurationError ?? (library.Checking ? Labels.CheckingUpdates :
            library.LastCheck == null ? Labels.Preparing : Labels.LastCheck(library.LastCheck) +
            (failures > 0 ? Labels.FailedCount(failures) : count > 0 ? Labels.AvailableCount(count) : Labels.AutoCheck));
        if (library.Installing is { } active && tiles.TryGetValue(active, out var current))
        {
            int waiting = tiles.Values.Count(t => t.QueuePosition > 0);
            status.Text = $"{current.Name}  ·  {current.TransferLabel}" + (waiting > 0 ? Labels.WaitingCount(waiting) : "");
        }
        ToolTip.SetTip(status, status.Text);
        light.Background = library.ConfigurationError != null || failures + failed > 0 ? Warning :
            library.Checking || library.HasPendingInstalls ? Blue : Brushes.MediumAquamarine;
        Refilter();
    }

    private void Refilter()
    {
        var query = search.Text?.Trim() ?? "";
        clear.IsVisible = search.Text?.Length > 0;
        var candidates = library.Plugins.Where(p => selected == available ? p.AvailableHere == true :
            selected == unavailable ? p.AvailableHere == false : selected == all ||
            (selected == installed ? p.HasInstalledFiles : p.HasUpdate)).Select(p => tiles[p]);
        var matches = SuiteView.Filter(candidates, query, platform, selected == all || selected == available, suiteCard);
        var index = 0;
        foreach (var tile in matches)
        {
            var view = tile.View(TileView);
            if (index == items.Children.Count) items.Children.Add(view);
            else if (items.Children[index] != view)
            {
                // An existing card can move earlier after filtering.
                items.Children.Remove(view);
                items.Children.Insert(index, view);
            }
            index++;
        }
        while (items.Children.Count > index) items.Children.RemoveAt(items.Children.Count - 1);
        empty.IsVisible = items.Children.Count == 0;
        emptyText.Text = library.ConfigurationError != null ? Labels.BadConfig :
            query.Length > 0 || platform != ReleasePlatform.Unknown ? Labels.NoMatch : selected == updates ? Labels.UpToDate :
            selected == installed ? Labels.NoLocal : tiles.Count == 0 || selected == all ? Labels.NoSubscriptions :
            library.Checking ? Labels.CheckingUpdates : selected == available ? Labels.NoAvailable : Labels.NoUnavailable;
        emptyAction.Content = library.ConfigurationError != null ? Labels.Reload : tiles.Count == 0 ? Labels.Subscribe : Labels.ViewAll;
    }

    private void EmptyClick()
    {
        if (library.ConfigurationError != null) _ = Refresh();
        else if (tiles.Count == 0) Subscribe();
        else { platform = ReleasePlatform.Unknown; search.Clear(); selected = all; Render(); }
    }
}
