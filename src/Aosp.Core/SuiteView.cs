namespace Aosp.Core;

// Presentation only. Each member keeps its own subscription, version and install queue entry.
public sealed class SuiteView
{
    public bool Expanded { get; private set; }
    public string? Header { get; private set; }
    public void Toggle() => Expanded = !Expanded;

    public List<T> Filter<T>(IEnumerable<T> tiles, string query, ReleasePlatform platform, bool group)
        where T : PluginTileState
    {
        Header = null;
        var matches = tiles.Where(t => t.Matches(query, platform)).ToList();
        if (!group || query.Length != 0) return matches;

        // Only group confirmed members. A shared owner or a similar name isn't enough.
        var members = matches.Where(t => JSonic.Product(t.Plugin.Repository) != null).ToHashSet();
        if (members.Count < 2) return matches;

        int installed = members.Count(t => t.Plugin.LocalVersion != null);
        int updates = members.Count(t => t.Plugin.HasUpdate);
        int failures = members.Count(t => t.Plugin.Error != null || t.InstallError != null);
        Header = $"{(Expanded ? "▾" : "▸")}   {Labels.SuiteToggle(Expanded)}   ·   J-SONIC   ·   {Labels.SuiteCount(members.Count)}   ·   " +
            $"{Labels.InstalledCount(installed)}   ·   {Labels.UpdateCount(updates)}" +
            (failures == 0 ? "" : $"   ·   {Labels.Failed}   {failures}");

        // Keep transfers and their cancel controls reachable even when collapsed.
        if (!Expanded) matches.RemoveAll(t => members.Contains(t) && !t.Busy);
        return matches.OrderByDescending(members.Contains).ToList();
    }
}
