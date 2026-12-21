using Aosp.Core;
using Aosp.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
var root = Directory.CreateTempSubdirectory("aosp-ui-");
try
{
    var store = new LibraryStore(root.FullName, root.FullName);
    File.WriteAllText(store.SubscriptionsPath, "[]");
    var window = new LibraryWindow(store);
    window.Show();
    var controls = window.GetVisualDescendants().ToArray();
    var path = controls.OfType<TextBox>().Single(t => t.Watermark == "VST3 安装目录");
    if (path.Text != LibraryStore.DefaultDirectory) throw new Exception("Initial directory");
    path.Text = root.FullName;
    controls.OfType<Button>().Single(b => Equals(b.Content, "保存目录"))
        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if (store.InstallDirectory != root.FullName) throw new Exception("Save directory");
    window.Close();
    Console.WriteLine("PASS DesktopTests");
}
finally { root.Delete(true); }
