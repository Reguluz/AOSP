using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Aosp.Core;

namespace Aosp.Desktop;

internal sealed class DesktopTile(PluginStatus plugin, PluginLibrary library) : PluginTileState(plugin, library)
{
    // Retain the visual while other downloads report progress or a filter changes.
    private record ViewState(bool Compact, string Language, PluginRelease? Release, string Local, string Latest, string Size,
        string State, string Detail, bool CanAct, bool CanUninstall, int Position, int Percent, bool Supported);
    private ViewState? rendered;
    private Border? view;

    public Border View(Func<DesktopTile, Border> build)
    {
        var state = new ViewState(Compact, Labels.Language, Release, Local, Latest, Size, State, Detail, CanAct, CanUninstall, QueuePosition, Percent, Supported);
        if (state != rendered)
        {
            view = build(this);
            rendered = state;
        }
        return view!;
    }

    private string? requested;
    private Bitmap? avatar;
    private Image Image { get; set; } = new();

    public async Task LoadAsync(HttpClient http, CancellationToken token)
    {
        if (IsIris || IsSuite || Release?.IconUrl is not { } url || requested == url) return;
        requested = url;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(2 * 1024 * 1024, deadline.Token);
            using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            if (requested != url || token.IsCancellationRequested) return;
            avatar = Bitmap.DecodeToWidth(stream, 128);
            Image.Source = avatar;
        }
        catch (Exception) { /* Keep the offline badge. */ }
    }

    public Control Artwork()
    {
        Image = new Image { Source = avatar };
        return new Grid
        {
            Width = IconSize,
            Height = IconSize,
            Children =
            { new PluginArt(IsSuite, IsIris, Name), Image }
        };
    }
}

internal sealed class PluginArt(bool suite, bool iris, string name) : Control
{
    private static SolidColorBrush Paint(string hex) => new(Color.Parse(hex));
    private static Pen Line(string hex, double width) => new(Paint(hex), width);
    private static GradientStops Stops(string a, string b) => [new(Color.Parse(a), 0), new(Color.Parse(b), 1)];
    private static LinearGradientBrush Shade(string a, string b) => new()
    { GradientStops = Stops(a, b), StartPoint = RelativePoint.TopLeft, EndPoint = new(0, 1, RelativeUnit.Relative) };

    public override void Render(DrawingContext dc)
    {
        using var scale = dc.PushTransform(Matrix.CreateScale(Bounds.Width / 64, Bounds.Height / 64));
        dc.DrawRectangle(iris ? Shade("#15284B", "#07112A") : Shade("#434753", "#1B1C20"),
            Line(iris ? "#395686" : "#565861", 1.5), new Rect(.75, .75, 62.5, 62.5), 11, 11);
        if (suite) Meter(dc);
        else if (iris) Iris(dc);
        else Label(dc, name[..1].ToUpperInvariant(), 28, 32, 32, "#E5EEFF");
    }

    private static void Meter(DrawingContext dc)
    {
        dc.DrawRectangle(Shade("#F7D68F", "#FFAD43"), Line("#12151A", 2.6), new(6, 8, 52, 33), 4, 4);
        Point Tick(double angle, double radius) => new(32 + radius * Math.Sin(angle), 44 - radius * Math.Cos(angle));
        for (int i = 0; i < 21; i++)
        {
            double t = (i - 10) * .077;
            var pen = Line(i > 14 ? "#D93518" : "#452E1B", i % 4 == 0 ? 1.5 : .8);
            dc.DrawLine(pen, Tick(t, 30), Tick(t, i % 4 == 0 ? 24 : 27));
        }
        Label(dc, "VU", 7.3, 32, 27.5, "#483120");
        dc.DrawLine(Line("#1B1614", 1.5), new(32, 39), new(42, 15));
        dc.DrawEllipse(Paint("#231F1B"), null, new(32, 39), 4, 3);
        for (var i = 0; i < 9; i++)
            dc.DrawRectangle(Paint(i < 6 ? "#FFA63A" : "#515259"), null, new(11 + i * 4.9, 48, 3.1, 6), .6, .6);
    }

    private static void Iris(DrawingContext dc)
    {
        Point center = new(32, 32);
        dc.DrawEllipse(new RadialGradientBrush { GradientStops = Stops("#4592E9", "#00154570") }, null, center, 31, 31);
        for (int i = 0; i < 96; i++)
        {
            var t = i * Math.Tau / 96;
            Point At(double angle, double r) => center + new Vector(Math.Cos(angle), Math.Sin(angle)) * r;
            var r = 21 + 4 * Math.Sin(3 * t) + 2 * Math.Cos(7 * t);
            dc.DrawLine(Line(i % 3 == 0 ? "#9BF9FF" : i < 48 ? "#5093FF" : "#46DED9", 1.15),
                At(t, 10), At(t + .36, r));
        }
        dc.DrawEllipse(Paint("#06152F"), Line("#83F9FE", 1.2), center, 9, 9);
        dc.DrawEllipse(Paint("#5DE4FF"), null, center, 2, 2);
        dc.DrawEllipse(Paint("#E0FBFF"), null, new(37, 26), 2.8, 2.8);
    }

    private static void Label(DrawingContext dc, string text, double size, double x, double y, string color)
    {
        var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, weight: FontWeight.Black), size, Paint(color));
        dc.DrawText(label, new(x - label.Width / 2, y - label.Height / 2));
    }
}
