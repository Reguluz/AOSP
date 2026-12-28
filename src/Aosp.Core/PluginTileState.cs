namespace Aosp.Core;

public class PluginTileState(PluginStatus plugin, PluginLibrary library)
{
    private PluginMetadata? metadata = PluginMetadata.Find(plugin.Repository);
    private DateTimeOffset retryAfter;
    private bool loading;
    protected Stream? OpenIcon() => Suite == null && metadata?.Icon is { } icon && !icon.StartsWith("https://")
        ? typeof(PluginMetadata).Assembly.GetManifestResourceStream("Aosp.Core.Icons." + icon) : null;

    protected async Task<Stream?> LoadArtworkAsync(HttpClient http, Action changed, CancellationToken token)
    {
        var repo = Plugin.Repository;
        if (Suite != null || repo.Host != "github.com" || loading || DateTimeOffset.UtcNow < retryAfter ||
            PluginMetadata.Find(repo) != null) return null;
        loading = true;
        retryAfter = DateTimeOffset.UtcNow.AddMinutes(10);
        try
        {
            if (metadata == null)
            {
                try
                {
                    metadata = await PluginMetadata.FetchAsync(repo, http, token);
                    await Task.Yield();
                    if (!token.IsCancellationRequested) changed();
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.RegularExpressions.RegexMatchTimeoutException) { }
            }
            foreach (var url in new[] { metadata?.Icon, Release?.IconUrl ?? $"https://github.com/{repo.Owner}.png?size=96" }.OfType<string>().Distinct())
            {
                try
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(10));
                    using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                    response.EnsureSuccessStatusCode();
                    await response.Content.LoadIntoBufferAsync(2 * 1024 * 1024, deadline.Token);
                    var bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token);
                    if (metadata != null) retryAfter = DateTimeOffset.MaxValue;
                    return new MemoryStream(bytes);
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { }
            }
            return null;
        }
        finally { loading = false; }
    }

    public SuiteView? Suite { get; internal set; }
    public bool Selectable => Supported && CanAct && Plugin.Error == null;
    public string ChoiceVersion => Plugin.HasUpdate ? $"{Local} → {Latest}" : Latest;
    public string ChoiceState => Selectable ? Action : State;
    public PluginStatus Plugin { get; } = plugin;
    protected PluginRelease? Release => Plugin.Release;
    public bool Compact { get; set; }
    public int IconSize => Compact ? 44 : 60;
    public int NameSize => Compact ? 16 : 21;
    public ReleaseAsset? DownloadOnly => library.AutoDownload && Release?.Asset == null ? Release?.DownloadOnly : null;
    public string? ReleaseTip => Plugin.Error ?? (Supported ? Release?.Asset?.Name : DownloadOnly?.Name ?? Release?.Url);
    protected bool IsSuite => JSonic.IsSuite(Plugin.Repository) || JSonic.Product(Plugin.Repository) != null;
    protected bool IsIris => Plugin.Repository.Key.Equals("hachysu/iriscope", StringComparison.OrdinalIgnoreCase);
    public string Name => Suite != null ? "J-SONIC Processor Suite" : IsIris ? "Iriscope" : JSonic.Product(Plugin.Repository) ?? Plugin.Repository.Name;
    public string Author => "@" + Plugin.Repository.Owner;
    public string Platforms => Plugin.Error != null || Release == null ? "" :
        Release.Platforms == ReleasePlatform.Unknown ? Labels.UnknownPlatform :
        Release.Platforms.ToString().Replace(", ", " · ");
    public bool Matches(string query, ReleasePlatform platform) =>
        (platform == ReleasePlatform.Unknown || (Plugin.Error == null && Release != null && (Release.Platforms & platform) != 0)) &&
        (Plugin.Repository.Key.Contains(query, StringComparison.OrdinalIgnoreCase) || Name.Contains(query, StringComparison.OrdinalIgnoreCase));
    public string Host => Plugin.Repository.Host switch
    {
        "gitlab.com" => "GITLAB",
        "codeberg.org" => "CODEBERG",
        _ => "GITHUB"
    };
    public string? InstallError { get; set; }
    public string Detail => Suite != null ? Labels.Suite : InstallError ?? Plugin.Error ?? metadata?.Description ?? (Plugin.AvailableHere == false ? Labels.NoPackage :
        DownloadOnly != null ? DownloadOnly.Name : Release != null && !library.AutoDownload ? Labels.ManualDownload :
        library.Targets.Count > 1 && Release != null ? Release.FormatSummary :
        Release is { Asset: null } ? Labels.OtherFormats :
        JSonic.IsSuite(Plugin.Repository) ? Labels.Suite :
        IsIris ? Labels.Iris : Release?.Asset?.Name ?? Plugin.Repository.Key);
    public string Local => Suite?.Installed ?? Plugin.LocalVersion ?? (Plugin.HasInstalledFiles ? Labels.OtherLocation : Labels.Missing);
    public string Latest => Suite?.Latest ?? (Plugin.Error == null ? Release?.Version ?? "—" : "—");
    public string Size => Suite?.Size ?? ((Release?.Asset ?? DownloadOnly)?.Size is > 0 and var bytes ? $"{bytes / 1048576d:0.#} MB" : "—");
    public bool Preview => Release?.Prerelease == true;
    public int QueuePosition => library.QueuePosition(Plugin);
    public bool Active => library.Installing == Plugin;
    public bool Uninstalling => Active && library.IsUninstalling;
    public bool CanUninstall => Suite == null && Plugin.HasInstalledFiles &&
        !library.HasPendingInstalls && library.ConfigurationError == null;
    public bool Busy => Active || QueuePosition > 0;
    public bool Cancelling => Active && library.CancellationRequested;
    public bool CanCancel => Busy && !Cancelling;
    public int Percent => Active ? library.Percent : 0;
    public string TransferLabel => Cancelling ? Labels.Cancelling : Uninstalling ? Labels.Uninstalling : !Active ? Labels.QueueNumber(QueuePosition) :
        Percent >= 90 ? Labels.Installing : Percent >= 85 ? Labels.Verifying : Labels.Progress(Percent);
    public bool Updating => Suite != null ? Suite.UpdateCount > 0 : Plugin.HasUpdate && Supported && !Busy;
    public bool Current => Plugin.Error == null && Plugin.LocalVersion != null && Release != null && !Plugin.HasUpdate;
    public bool Supported => library.AutoDownload && Release?.Asset != null;
    public bool CanAct => !library.IsUninstalling && (Suite != null ? Suite.Ready : !Busy && library.ConfigurationError == null &&
        (Plugin.Error != null ? !library.Checking : Release != null && (!Current || !Supported)));
    public string State => Suite?.State ?? (Cancelling ? Labels.CancelState : Uninstalling ? Labels.UninstallState : Active ? (Percent >= 90 ? Labels.InstallState : Percent >= 85 ? Labels.VerifyState : Labels.DownloadState) :
        Busy ? Labels.Queued : InstallError != null ? Labels.Failed : Plugin.Error != null ? Labels.CheckFailed : Release == null ? Labels.CheckState :
        Plugin.AvailableHere == false ? Labels.NotAvailable : !Supported ? Labels.Manual : Updating ? Labels.Updates : Current ? Labels.Installed : Labels.Ready);
    public string Tint => InstallError != null || Plugin.Error != null || Plugin.AvailableHere == false ? "#FFAF80" : Current ? "#69D5AA" : "#86B4FF";
    public string Action => Suite != null ? Labels.Expand : Plugin.Error != null ? Labels.Retry : Release == null ? Labels.Checking :
        DownloadOnly != null ? Labels.DownloadApp : !Supported ? Labels.ViewRelease :
        Updating ? Labels.Update : Current ? Labels.Current : Labels.Install;
}
