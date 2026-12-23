namespace Aosp.Core;

// The suite card is a view only. Never subscribe to it or queue it as an install.
public sealed class SuiteView
{
    public IReadOnlyList<PluginTileState> Members { get; private set; } = [];
    public int UpdateCount => Members.Count(t => t.Plugin.HasUpdate);
    public IEnumerable<PluginTileState> Checklist => Members.OrderByDescending(t => t.Plugin.HasUpdate);
    public bool Ready => Members.All(t => t.Plugin.Release != null || t.Plugin.Error != null);
    public string Installed => $"{Members.Count(t => t.Plugin.LocalVersion != null)} / {Members.Count}";
    public string Latest => Members.Select(t => t.Latest).Distinct().Count() == 1 ? Members[0].Latest : "—";
    public string Size
    {
        get
        {
            var files = Members.Where(t => t.Selectable).SelectMany(t => t.Plugin.Release!.Destinations)
                .Select(d => d.Asset).OfType<ReleaseAsset>().DistinctBy(a => a.Url).ToArray();
            return files.Length == 0 || files.Any(a => a.Size <= 0) ? "—" : $"{files.Sum(a => a.Size) / 1048576d:0.#} MB";
        }
    }
    public string State
    {
        get
        {
            int updates = UpdateCount;
            return (updates > 0 ? Labels.UpdateCount(updates) + "   ·   " : "") + Labels.SuiteCount(Members.Count);
        }
    }

    public static T Card<T>(Func<PluginStatus, T> create) where T : PluginTileState
    {
        var card = create(new PluginStatus(JSonic.Suite));
        card.Suite = new SuiteView();
        return card;
    }

    public static List<T> Filter<T>(IEnumerable<T> tiles, string query, ReleasePlatform platform, bool group, T card)
        where T : PluginTileState
    {
        var matches = tiles.Where(t => t.Matches(query, platform)).ToList();
        if (!group || query.Length != 0) return matches;
        var members = matches.Where(t => JSonic.Product(t.Plugin.Repository) != null).ToArray();
        if (members.Length < 2) return matches;
        card.Suite!.Members = members;
        card.Compact = members[0].Compact;
        matches.Insert(matches.IndexOf(members[0]), card);
        // Keep active transfers and cancel controls accessible.
        matches.RemoveAll(t => !t.Busy && JSonic.Product(t.Plugin.Repository) != null);
        return matches;
    }

    public static (T Tile, PluginRelease Release)[] Selection<T>(IEnumerable<T> selected) where T : PluginTileState =>
        selected.Select(t => t.Selectable ? (t, t.Plugin.Release!) : throw new InvalidOperationException(Labels.Stale)).ToArray();

    public static string Prompt(IEnumerable<PluginTileState> selected) =>
        Labels.InstallPrompt(Labels.Suite, string.Join("\n\n", selected.Select(t =>
        {
            var release = t.Plugin.Release!;
            var files = release.Destinations.Where(d => d.Asset != null)
                .Select(d => $"{d.Target.Format} · {d.Asset!.Name} → {d.Target.Directory}");
            return $"{t.Name}   {t.ChoiceVersion}{(release.Prerelease ? "  (" + Labels.Prerelease + ")" : "")}\n" +
                string.Join("\n", files);
        })));
}
