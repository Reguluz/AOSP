namespace Aosp.Core;

public class PluginTileState(PluginStatus plugin, PluginLibrary library)
{
    public PluginStatus Plugin { get; } = plugin;
    protected PluginRelease? Release => Plugin.Release;
    public bool Compact { get; set; }
    public int IconSize => Compact ? 44 : 60;
    public int NameSize => Compact ? 16 : 21;
    public string? ReleaseTip => Plugin.Error ?? Release?.Asset?.Name ?? Release?.Url;
    protected bool IsSuite => Plugin.Repository.Key.Equals("javelinmaxx/Multi-Compressor", StringComparison.OrdinalIgnoreCase);
    protected bool IsIris => Plugin.Repository.Key.Equals("hachysu/iriscope", StringComparison.OrdinalIgnoreCase);
    public string Name => IsIris ? "Iriscope" : Plugin.Repository.Name;
    public string Author => "@" + Plugin.Repository.Owner;
    public string Host => Plugin.Repository.Host switch
    {
        "gitlab.com" => "GITLAB",
        "codeberg.org" => "CODEBERG",
        _ => "GITHUB"
    };
    public string? InstallError { get; set; }
    public string Detail => InstallError ?? Plugin.Error ?? (library.Targets.Count > 1 && Release != null ? Release.FormatSummary :
        Release is { Asset: null } ? (OperatingSystem.IsWindows() ? Labels.NoWindowsPackage : Labels.NoPackage) :
        IsSuite ? Labels.Suite :
        IsIris ? Labels.Iris : Release?.Asset?.Name ?? Plugin.Repository.Key);
    public string Local => Plugin.LocalVersion ?? Labels.Missing;
    public string Latest => Plugin.Error == null ? Release?.Version ?? "—" : "—";
    public string Size => Release?.Asset?.Size is > 0 and var bytes ? $"{bytes / 1048576d:0.#} MB" : "—";
    public bool Preview => Release?.Prerelease == true;
    public int QueuePosition => library.QueuePosition(Plugin);
    public bool Active => library.Installing == Plugin;
    public bool Busy => Active || QueuePosition > 0;
    public bool Cancelling => Active && library.CancellationRequested;
    public bool CanCancel => Busy && !Cancelling;
    public int Percent => Active ? library.Percent : 0;
    public string TransferLabel => Cancelling ? Labels.Cancelling : !Active ? Labels.QueueNumber(QueuePosition) :
        Percent >= 90 ? Labels.Installing : Percent >= 85 ? Labels.Verifying : Labels.Progress(Percent);
    public bool Updating => Plugin.HasUpdate && Release?.Asset != null && !Busy;
    public bool Current => Plugin.Error == null && Plugin.LocalVersion != null && Release != null && !Plugin.HasUpdate;
    public bool Supported => Release?.Asset != null;
    public bool CanAct => !Busy && library.ConfigurationError == null &&
        (Plugin.Error != null ? !library.Checking : Release != null && (!Current || !Supported));
    public string State => Cancelling ? Labels.CancelState : Active ? (Percent >= 90 ? Labels.InstallState : Percent >= 85 ? Labels.VerifyState : Labels.DownloadState) :
        Busy ? Labels.Queued : InstallError != null ? Labels.Failed : Plugin.Error != null ? Labels.CheckFailed : Release == null ? Labels.CheckState :
        !Supported ? Labels.Manual : Updating ? Labels.Updates : Current ? Labels.Installed : Labels.Ready;
    public string Tint => InstallError != null || Plugin.Error != null ? "#FFAF80" : Current ? "#69D5AA" : "#86B4FF";
    public string Action => Plugin.Error != null ? Labels.Retry : Release == null ? Labels.Checking :
        !Supported ? Labels.ViewRelease : Updating ? Labels.Update : Current ? Labels.Current : Labels.Install;
}
