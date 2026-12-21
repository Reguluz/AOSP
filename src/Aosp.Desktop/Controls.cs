using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Aosp.Desktop;

public sealed partial class LibraryWindow
{
    private static readonly IBrush BaseColor = Brush.Parse("#101114"), Ink = Brush.Parse("#F4F5F8"),
        Dim = Brush.Parse("#9FA3AD"), Stroke = Brush.Parse("#33353B"), Link = Brush.Parse("#89B5FF"),
        Blue = Brush.Parse("#2C70E9"), PanelColor = Brush.Parse("#16171B"), Warning = Brush.Parse("#FFAF80");
    private static readonly FontFamily Mono = new("Menlo, Consolas, DejaVu Sans Mono");

    private static Grid Columns(string widths, params Control[] children)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths) };
        for (int i = 0; i < children.Length; i++)
        {
            Grid.SetColumn(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    private static StackPanel Row(params Control[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }

    private static TextBlock Text(string? value, double size = 13, IBrush? color = null, bool wrap = false) => new()
    {
        Text = value,
        FontSize = size,
        Foreground = color ?? Ink,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis
    };

    private static Border Dot(IBrush color) => new()
    {
        Width = 6,
        Height = 6,
        Background = color,
        CornerRadius = new(3),
        Margin = new(0, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Border Rule(Control child, Thickness edge, Thickness padding) => new()
    { Child = child, BorderBrush = Stroke, BorderThickness = edge, Padding = padding };

    private static Button ButtonFor(object content, Action? click, bool plain = false, bool accent = false)
    {
        var button = new Button
        {
            Content = content,
            Background = accent ? Blue : Brushes.Transparent,
            BorderBrush = accent ? Brush.Parse("#4888FE") : plain ? Brushes.Transparent : Stroke,
            BorderThickness = new(1),
            CornerRadius = new(2),
            Padding = new(plain ? 0 : 13, 0),
            Foreground = plain ? Dim : Ink,
            FontSize = 13,
            FontWeight = FontWeight.Medium,
            Height = 36,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        if (click != null) button.Click += (_, _) => click();
        return button;
    }

    private static void Hint(Button button, string label)
    {
        ToolTip.SetTip(button, label);
        AutomationProperties.SetName(button, label);
    }

    private static Button Symbol(string glyph, string label, Action click, bool plain = false)
    {
        var button = ButtonFor(glyph, click, plain);
        button.Width = 36;
        button.Padding = new(0);
        button.FontSize = 17;
        Hint(button, label);
        return button;
    }

    private static void Highlight(Button button, bool selected, bool available = false)
    {
        button.Background = selected ? Ink : Brushes.Transparent;
        button.Foreground = selected ? BaseColor : available ? Link : Dim;
    }
}
