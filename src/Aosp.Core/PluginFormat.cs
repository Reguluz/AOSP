namespace Aosp.Core;

public enum PluginFormat { VST3, CLAP, AAX, AU }

public static class PluginFormats
{
    public static IReadOnlyList<PluginFormat> Supported { get; } = Enum.GetValues<PluginFormat>()
        .Where(f => f switch
        {
            PluginFormat.AAX => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(),
            PluginFormat.AU => OperatingSystem.IsMacOS(),
            _ => true
        }).ToArray();

    public static string Extension(this PluginFormat format) => format switch
    {
        PluginFormat.VST3 => ".vst3",
        PluginFormat.CLAP => ".clap",
        PluginFormat.AAX => ".aaxplugin",
        PluginFormat.AU => ".component",
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static string DefaultPath(this PluginFormat format)
    {
        format.RequireSupported();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return format switch
        {
            PluginFormat.VST3 => LibraryStore.DefaultDirectory,
            PluginFormat.CLAP when OperatingSystem.IsWindows() => Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Common", "CLAP"),
            PluginFormat.CLAP => Path.Combine(home, OperatingSystem.IsMacOS() ? "Library/Audio/Plug-Ins/CLAP" : ".clap"),
            PluginFormat.AU => Path.Combine(home, "Library/Audio/Plug-Ins/Components"),
            PluginFormat.AAX when OperatingSystem.IsMacOS() => "/Library/Application Support/Avid/Audio/Plug-Ins",
            PluginFormat.AAX => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                "Avid", "Audio", "Plug-Ins"),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
    }

    internal static void RequireSupported(this PluginFormat format)
    {
        if (!Supported.Contains(format)) throw new PlatformNotSupportedException(Labels.Platform(format));
    }

    internal static bool Matches(this PluginFormat format, string name) =>
        name.Length > format.Extension().Length && name.EndsWith(format.Extension(), StringComparison.OrdinalIgnoreCase);

    internal static bool AllowsFile(this PluginFormat format) =>
        format == PluginFormat.VST3 || (format == PluginFormat.CLAP && !OperatingSystem.IsMacOS());
}
