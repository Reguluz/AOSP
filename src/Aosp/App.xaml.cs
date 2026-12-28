using System.Net;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using Aosp.Core;
using Forms = System.Windows.Forms;

namespace Aosp;

public partial class App : Application
{
    private EventWaitHandle? wake;
    private RegisteredWaitHandle? wakeListener;
    private Forms.NotifyIcon? tray;
    private Forms.ToolStripMenuItem? appUpdateMenuItem;
    private FileStream? executable;
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private readonly CancellationTokenSource lifetime = new();
    private readonly HttpClient http = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(10)
    }) { Timeout = TimeSpan.FromSeconds(40) };
    private MainWindow? window;
    private bool closing;
    private string? notified;
    private string? notifiedAppVersion;
    public static string CurrentVersion { get; } = AppVersion.FromAssembly(typeof(App).Assembly);
    public LibraryStore Store { get; private set; } = null!;
    public PluginLibrary Library { get; private set; } = null!;
    public AppUpdateChecker AppUpdate { get; private set; } = null!;
    public bool Exiting { get; private set; }
    public HttpClient Http => http;
    internal CancellationToken Lifetime => lifetime.Token;

    protected override void OnStartup(StartupEventArgs e)
    {
        CrashReports.Stage = "startup";
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() == "--install-elevated")
        {
            Shutdown(PluginInstaller.RunElevated(e.Args));
            return;
        }
        if (e.Args.FirstOrDefault() == "--uninstall-elevated")
        {
            Shutdown(PluginUninstaller.RunElevated(e.Args));
            return;
        }
        bool background = e.Args.Contains("--background");
        var name = @"Local\AOSP.Show." + WindowsIdentity.GetCurrent().User!.Value;
        wake = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool first);
        if (!first)
        {
            if (!background) wake.Set();
            Shutdown();
            return;
        }

        try
        {
            // A compressed single-file app loads some assemblies by path only on first use.
            // Keep the file in place until exit, including while hidden in the tray.
            executable = File.OpenRead(Environment.ProcessPath!);
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AOSP");
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"AOSP/{CurrentVersion}");
            var releases = PluginFormats.Supported.ToDictionary(f => f, f => new ReleaseClient(http, f));
#if AOSP_WIN10_COMPAT
            var updates = ReleaseClient.ForAppUpdates(http, "win10-x64");
#else
            var updates = ReleaseClient.ForAppUpdates(http);
#endif
            async Task<PluginRelease> Lookup(ReleaseClient client, Repository repo, CancellationToken token)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(25));
                return await client.GetLatestAsync(repo, deadline.Token);
            }
            CrashReports.Stage = "library";
            Configure(new LibraryStore(data, AppContext.BaseDirectory),
                (format, repo, token) => Lookup(releases[format], repo, token),
                updateLookup: (repo, token) => Lookup(updates, repo, token));
            CrashReports.Stage = "tray";
            CreateTray();
            wakeListener = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => Dispatcher.InvokeAsync(ShowLauncher),
                null, Timeout.Infinite, false);
            timer.Tick += (_, _) => Refresh();
            CrashReports.Stage = background ? "background" : "window";
            if (!background) ShowLauncher();
            else
            {
                SetVisibility(false);
                Refresh();
            }
            CrashReports.Stage = "running";
        }
        catch (Exception ex)
        {
            CrashReports.Capture(ex);
            MessageBox.Show(ex.Message, Labels.StartupFailed, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    internal void Configure(LibraryStore store, Func<PluginFormat, Repository, CancellationToken, Task<PluginRelease>> lookup,
        string? currentVersion = null,
        Func<Repository, CancellationToken, Task<PluginRelease>>? updateLookup = null)
    {
        Store = store;
        store.InitializeLanguage();
        Library = new PluginLibrary(store, lookup);
        AppUpdate = new AppUpdateChecker(currentVersion ?? CurrentVersion,
            updateLookup ?? ((repo, ct) => lookup(PluginFormat.VST3, repo, ct)));
    }

    internal void TranslateTray()
    {
        if (tray?.ContextMenuStrip is not { } menu) return;
        menu.Items[0].Text = Labels.Open;
        menu.Items[2].Text = Labels.Check;
        menu.Items[4].Text = Labels.Quit;
        UpdateTray(notify: false);
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip { ShowImageMargin = false };
        menu.Items.Add(Labels.Open, null, (_, _) => ShowLauncher());
        appUpdateMenuItem = new Forms.ToolStripMenuItem { Visible = false };
        appUpdateMenuItem.Click += (_, _) => ShowAppUpdate();
        menu.Items.Add(appUpdateMenuItem);
        menu.Items.Add(Labels.Check, null, (_, _) => Refresh(true));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Labels.Quit, null, (_, _) => Quit());
        tray = new Forms.NotifyIcon
        {
            Text = Labels.Tray,
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowLauncher(); };
        tray.BalloonTipClicked += (_, _) => ShowLauncher();
    }

    public void ShowLauncher()
    {
        if (closing) return;
        window ??= new MainWindow(this);
        if (!window.IsVisible)
        {
            window.Show();
            SetVisibility(true);
            Refresh(true);
        }
        window.Activate();
    }

    public void ShowAppUpdate()
    {
        if (closing) return;
        ShowLauncher();
        window?.ShowAppUpdateDialog();
    }

    public void SetVisibility(bool visible)
    {
        timer.Stop();
        timer.Interval = PluginLibrary.Interval(visible);
        timer.Start();
    }

    public async void Refresh(bool force = false)
    {
        if (closing) return;
        await Task.WhenAll(Library.CheckAsync(lifetime.Token, force), AppUpdate.CheckAsync(lifetime.Token, force));
        UpdateTray(notify: true);
    }

    public async void CheckAppUpdate(bool force = true)
    {
        if (closing) return;
        await AppUpdate.CheckAsync(lifetime.Token, force);
        UpdateTray(notify: true);
    }

    private void UpdateTray(bool notify)
    {
        if (closing || tray == null) return;
        var appRelease = AppUpdate.HasUpdate ? AppUpdate.LatestRelease : null;
        var updates = Library.Plugins.Where(p => p.HasUpdate && p.Error == null).ToArray();
        if (appUpdateMenuItem != null)
        {
            appUpdateMenuItem.Visible = appRelease != null;
            if (appRelease != null) appUpdateMenuItem.Text = Labels.TrayAppUpdateItem(appRelease.Version);
        }

        string text = (appRelease != null, updates.Length > 0) switch
        {
            (true, true) => Labels.TrayAppAndPlugins(appRelease!.Version, updates.Length),
            (true, false) => Labels.TrayAppUpdate(appRelease!.Version),
            (false, true) => Labels.TrayUpdates(updates.Length),
            _ => Labels.Tray
        };
        tray.Text = text.Length <= 63 ? text : text[..63];

        if (!notify || Library.Checking || AppUpdate.Checking) return;
        var signature = string.Join("|", updates.Select(p => p.Repository.Key + "@" + p.Release!.Version));
        bool newApp = appRelease != null && notifiedAppVersion != appRelease.Version;
        bool newPlugins = updates.Length != 0 && notified != signature;
        string separator = Labels.Language == Labels.English ? ", " : "、";
        if (window?.IsVisible != true && (newApp || newPlugins))
        {
            if (newApp && newPlugins)
                tray.ShowBalloonTip(4000, Labels.AppAndPluginsUpdatesTitle,
                    Labels.AppAndPluginsUpdatesBody(appRelease!.Version, string.Join(separator, updates.Take(3).Select(p => p.Repository.Name))),
                    Forms.ToolTipIcon.Info);
            else if (newApp)
                tray.ShowBalloonTip(4000, Labels.AppUpdateTitle,
                    Labels.AppUpdateBalloonBody(appRelease!.Version, AppUpdate.CurrentVersion),
                    Forms.ToolTipIcon.Info);
            else
                tray.ShowBalloonTip(4000, Labels.UpdatesAvailable,
                    string.Join(separator, updates.Take(4).Select(p => p.Repository.Name)),
                    Forms.ToolTipIcon.Info);
        }
        if (AppUpdate.Error == null) notifiedAppVersion = appRelease?.Version;
        notified = signature;
    }

    public async Task<string[]> InstallAsync(PluginStatus plugin, PluginRelease release, string directory)
    {
        try
        {
            return await Library.InstallAsync(new PluginInstaller(http), plugin, release, directory, lifetime.Token);
        }
        finally
        {
            if (!Library.HasPendingInstalls && !Exiting)
            {
                if (closing) FinishExit();
                else Refresh();
            }
        }
    }

    public async Task UninstallAsync(PluginStatus plugin, UninstallTarget[] approved)
    {
        try
        {
            await Library.UninstallAsync(new PluginUninstaller(), plugin, approved, lifetime.Token);
        }
        finally
        {
            if (!Library.HasPendingInstalls && !Exiting)
            {
                if (closing) FinishExit();
                else Refresh();
            }
        }
    }

    public void Quit()
    {
        if (closing) return;
        closing = true;
        timer.Stop();
        lifetime.Cancel();
        if (!Library.HasPendingInstalls) FinishExit();
        else if (tray != null) tray.Text = Labels.Cleanup;
    }

    private void FinishExit()
    {
        if (Exiting) return;
        Exiting = true;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CrashReports.Stage = "exit";
        Exiting = true;
        timer.Stop();
        wakeListener?.Unregister(null);
        wake?.Dispose();
        lifetime.Cancel();
        if (tray != null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Icon?.Dispose();
            tray.Dispose();
        }
        http.Dispose();
        lifetime.Dispose();
        executable?.Dispose();
        base.OnExit(e);
    }
}
