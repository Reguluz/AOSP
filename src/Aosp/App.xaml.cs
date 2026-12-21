using System.Net;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using Aosp.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Aosp;

public partial class App : Application
{
    private EventWaitHandle? wake;
    private RegisteredWaitHandle? wakeListener;
    private Forms.NotifyIcon? tray;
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
    public LibraryStore Store { get; private set; } = null!;
    public PluginLibrary Library { get; private set; } = null!;
    public bool Exiting { get; private set; }
    public HttpClient Http => http;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() == "--install-elevated")
        {
            Shutdown(PluginInstaller.RunElevated(e.Args));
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
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AOSP/1.1.0");
            var releases = PluginFormats.Supported.ToDictionary(f => f, f => new ReleaseClient(http, f));
            Configure(new LibraryStore(data, AppContext.BaseDirectory), async (format, repo, token) =>
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(25));
                return await releases[format].GetLatestAsync(repo, deadline.Token);
            });
            CreateTray();
            wakeListener = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => Dispatcher.InvokeAsync(ShowLauncher),
                null, Timeout.Infinite, false);
            timer.Tick += (_, _) => Refresh();
            if (!background) ShowLauncher();
            else
            {
                SetVisibility(false);
                Refresh();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "AOSP 启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    internal void Configure(LibraryStore store, Func<PluginFormat, Repository, CancellationToken, Task<PluginRelease>> lookup)
    {
        Store = store;
        Library = new PluginLibrary(store, lookup);
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip { ShowImageMargin = false };
        menu.Items.Add("打开 AOSP", null, (_, _) => ShowLauncher());
        menu.Items.Add("检查更新", null, (_, _) => Refresh(true));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 AOSP", null, (_, _) => Quit());
        tray = new Forms.NotifyIcon
        {
            Text = "AOSP · 音频插件",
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

    public void SetVisibility(bool visible)
    {
        timer.Stop();
        timer.Interval = PluginLibrary.Interval(visible);
        timer.Start();
    }

    public async void Refresh(bool force = false)
    {
        if (closing) return;
        await Library.CheckAsync(lifetime.Token, force);
        if (closing || Library.Checking || tray == null) return;
        var updates = Library.Plugins.Where(p => p.HasUpdate && p.Error == null).ToArray();
        tray.Text = updates.Length == 0 ? "AOSP · 音频插件" : $"AOSP · {updates.Length} 个插件可更新";
        var signature = string.Join("|", updates.Select(p => p.Repository.Key + "@" + p.Release!.Version));
        if (window?.IsVisible != true && updates.Length != 0 && notified != signature)
            tray.ShowBalloonTip(4000, "AOSP 有可用更新", string.Join("、", updates.Take(4).Select(p => p.Repository.Name)), Forms.ToolTipIcon.Info);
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

    public void Quit()
    {
        if (closing) return;
        closing = true;
        timer.Stop();
        lifetime.Cancel();
        if (!Library.HasPendingInstalls) FinishExit();
        else if (tray != null) tray.Text = "AOSP · 正在清理安装文件…";
    }

    private void FinishExit()
    {
        if (Exiting) return;
        Exiting = true;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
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

internal static class LoginStartup
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "AOSP";
    private static string Command => $"\"{Environment.ProcessPath}\" --background";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Run);
            return string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Run);
            if (value) key.SetValue(Name, Command);
            else key.DeleteValue(Name, false);
        }
    }
}
