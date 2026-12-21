using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Aosp.Core;

namespace Aosp.Desktop;

public sealed partial class LibraryWindow
{
    private TrayIcon? tray;
    private bool quitting;
    private readonly NativeMenuItem openMenu = new(), checkMenu = new(), quitMenu = new(), updateMenu = new();

    internal void AttachMenuBar(Application app, IClassicDesktopStyleApplicationLifetime desktop)
    {
        void Restore()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }
        openMenu.Click += (_, _) => Restore();
        checkMenu.Click += (_, _) => _ = Refresh();
        quitMenu.Click += (_, _) => Quit();
        updateMenu.Click += (_, _) => { Restore(); ShowUpdate(); };
        var menu = new NativeMenu { Items = { openMenu, updateMenu, checkMenu, new NativeMenuItemSeparator(), quitMenu } };
        updateMenu.Header = Labels.AppUpdateTitle;
        tray = new TrayIcon { Icon = Icon, Menu = menu, IsVisible = true };
        TrayIcon.SetIcons(app, new TrayIcons { tray });
        UpdateMenu(0);
        if (app.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activation)
            activation.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) Restore(); };
        if (desktop.Args?.Contains("--background") == true)
        {
            void HideOnce(object? sender, EventArgs args)
            {
                Opened -= HideOnce;
                Dispatcher.UIThread.Post(HideToMenu);
            }
            Opened += HideOnce;
        }
    }

    private void UpdateMenu(int count)
    {
        if (tray == null) return;
        openMenu.Header = count > 0 ? $"{Labels.Open}  ·  {Labels.UpdateCount(count)}" : Labels.Open;
        checkMenu.Header = Labels.Check;
        quitMenu.Header = Labels.Quit;
        var release = appUpdate.HasUpdate ? appUpdate.LatestRelease : null;
        updateMenu.IsVisible = release != null;
        if (release != null) updateMenu.Header = Labels.TrayAppUpdateItem(release.Version);
        tray.ToolTipText = (release != null, count > 0) switch
        {
            (true, true) => Labels.TrayAppAndPlugins(release!.Version, count),
            (true, false) => Labels.TrayAppUpdate(release!.Version),
            (false, true) => Labels.TrayUpdates(count),
            _ => Labels.Tray
        };
    }

    private void HideToMenu()
    {
        Hide();
        Schedule(false);
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!quitting && tray != null && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            HideToMenu();
        }
        else if (library.HasPendingInstalls)
        {
            e.Cancel = true;
            if (!IsVisible) Show();
            Dismiss();
            Info(Labels.Busy, Labels.WaitToQuit);
        }
    }

    private void Quit()
    {
        if (library.HasPendingInstalls)
        {
            if (!IsVisible) Show();
            Dismiss();
            Info(Labels.Busy, Labels.WaitToQuit);
            return;
        }
        quitting = true;
        Close();
    }
}

internal static class MacLogin
{
    private const string Label = "com.reguluz.aosp.login";
    private static string FileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "LaunchAgents", Label + ".plist");
    public static bool Enabled => OperatingSystem.IsMacOS() && File.Exists(FileName);

    public static void Set(bool enabled)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        if (!enabled) { File.Delete(FileName); return; }
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException(Labels.FileFailed);
        var plist = new XDocument(new XElement("plist", new XAttribute("version", "1.0"),
            new XElement("dict", new XElement("key", "Label"), new XElement("string", Label),
                new XElement("key", "ProgramArguments"), new XElement("array",
                    new XElement("string", executable), new XElement("string", "--background")),
                new XElement("key", "RunAtLoad"), new XElement("true"))));
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        plist.Save(FileName);
    }
}
