using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Aosp.Core;

namespace Aosp.Desktop;

public sealed partial class LibraryWindow
{
    private Border TileView(DesktopTile tile)
    {
        var tint = Brush.Parse(tile.Tint);
        var state = Row(Dot(tint), Text(tile.State, 12, tint));
        if (tile.Preview) state.Children.Add(Text("   " + Labels.Prerelease, 11, Brush.Parse("#D4AF74")));
        ToolTip.SetTip(state, tile.Detail);
        void Visit() => Open(tile.Plugin.Repository.Url);
        var host = ButtonFor(tile.Host + (compact ? "" : " ↗"), Visit, true);
        host.FontFamily = Mono;
        host.FontSize = 12;
        ToolTip.SetTip(host, tile.Plugin.Repository.Url);
        var name = Text(tile.Name, tile.NameSize);
        name.FontWeight = FontWeight.Bold;
        var identity = Columns("Auto,*", tile.Artwork(), new StackPanel
        {
            Spacing = 3,
            Margin = new(15, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { name, Columns("*,Auto", Text(tile.Author, 13, Dim), Text(tile.Platforms, 12, Link)) }
        });
        ToolTip.SetTip(identity, tile.Name + "  " + tile.Author);

        Control Value(string caption, string value, bool divider = false)
        {
            var number = Text(value, 15);
            number.FontFamily = Mono;
            var stack = new StackPanel
            {
                Spacing = 5,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { Text(caption, 12, Dim), number }
            };
            ToolTip.SetTip(stack, value);
            return Rule(stack, new(divider ? 1 : 0, 0, 0, 0), new(divider ? 20 : 0, 0, 4, 0));
        }

        var local = Value(Labels.Local, tile.Local);
        var latest = Value(Labels.Latest, tile.Latest, !compact);
        var actions = TileActions(tile);
        var frame = new Border
        {
            CornerRadius = new(3),
            Background = PanelColor,
            BorderBrush = Stroke,
            BorderThickness = new(1),
            Margin = new(0, 0, 12, compact ? 6 : 12),
            DataContext = tile
        };
        frame.PointerEntered += (_, _) => { frame.Background = Brush.Parse("#1A1C21"); frame.BorderBrush = Brush.Parse("#4A5264"); };
        frame.PointerExited += (_, _) => { frame.Background = PanelColor; frame.BorderBrush = Stroke; };
        if (compact)
        {
            var visit = ButtonFor(identity, Visit, true);
            visit.Height = 52;
            visit.HorizontalAlignment = HorizontalAlignment.Stretch;
            visit.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            ToolTip.SetTip(visit, tile.Detail);
            frame.Padding = new(16, 14);
            frame.Child = Columns("2.5*,1.14*,.95*,.95*,.82*,198", visit, state, local, latest, host, actions);
        }
        else
        {
            var caption = Rule(Columns("*,Auto", state, host), new(0, 0, 0, 1), new(20, 0, 16, 0));
            caption.Height = 39;
            identity.Margin = new(20, 19, 20, 0);
            var detail = Text(tile.Detail, 13, Brush.Parse("#BDC1CA"));
            detail.Margin = new(20, 12, 20, 0);
            detail.Height = 20;
            ToolTip.SetTip(detail, tile.Detail);
            var values = Columns("*,*,.88*", local, latest, Value(Labels.Size, tile.Size, true));
            values.Height = 39;
            values.Margin = new(20, 17, 20, 20);
            actions.Margin = new(20, 0, 20, 20);
            frame.Child = new StackPanel { Children = { caption, identity, detail, values, actions } };
        }
        return frame;
    }

    private Grid TileActions(DesktopTile tile)
    {
        if (tile.Suite != null)
        {
            var expand = ButtonFor(Labels.Expand, ShowSuite, accent: tile.Updating);
            expand.HorizontalAlignment = HorizontalAlignment.Stretch;
            if (!tile.Updating)
            {
                expand.Background = Ink;
                expand.Foreground = BaseColor;
            }
            expand.IsEnabled = tile.CanAct;
            return Columns("*", expand);
        }
        if (tile.Busy)
        {
            var cancel = ButtonFor(Labels.Cancel, () => library.Cancel(tile.Plugin));
            cancel.IsEnabled = tile.CanCancel;
            Hint(cancel, Labels.CancelHint);
            var progress = new ProgressBar { Value = tile.Percent, Height = 3, Foreground = Blue };
            var transfer = new StackPanel
            {
                Margin = new(0, 0, 12, 0),
                Spacing = 5,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { Text(tile.TransferLabel, 12, Link), progress }
            };
            return Columns("*,Auto", transfer, cancel);
        }
        var color = tile.Updating || !tile.CanAct ? Ink : BaseColor;
        var icon = tile.Plugin.Error != null || tile.Updating || tile.Plugin.Release == null
            ? "M13,6 A6,6 0 1 0 12,11 M13,1 V6 H8"
            : !tile.Supported ? "M2,12 L12,2 M4,2 H12 V10" : tile.Current ? "M1,7 L5,11 L13,2"
            : "M7,1 V11 M3,7 L7,11 L11,7 M2,14 H12";
        var symbol = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(icon),
            Stroke = color,
            StrokeThickness = 1,
            Width = 14,
            Height = 15,
            Margin = new(0, 0, 8, 0)
        };
        var action = ButtonFor(Row(symbol, Text(tile.Action, 13, color)), () => Act(tile), accent: tile.Updating);
        Avalonia.Automation.AutomationProperties.SetName(action, tile.Action);
        action.HorizontalAlignment = HorizontalAlignment.Stretch;
        action.Padding = new(4, 0);
        action.IsEnabled = tile.CanAct;
        ToolTip.SetTip(action, tile.ReleaseTip);
        if (!tile.Updating)
        {
            action.Background = tile.CanAct ? Ink : Brush.Parse("#212328");
            action.Foreground = tile.CanAct ? BaseColor : Ink;
        }
        var uninstall = Symbol("", Labels.Uninstall, () => _ = ShowUninstall(tile));
        uninstall.Content = new Avalonia.Controls.Shapes.Path
        {
            Stroke = Dim,
            StrokeThickness = 1,
            Data = Geometry.Parse("M1,5 L7,2 L13,5 V13 H1 Z M1,5 H13 M4,9 H10")
        };
        uninstall.Margin = new(8, 0, 0, 0);
        uninstall.IsVisible = tile.CanUninstall;
        uninstall.IsEnabled = tile.CanUninstall;
        var remove = Symbol("", Labels.Remove, () => Remove(tile));
        remove.Content = new Avalonia.Controls.Shapes.Path
        {
            Stroke = Dim,
            StrokeThickness = 1,
            Data = Geometry.Parse("M0,3 H14 M5,3 V1 H9 V3 M2,4 L3,14 H11 L12,4 M5,6 V12 M9,6 V12")
        };
        remove.Margin = new(8, 0, 0, 0);
        return Columns("*,Auto,Auto", action, uninstall, remove);
    }

    private void ShowSuite()
    {
        var rows = new StackPanel { Spacing = 4 };
        var choices = new Dictionary<CheckBox, DesktopTile>();
        Button? review = null;
        foreach (var member in suiteCard.Suite!.Checklist.Cast<DesktopTile>())
        {
            var check = new CheckBox { Content = member.Name, IsEnabled = member.Selectable };
            choices.Add(check, member);
            check.IsCheckedChanged += (_, _) =>
            {
                if (review != null) review.IsEnabled = choices.Keys.Any(c => c.IsChecked == true);
            };
            var link = ButtonFor("↗︎", () => Open(member.Plugin.Release?.Url ?? member.Plugin.Repository.Url), true);
            link.Width = 32;
            Hint(link, Labels.ViewRelease + " · " + member.Name);
            var version = Text(member.ChoiceVersion, 12, member.Plugin.HasUpdate ? Link : Dim);
            ToolTip.SetTip(version, member.ChoiceVersion);
            var state = Text(member.ChoiceState, 12, member.Selectable ? Link : Dim);
            if (member.Updating) state.FontWeight = FontWeight.Bold;
            ToolTip.SetTip(state, member.Detail);
            rows.Children.Add(Columns("*,132,92,Auto", check, version, state, link));
        }
        review = Dialog(suiteCard.Name, rows, Labels.ReviewSelected, () =>
        {
            var jobs = SuiteView.Selection(choices.Where(c => c.Key.IsChecked == true).Select(c => c.Value));
            var directory = library.Directory;
            var prompt = SuiteView.Prompt(jobs.Select(j => j.Tile));
            Dismiss();
            var action = jobs.All(j => j.Tile.Updating) ? Labels.UpdateSelected : Labels.InstallSelected;
            Dialog(suiteCard.Name, DialogText(prompt), action, () =>
            {
                foreach (var job in jobs) _ = Install(job.Tile, job.Release, directory);
            });
        });
        if (review != null) review.IsEnabled = false;
    }

    private void Act(DesktopTile tile)
    {
        if (!tile.CanAct) return;
        var plugin = tile.Plugin;
        if (plugin.Error != null || plugin.Release is not { } release) { _ = Refresh(); return; }
        if (tile.DownloadOnly is { } download)
        {
            Dialog(tile.Name, Text(Labels.DownloadOnly(download.Name), 14, wrap: true), Labels.DownloadApp, () => Open(download.Url));
            return;
        }
        if (!tile.Supported) { Open(release.Url); return; }
        var directory = library.Directory;
        string action = tile.Updating ? Labels.Update : Labels.Install;
        string targets = string.Join("\n", release.Destinations.Where(d => d.Asset != null)
            .Select(d => $"{d.Target.Format} · {d.Asset!.Name} → {d.Target.Directory}"));
        var prompt = Labels.ReleaseTitle(plugin.Repository.Key, release.Version, release.Prerelease ? $"  ({Labels.Prerelease})" : "") +
            Labels.InstallPrompt(release.FormatSummary, targets);
        Dialog(action + " " + tile.Name, DialogText(prompt), library.HasPendingInstalls ? Labels.Enqueue : Labels.Confirm + action,
            () => _ = Install(tile, release, directory));
    }

    private async Task Install(DesktopTile tile, PluginRelease release, string directory)
    {
        tile.InstallError = null;
        try { await library.InstallAsync(installer, tile.Plugin, release, directory, lifetime.Token); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            tile.InstallError = ex switch
            {
                HttpRequestException => Labels.DownloadFailed(ex.Message),
                UnauthorizedAccessException => Labels.WriteFailed(ex.Message),
                _ => ex.Message
            };
            Render();
        }
        if (!library.HasPendingInstalls && !lifetime.IsCancellationRequested) await Refresh(false);
    }

    private bool preparingUninstall;

    private async Task ShowUninstall(DesktopTile tile)
    {
        if (!tile.CanUninstall || preparingUninstall || overlay != null) return;
        preparingUninstall = true;
        try
        {
            var targets = await library.PrepareUninstallAsync(tile.Plugin, lifetime.Token);
            if (lifetime.IsCancellationRequested || overlay != null) return;
            if (targets.Length == 0) { Info(Labels.Uninstall, Labels.NoInstalledPlugins); return; }
            var paths = string.Join("\n", targets.SelectMany(target => target.PluginNames
                .Select(name => System.IO.Path.Combine(target.Directory, name))));
            var prompt = Labels.UninstallConfirm(tile.Name) + "\n\n" + paths + "\n\n" + Labels.UninstallInfo;
            Dialog(Labels.Uninstall + " " + tile.Name, DialogText(prompt), Labels.Uninstall,
                () => _ = Uninstall(tile, targets));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!lifetime.IsCancellationRequested && overlay == null) Info(Labels.UninstallFailed, ex.Message);
        }
        finally { preparingUninstall = false; }
    }

    private async Task Uninstall(DesktopTile tile, UninstallTarget[] targets)
    {
        tile.InstallError = null;
        try { await library.UninstallAsync(new PluginUninstaller(), tile.Plugin, targets, lifetime.Token); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            tile.InstallError = Labels.UninstallFailed + " " + ex.Message;
            Render();
        }
        if (!library.HasPendingInstalls && !lifetime.IsCancellationRequested) await Refresh(false);
    }

    private void ShowErrors() => Info(Labels.TaskErrors, string.Join("\n\n", tiles.Values.Where(t => t.InstallError != null)
        .Select(t => $"{t.Name}\n{t.InstallError}")));
}
