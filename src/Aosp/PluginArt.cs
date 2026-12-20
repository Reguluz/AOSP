using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Aosp;

// Compact vector badges for the bundled repositories, also usable without a network connection.
internal static class PluginArt
{
    private static Color ColorOf(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush Paint(string hex) => new(ColorOf(hex));
    private static Pen Line(string hex, double width) => new(Paint(hex), width);
    private static LinearGradientBrush Shade(string a, string b, double angle = 90) => new(ColorOf(a), ColorOf(b), angle);

    public static ImageSource Create(bool suite, bool iris, string name)
    {
        var graphic = new DrawingGroup();
        using (var dc = graphic.Open())
        {
            var rect = new Rect(0.75, 0.75, 62.5, 62.5);
            dc.DrawRoundedRectangle(iris ? Shade("#15284B", "#07112A", 65) : Shade("#434753", "#1B1C20"),
                Line(iris ? "#395686" : "#565861", 1.5), rect, 11, 11);
            if (suite) Meter(dc);
            else if (iris) Iris(dc);
            else Label(dc, name[..1].ToUpperInvariant(), 28, 32, 32, "#E5EEFF");
        }
        var image = new DrawingImage(graphic);
        image.Freeze();
        return image;
    }

    private static void Meter(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Shade("#F7D68F", "#FFAD43"), Line("#12151A", 2.6), new(6, 8, 52, 33), 4, 4);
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
            dc.DrawRoundedRectangle(Paint(i < 6 ? "#FFA63A" : "#515259"), null, new(11 + i * 4.9, 48, 3.1, 6), .6, .6);
    }

    private static void Iris(DrawingContext dc)
    {
        Point center = new(32, 32);
        dc.DrawEllipse(new RadialGradientBrush(ColorOf("#4592E9"), ColorOf("#00154570")), null, center, 31, 31);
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
            new Typeface("Segoe UI Black"), size, Paint(color), 1);
        dc.DrawText(label, new(x - label.Width / 2, y - label.Height / 2));
    }
}
