namespace Aosp.Core;

public sealed record PluginRelease(string Version, string Url, bool Prerelease, ReleaseAsset? Asset, string? IconUrl)
{
    internal IReadOnlyDictionary<PluginFormat, ReleaseAsset?>? Available { get; init; }
    internal bool HasManualPackage { get; init; }
    public ReleaseAsset? DownloadOnly { get; init; }
    public ReleasePlatform Platforms { get; init; }
    public string AppUpdateUrl(bool autoDownload) => autoDownload && Asset != null ? Asset.Url : Url;
    public string AppUpdateAction(bool autoDownload) => autoDownload && AppUpdater.CanInstall(Asset)
        ? Labels.InstallApp : ManualAction(autoDownload);
    private string ManualAction(bool autoDownload) => autoDownload && Asset != null ? Labels.DownloadApp : Labels.OpenReleasePage;
    public IReadOnlyList<InstallDestination> Destinations { get; init; } = [];
    public string FormatSummary => string.Join(" · ", Destinations.GroupBy(d => d.Target.Format)
        .Select(g => g.First().Asset == null ? Labels.Unavailable(g.Key) : $"{g.Key} × {g.Count()}"));
}

public sealed record InstallDestination(InstallTarget Target, ReleaseAsset? Asset);

public sealed record ReleaseAsset(string Name, string Url, long Size, string? Digest,
    PluginFormat Format = PluginFormat.VST3);
