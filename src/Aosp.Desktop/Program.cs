using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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
            var window = new LibraryWindow(new LibraryStore(root, root));
            desktop.MainWindow = window;
            if (OperatingSystem.IsMacOS()) window.AttachMenuBar(this, desktop);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
