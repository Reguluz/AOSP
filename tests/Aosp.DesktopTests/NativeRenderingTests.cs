using System.Net;
using System.Runtime.ExceptionServices;
using Aosp.Core;
using Aosp.Desktop;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class NativeRenderingTests
{
    public static void Run(bool software = false)
    {
        if (!OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("Native rendering tests require macOS.");

        // Exercise the production backend and its real frame clock. A headless timer,
        // explicit layout pass or resize would conceal a stalled native renderer.
        var builder = App.BuildAvaloniaApp();
        if (software)
            builder.With(new AvaloniaNativePlatformOptions
            {
                RenderingMode = [AvaloniaNativeRenderingMode.Software]
            });
        builder.SetupWithoutStarting();
        var root = Directory.CreateTempSubdirectory("aosp-native-ui-");
        LibraryWindow? window = null;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        Exception? failure = null;
        bool completed = false;
        try
        {
            var store = new LibraryStore(root.FullName, root.FullName);
            File.WriteAllText(store.SubscriptionsPath, """["render-test/Alpha","render-test/Beta"]""");
            store.SavePreferences(PluginFormats.Supported.Select(format =>
                new FormatPreference(format, format == PluginFormat.VST3,
                    [root.CreateSubdirectory(format.ToString()).FullName])), Labels.English, false);
            window = new LibraryWindow(store, new OfflineFeed());
            var probe = new DrawProbe
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                ZIndex = int.MaxValue,
                IsHitTestVisible = false
            };
            ((Grid)window.Content!).Children.Add(probe);
            window.Show();
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    await VerifyInteractions(window, probe, deadline.Token);
                    completed = true;
                }
                catch (Exception ex) { failure = ex; }
                finally { stop.Cancel(); }
            });
            Dispatcher.UIThread.MainLoop(stop.Token);
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
            if (!completed) throw new TimeoutException("Native rendering did not complete within 25 seconds.");
            Console.WriteLine($"PASS NativeRenderingTests ({(software ? "software fallback" : "production backend")}: search, filters, layout and settings without resize)");
        }
        finally
        {
            try { window?.Close(); }
            finally { root.Delete(true); }
        }
    }

    private static async Task VerifyInteractions(LibraryWindow window, DrawProbe probe, CancellationToken token)
    {
        T[] Controls<T>() => window.GetVisualDescendants().OfType<T>().ToArray();
        Border[] Tiles() => Controls<Border>().Where(b => b.DataContext is PluginTileState && b.Parent is UniformGrid).ToArray();
        void Click(string label)
        {
            var visible = Controls<Button>().Where(b => b.IsEffectivelyVisible).ToArray();
            var target = visible.SingleOrDefault(b => Equals(b.Content, label)) ??
                visible.Single(b => Equals(AutomationProperties.GetName(b), label));
            target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        async Task WaitFor(Func<bool> ready, string step)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            try
            {
                while (!ready()) await Task.Delay(20, timeout.Token);
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"Native rendering stalled during {step}; no resize or forced render was used.");
            }
        }

        async Task CheckFrame(Action change, Func<bool> ready, string step)
        {
            // Let earlier frames finish so unrelated startup work cannot satisfy
            // the next interaction. The probe never invalidates itself.
            var quietFrames = probe.FrameCount;
            var quietSince = Environment.TickCount64;
            await WaitFor(() =>
            {
                var frames = probe.FrameCount;
                if (frames != quietFrames)
                {
                    quietFrames = frames;
                    quietSince = Environment.TickCount64;
                }
                return Environment.TickCount64 - quietSince >= 100;
            }, "settling before " + step);

            var before = probe.FrameCount;
            change();
            await WaitFor(() => ready() && probe.FrameCount > before, step);
        }

        await WaitFor(() => probe.FrameCount > 0 && Tiles() is [var first, var second] &&
            first.Bounds.Width > 300 && first.Bounds.Height > 200 && first.Bounds.Right <= second.Bounds.Left,
            "initial card layout");
        await WaitFor(() => Controls<Button>().Any(b => b.IsEnabled &&
            Equals(AutomationProperties.GetName(b), Labels.Refresh)), "initial update checks");
        var size = window.ClientSize;
        var search = Controls<TextBox>().Single(t => Equals(t.Watermark, Labels.Search));
        await CheckFrame(() => search.Text = "Alpha", () => Tiles() is [var tile] &&
            tile.DataContext is PluginTileState { Name: "Alpha" } && tile.Bounds.Width > 300,
            "search filtering");
        await CheckFrame(search.Clear, () => Tiles().Length == 2, "clearing search");
        await CheckFrame(() => Click(Labels.InstalledCount(0)), () => Tiles().Length == 0 &&
            Controls<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == Labels.NoLocal), "installed filter");
        await CheckFrame(() => Click(Labels.AllCount(2)), () => Tiles().Length == 2, "all plugins filter");
        await CheckFrame(() => Click(Labels.Rows), () => Tiles() is [var first, var second] &&
            first.Bounds.Height is > 0 and < 100 && first.Bounds.Bottom <= second.Bounds.Top, "list layout");
        await CheckFrame(() => Click(Labels.Settings), () => Controls<ComboBox>() is [var language] &&
            language.IsEffectivelyVisible && language.Bounds.Width > 0 && language.Bounds.Height > 0,
            "opening settings");
        await CheckFrame(() => Click(Labels.Cancel), () => Controls<ComboBox>().Length == 0,
            "closing settings");
        if (window.ClientSize != size) throw new Exception("Native rendering test unexpectedly resized the window.");
        if (probe.FrameCount < 8) throw new Exception("Expected independently rendered interaction frames.");
    }

    private sealed class DrawProbe : Control
    {
        private int frameCount;
        public int FrameCount => Volatile.Read(ref frameCount);

        // Cover the client area so damage outside a small corner also reaches
        // this passive observer. Leave the application's pixels untouched.
        public override void Render(DrawingContext context) =>
            context.Custom(new DrawOperation(this, new Rect(Bounds.Size)));

        private sealed class DrawOperation(DrawProbe owner, Rect bounds) : ICustomDrawOperation
        {
            public Rect Bounds => bounds;
            public bool HitTest(Point p) => false;
            public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
            public void Dispose() { }
            public void Render(ImmediateDrawingContext context)
            {
                Interlocked.Increment(ref owner.frameCount);
            }
        }
    }

    private sealed class OfflineFeed : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            await Task.Delay(25, token);
            if (request.RequestUri!.AbsolutePath.EndsWith(".atom"))
                return new(HttpStatusCode.NotModified);
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent("""[{"tag_name":"v0.0.0","assets":[{"name":"Demo-macos-universal-VST3.zip","size":2668158}]}]""")
            };
        }
    }
}
