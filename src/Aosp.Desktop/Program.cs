using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Aosp.Core;

namespace Aosp.Desktop;

public sealed class App : Application
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.FirstOrDefault() == "--uninstall-elevated")
        {
            Environment.ExitCode = PluginUninstaller.RunElevated(args);
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new AvaloniaNativePlatformOptions
        {
            // Bypass the suspected OpenGL presentation issue on macOS. Retain
            // software rendering for devices where Metal cannot initialize.
            RenderingMode = [AvaloniaNativeRenderingMode.Metal, AvaloniaNativeRenderingMode.Software]
        });

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AOSP");
            var window = new LibraryWindow(new LibraryStore(root, root));
            desktop.MainWindow = window;
            if (OperatingSystem.IsMacOS()) window.AttachMenuBar(this, desktop);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
