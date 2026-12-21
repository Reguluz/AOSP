using System.Globalization;
using Aosp.Core;
using Aosp.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions
    { UseHeadlessDrawing = false }).SetupWithoutStarting();
var root = Directory.CreateTempSubdirectory("aosp-ui-");
try
{
    var original = CultureInfo.CurrentUICulture;
    foreach (var (locale, expected) in new[] { ("zh-CN", "zh-CN"), ("zh-SG", "zh-CN"),
        ("zh-Hans", "zh-CN"), ("zh-TW", "en"), ("zh-Hant", "en"), ("ja", "ja"), ("ja-JP", "ja"), ("en-GB", "en"), ("fr-FR", "en"), ("", "en") })
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(locale);
        var folder = root.CreateSubdirectory("locale-" + locale).FullName;
        var fresh = new LibraryStore(folder, folder);
        fresh.InitializeLanguage();
        if (Labels.Language != expected) throw new Exception($"Unexpected language for {locale}");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(expected == "en" ? "zh-CN" : "fr-FR");
        new LibraryStore(folder, folder).InitializeLanguage();
        if (Labels.Language != expected) throw new Exception("Detection repeated after launch");
    }
    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
    var store = new LibraryStore(root.FullName, root.FullName);
    File.WriteAllText(store.SubscriptionsPath, "[]");
    var window = new LibraryWindow(store);
    window.Show();
    CultureInfo.CurrentUICulture = original;
    T[] Controls<T>() => window.GetVisualDescendants().OfType<T>().ToArray();
    void Click(string label)
    {
        Controls<Button>().Single(b => Equals(b.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
    Click("AOSP");
    if (!Controls<TextBlock>().Any(t => t.Text?.Contains("每个项目均保留原有许可证") == true))
        throw new Exception("Chinese project agreement");
    Click("知道了");
    TextBox PathBox(string format) => Controls<TextBox>().Single(t => t.Watermark == $"{format} 安装目录");
    Click("偏好设置");
    var vst = PathBox("VST3");
    var clap = PathBox("CLAP");
    if (vst.Text != LibraryStore.DefaultDirectory || clap.Text != PluginFormat.CLAP.DefaultPath())
        throw new Exception("Default folders");
    var extra = Path.Combine(root.FullName, "second");
    vst.Text = root.FullName + Environment.NewLine + extra;
    clap.Text = Path.Combine(root.FullName, "clap");
    Controls<CheckBox>().Single(c => Equals(c.Content, "CLAP")).IsChecked = true;
    Click("保存设置");
    if (store.Targets().Length != 3 || store.Targets()[1].Directory != extra ||
        store.Targets()[2] != new InstallTarget(PluginFormat.CLAP, clap.Text!)) throw new Exception("Saved targets");
    Click("偏好设置");
    if (PathBox("VST3").Text != vst.Text || PathBox("CLAP").Text != clap.Text) throw new Exception("Reload paths");
    foreach (var box in Controls<CheckBox>()) box.IsChecked = false;
    Click("保存设置");
    if (store.Targets().Length != 3 || Controls<CheckBox>().Length == 0) throw new Exception("Reject empty selection");
    Click("取消");
    Click("偏好设置");
    Controls<ComboBox>().Single().SelectedIndex = 1;
    Click("保存设置");
    Click("AOSP");
    var agreement = string.Join("\n", Controls<TextBlock>().Select(t => t.Text));
    if (!agreement.Contains("Each project keeps its original license.") || agreement.Contains("**")
        || agreement.Contains("简体中文") || !Controls<TextBlock>().Any(t => t.Text == Labels.Introduction))
        throw new Exception("English introduction or agreement");
    Click("OK");
    if (window.Title != "AOSP · Plugin Manager" || store.Language != "en" || store.Targets().Length != 3)
        throw new Exception("Switch language immediately without changing paths");
    window.Close();
    Labels.Use(Labels.Chinese);
    window = new LibraryWindow(new LibraryStore(root.FullName, root.FullName));
    window.Show();
    Click("Preferences");
    if (Controls<ComboBox>().Single().SelectedIndex != 1) throw new Exception("Language after restart");
    Controls<ComboBox>().Single().SelectedIndex = 0;
    Click("Cancel");
    Click("Preferences");
    if (Controls<ComboBox>().Single().SelectedIndex != 1) throw new Exception("Cancelled language change");
    foreach (var box in Controls<CheckBox>()) box.IsChecked = false;
    Click("Save settings");
    if (!Controls<TextBlock>().Any(t => t.Text == "Select at least one plugin format."))
        throw new Exception("English validation error");
    Click("Cancel");
    Click("Preferences");
    Controls<ComboBox>().Single().SelectedIndex = 0;
    Click("Save settings");
    if (store.Language != "zh-CN" || window.Title != "AOSP · 插件管理器") throw new Exception("Switch back");
    window.Close();

    var updateWindow = new LibraryWindow(store, new SelfUpdateFeed(), currentVersion: "1.1.0");
    window = updateWindow;
    updateWindow.Show();
    for (int i = 0; i < 300 && !Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, "新版本 v1.2.0")); i++)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(10);
    }
    if (!Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, "新版本 v1.2.0")))
        throw new Exception("Desktop self-update badge missing");
    Click("偏好设置");
    Controls<ComboBox>().Single().SelectedIndex = 1;
    Click("保存设置");
    if (!Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, "Update v1.2.0")))
        throw new Exception("English desktop self-update badge missing");
    Click("AOSP");
    if (!Controls<TextBlock>().Any(t => t.Text == "AOSP  v1.1.0") ||
        !Controls<TextBlock>().Any(t => t.Text == "Update available: v1.2.0"))
        throw new Exception("About view missing version or update status");
    Click("OK");
    Click("Preferences");
    Controls<ComboBox>().Single().SelectedIndex = 2;
    Click("Save settings");
    if (store.Language != "ja" || window.Title != "AOSP · プラグイン管理")
        throw new Exception("Switch to Japanese failed");
    if (!Controls<Button>().Any(b => b.IsVisible && Equals(b.Content, "新版 v1.2.0")))
        throw new Exception("Japanese desktop self-update badge missing");
    Click("AOSP");
    var jaAgreement = string.Join("\n", Controls<TextBlock>().Select(t => t.Text));
    if (!jaAgreement.Contains("各プロジェクトはそれぞれの元のライセンスを保持します") ||
        !Controls<TextBlock>().Any(t => t.Text == "新バージョン v1.2.0 が利用可能"))
        throw new Exception("Japanese agreement or update status missing");
    Click("OK");
    Click("環境設定");
    Controls<ComboBox>().Single().SelectedIndex = 0;
    Click("設定を保存");
    if (store.Language != "zh-CN" || window.Title != "AOSP · 插件管理器") throw new Exception("Switch back from Japanese");
    if (args is ["--screenshots", var output])
    {
        // Use fictional projects and an offline release feed. No user configuration is read.
        File.WriteAllText(store.SubscriptionsPath, """["StudioDemo/Orbit-Delay","StudioDemo/Glass-EQ","StudioDemo/Mono-Synth"]""");
        store.SavePreferences([new(PluginFormat.VST3, true, ["/home/demo/.vst3", "/home/demo/Audio/VST3"]),
            new(PluginFormat.CLAP, true, ["/home/demo/.clap"])]);
        var demo = new LibraryWindow(store, new DemoFeed());
        window.Close();
        window = demo;
        demo.Show();
        for (int i = 0; i < 300 && !Controls<TextBlock>().Any(t => t.Text?.Contains("3 个订阅") == true); i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        void Capture(string name)
        {
            Dispatcher.UIThread.RunJobs();
            using var bitmap = demo.CaptureRenderedFrame() ?? throw new Exception("Render failed");
            bitmap.Save(Path.Combine(output, name));
        }
        Capture("aosp-main.png");
        Click("偏好设置");
        Capture("aosp-preferences.png");
        Controls<ComboBox>().Single().SelectedIndex = 1;
        Click("保存设置");
        for (int i = 0; i < 300 && !Controls<TextBlock>().Any(t => t.Text?.Contains("Subscriptions: 3") == true); i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        if (!Controls<TextBlock>().Any(t => t.Text?.Contains("CLAP unavailable") == true))
            throw new Exception("English availability message");
        Capture("aosp-main-en.png");
        Click("Preferences");
        Capture("aosp-preferences-en.png");
    }
    window.Close();
    Console.WriteLine("PASS DesktopTests");
}
finally { root.Delete(true); }

sealed class SelfUpdateFeed : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith(".atom"))
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotModified));
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""[{"tag_name":"v1.2.0","assets":[{"name":"AOSP-v1.2.0-win-x64.zip","size":30000000}]}]""")
        });
    }
}

sealed class DemoFeed : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith(".atom"))
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotModified));
        var name = request.RequestUri.Segments[^2].TrimEnd('/');
        var version = name switch { "Orbit-Delay" => "1.4.0", "Glass-EQ" => "2.1.3", _ => "1.0.2" };
        var formats = name == "Glass-EQ" ? "VST3" : "VST3-CLAP";
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent($$$"""[{"tag_name":"v{{{version}}}","assets":[{"name":"{{{name}}}-Linux-{{{formats}}}.zip"}]}]""")
        });
    }
}
