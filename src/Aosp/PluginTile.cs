using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aosp.Core;

namespace Aosp;

public sealed class PluginTile : PluginTileState, INotifyPropertyChanged
{
    private readonly HttpClient http;
    public event PropertyChangedEventHandler? PropertyChanged;

    public PluginTile(PluginStatus plugin, PluginLibrary library, HttpClient http) : base(plugin, library)
    {
        this.http = http;
        using var stream = OpenIcon();
        Icon = stream == null ? PluginArt.Create(IsSuite, IsIris, Name) : Decode(stream);
    }

    public ImageSource Icon { get; private set; }
    public bool IsSuiteCard => Suite != null;
    public string ActionIcon => IsSuiteCard ? "\uE70D" : Busy ? "\uE895" : Plugin.Release == null || Plugin.Error != null ? "\uE72C" :
        !Supported ? "\uE8A7" : Updating ? "\uE895" : Current ? "\uE73E" : "\uE896";

    public void Update()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        LoadAvatar();
    }

    private async void LoadAvatar()
    {
        try
        {
            using var stream = await LoadArtworkAsync(http,
                () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Detail))), CancellationToken.None);
            if (stream == null) return;
            Icon = Decode(stream);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
        catch (Exception) { /* Keep the offline badge. */ }
    }

    private static BitmapImage Decode(Stream stream)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 128;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
