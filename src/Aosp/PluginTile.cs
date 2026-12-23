using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aosp.Core;

namespace Aosp;

public sealed class PluginTile : PluginTileState, INotifyPropertyChanged
{
    private readonly HttpClient http;
    private readonly bool hasArtwork;
    private string? avatarRequest;
    public event PropertyChangedEventHandler? PropertyChanged;

    public PluginTile(PluginStatus plugin, PluginLibrary library, HttpClient http) : base(plugin, library)
    {
        this.http = http;
        hasArtwork = IsSuite || IsIris;
        Icon = PluginArt.Create(IsSuite, IsIris, Name);
    }

    public ImageSource Icon { get; private set; }
    public bool IsSuiteCard => Suite != null;
    public string ActionIcon => IsSuiteCard ? "\uE70D" : Busy ? "\uE895" : Plugin.Release == null || Plugin.Error != null ? "\uE72C" :
        !Supported ? "\uE8A7" : Updating ? "\uE895" : Current ? "\uE73E" : "\uE896";

    public void Update()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        if (!hasArtwork && Plugin.Release?.IconUrl is { } url && url != avatarRequest)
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
