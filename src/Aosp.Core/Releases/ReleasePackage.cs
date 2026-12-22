using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Aosp.Core;

[Flags]
public enum ReleasePlatform { Unknown = 0, Win = 1, Mac = 2, Linux = 4 }

// Detect OS support independently of the current host and selected plugin formats.
// A package can advertise an OS without being installable (e.g. a macOS .pkg).
internal sealed class ReleasePackage
{
    public static ReleasePlatform Current => OperatingSystem.IsWindows() ? ReleasePlatform.Win :
        OperatingSystem.IsMacOS() ? ReleasePlatform.Mac : ReleasePlatform.Linux;
    public static bool Arm => RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
    public ReleaseAsset Asset { get; }
    public ReleasePlatform Platforms { get; }
    private readonly string stem;
    private readonly bool arm, intel, au, excluded, downloadOnly;
    internal readonly record struct Hint(ReleasePlatform Platforms, bool Arm, bool Intel);

    private static string Normalize(string text) => text.ToLowerInvariant().Replace("x86_64", "x64").Replace("x86-64", "x64");
    private static bool IsArm(string text) => Regex.IsMatch(text, @"aarch64|arm64|apple[ ._-]?silicon|(?<![a-z])m[1-9](?![a-z0-9])");
    private static bool IsIntel(string text) => Regex.IsMatch(text, @"x64|amd64|intel|(?<!dar)win64");

    private static ReleasePlatform Detect(string text)
    {
        var platforms = ReleasePlatform.Unknown;
        if (Regex.IsMatch(text, @"windows|(?<![a-z])win(32|64|x64|arm64)?(?![a-z])|(?<!dar)win64")) platforms |= ReleasePlatform.Win;
        if (Regex.IsMatch(text, @"macos|osx|darwin|(?<![a-z])(mac( *os( *x)?)?|apple[ ._-]?silicon)(?![a-z])")) platforms |= ReleasePlatform.Mac;
        if (Regex.IsMatch(text, @"linux|(?<![a-z])(ubuntu|debian|fedora|appimage)(?![a-z])")) platforms |= ReleasePlatform.Linux;
        return platforms;
    }

    // Unlabelled attachments such as Iriscope.vst3 sometimes specify the target only
    // in the release description. Don't count planned ports or infer a universal build.
    public static Hint DescriptionHint(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return default;
        var platforms = ReleasePlatform.Unknown;
        bool arm = false, intel = false;
        foreach (string line in Normalize(description).Split(["\n", ". ", "。"], StringSplitOptions.RemoveEmptyEntries))
        {
            if (Regex.IsMatch(line, @"\b(no|not|unsupported|except|planned|soon|future|without|unavailable)\b|in development|暂不|不支持")) continue;
            var os = Detect(line);
            if (os == ReleasePlatform.Unknown) continue;
            platforms |= os;
            arm |= IsArm(line);
            intel |= IsIntel(line);
        }
        return new Hint(platforms, arm, intel);
    }

    public static bool IsPackage(string name) => !string.IsNullOrWhiteSpace(name) &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.Contains('\\') &&
        Regex.IsMatch(name, @"\.(zip|vst3|clap|aaxplugin|component|dmg|pkg|exe|msi|deb|rpm|appimage|tar\.(gz|xz|bz2|zst)|tgz|7z)\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public ReleasePackage(ReleaseAsset asset, Hint hint, string? label = null)
    {
        Asset = asset;
        string lower = asset.Name.ToLowerInvariant();
        stem = Normalize(Path.GetFileNameWithoutExtension(lower));
        if (!string.IsNullOrEmpty(label) && Detect(stem) == ReleasePlatform.Unknown) stem += " " + Normalize(label);
        excluded = Regex.IsMatch(stem, @"(^|[^a-z])(android|ios|debug|pdb|symbols|src|sources?|checksums?|manual|docs|presets?)(?![a-z])");
        if (excluded) return;
        au = Regex.IsMatch(stem, @"(^|[._ +()-])(au(v?2)?|component|audiounits?)([._ +()-]|$)");
        Platforms = Path.GetExtension(lower) switch
        {
            ".exe" or ".msi" => ReleasePlatform.Win,
            ".dmg" or ".pkg" or ".component" => ReleasePlatform.Mac,
            ".deb" or ".rpm" or ".appimage" => ReleasePlatform.Linux,
            _ => Detect(stem)
        };
        if (Platforms == ReleasePlatform.Unknown && au) Platforms = ReleasePlatform.Mac;
        if (Platforms == ReleasePlatform.Unknown) Platforms = hint.Platforms;
        arm = IsArm(stem);
        intel = IsIntel(stem);
        if (!arm && !intel && !stem.Contains("universal") && hint.Platforms == Platforms &&
            Platforms is ReleasePlatform.Win or ReleasePlatform.Mac or ReleasePlatform.Linux)
            (arm, intel) = (hint.Arm, hint.Intel);
        downloadOnly = Regex.IsMatch(stem, @"(^|[^a-z])(installer|setup)(?![a-z])") ||
            (!lower.EndsWith(".zip", StringComparison.Ordinal) && !LibraryStore.IsPluginName(lower));
    }

    public int Score(PluginFormat format, ReleasePlatform target, bool isArm, bool manual = false)
    {
        if (downloadOnly != manual || manual && Platforms == ReleasePlatform.Unknown) return 0;
        if (Platforms != ReleasePlatform.Unknown && (Platforms & target) == 0) return 0;
        if (excluded || Regex.IsMatch(stem, @"win32|32-?bit|x86(?!64)|i[3-6]86|armv7|(?<![a-z])arm(?![a-z0-9])")) return 0;
        if (isArm ? intel && !arm : arm && !intel) return 0;

        bool direct = (format == PluginFormat.VST3 || (format == PluginFormat.CLAP && target != ReleasePlatform.Mac))
            && format.Matches(Asset.Name);
        if (!manual && !direct && !Asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return 0;
        bool explicitFormat = direct || (format == PluginFormat.AU ? au : stem.Contains(format.ToString().ToLowerInvariant()));
        if (!explicitFormat && (Platforms == ReleasePlatform.Unknown || au ||
            Regex.IsMatch(stem, "vst3|clap|aax|auv3|vst2|standalone"))) return 0;
        return (Platforms == target ? 16 : Platforms != ReleasePlatform.Unknown ? 8 : 0)
            + (explicitFormat ? 4 : 0) + (arm || intel ? 2 : 0) + (direct ? 1 : 0);
    }
}
