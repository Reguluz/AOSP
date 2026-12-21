using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aosp.Core;

namespace Aosp;

public sealed class PluginTile : INotifyPropertyChanged
{
    private readonly PluginLibrary library;
    private readonly HttpClient http;
    private readonly bool hasArtwork;
    private string? avatarRequest;
    public PluginStatus Plugin { get; }
    public event PropertyChangedEventHandler? PropertyChanged;

    public PluginTile(PluginStatus plugin, PluginLibrary library, HttpClient http)
    {
        Plugin = plugin;
        this.library = library;
        this.http = http;
        hasArtwork = IsSuite || IsIris;
        Icon = PluginArt.Create(IsSuite, IsIris, Name);
    }

    private PluginRelease? Release => Plugin.Release;
    public bool Compact { get; set; }
    public int IconSize => Compact ? 44 : 60;
    public int NameSize => Compact ? 16 : 21;
    public string? ReleaseTip => Plugin.Error ?? Release?.Asset?.Name ?? Release?.Url;
    private bool IsSuite => Plugin.Repository.Key.Equals("javelinmaxx/Multi-Compressor", StringComparison.OrdinalIgnoreCase);
    private bool IsIris => Plugin.Repository.Key.Equals("hachysu/iriscope", StringComparison.OrdinalIgnoreCase);
    public string Name => IsIris ? "Iriscope" : Plugin.Repository.Name;
    public string Author => "@" + Plugin.Repository.Owner;
    public string Host => Plugin.Repository.Host switch
    {
        "gitlab.com" => "GITLAB", "codeberg.org" => "CODEBERG", _ => "GITHUB"
    };
    public ImageSource Icon { get; private set; }
    public string? InstallError { get; set; }
    public string Detail => InstallError ?? Plugin.Error ?? (library.Targets.Count > 1 && Release != null ? Release.FormatSummary :
        Release is { Asset: null } ? Labels.NoWindowsPackage :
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
    public string ActionIcon => Busy ? "\uE895" : Release == null || Plugin.Error != null ? "\uE72C" :
        !Supported ? "\uE8A7" : Updating ? "\uE895" : Current ? "\uE73E" : "\uE896";

    public void Update()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        if (!hasArtwork && Release?.IconUrl is { } url && url != avatarRequest)
        {
            avatarRequest = url;
            LoadAvatar(url);
        }
    }

    private async void LoadAvatar(string url)
    {
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(2 * 1024 * 1024, deadline.Token);
            using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 128;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            Icon = image;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
        catch (Exception) { /* The generated monogram stays available offline. */ }
    }
}
