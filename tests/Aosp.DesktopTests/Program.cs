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
    var selector = controls.OfType<ComboBox>().Single();
    selector.SelectedItem = PluginFormat.CLAP;
    if (path.Text != PluginFormat.CLAP.DefaultPath()) throw new Exception("CLAP default");
    path.Text = Path.Combine(root.FullName, "clap");
    controls.OfType<Button>().Single(b => Equals(b.Content, "保存目录"))
        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if (store.Target != (PluginFormat.CLAP, path.Text)) throw new Exception("Saved CLAP target");
    selector.SelectedItem = PluginFormat.VST3;
    if (path.Text != root.FullName) throw new Exception("Previous VST3 directory");
    window.Close();
    Console.WriteLine("PASS DesktopTests");
}
finally { root.Delete(true); }
