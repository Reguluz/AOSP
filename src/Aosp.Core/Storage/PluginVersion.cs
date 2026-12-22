using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Aosp.Core;

// Read metadata only. AOSP never loads an audio plug-in into the launcher process.
internal static class PluginVersion
{
    // J-Sonic's Windows archive contains a suite, with no file named Multi-Compressor.vst3.
    private static readonly string[] LegacySuite =
    [
        "Kuo Stereo.vst3", "Kuo Velvet.vst3", "Lan Reverb.vst3", "Nian Saturator.vst3",
        "Qin Synth.vst3", "Ren Transformer.vst3", "Shun De-Esser.vst3", "Xuan Phase.vst3",
        "Yinyang Compressor.vst3", "Zao Drive.vst3"
    ];

    public static string[] Candidates(Repository repo, string directory, string? assetName, PluginFormat format)
    {
        if (format == PluginFormat.VST3 && JSonic.IsSuite(repo)) return LegacySuite;
        if (JSonic.Product(repo) is { } product) return [product + format.Extension()];

        if (assetName != null && format.Matches(assetName) && LibraryStore.IsPluginName(assetName) && FindBinary(directory, assetName) != null)
            return [assetName];
        var name = format.Matches(repo.Name) ? repo.Name : repo.Name + format.Extension();
        if (!LibraryStore.IsPluginName(name)) return [];
        if (FindBinary(directory, name) != null) return [name];
        var spaced = name.Replace('-', ' ').Replace('_', ' ');
        if (!OperatingSystem.IsWindows() && Directory.Exists(directory))
        {
            // Repository names often differ in case from the installed product.
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                var candidate = Path.GetFileName(path);
                if ((candidate.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                     candidate.Equals(spaced, StringComparison.OrdinalIgnoreCase)) &&
                    FindBinary(directory, candidate) != null) return [candidate];
            }
        }
        return [spaced];
    }

    public static FileInfo? FindBinary(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        var file = new FileInfo(path);
        if (file.Exists) return file;
        var bundle = new FileInfo(Path.Combine(directory, NativePlugin.BinaryPath(name)));
        if (bundle.Exists) return bundle;
        // The executable in a macOS bundle may differ from its display name.
        if (!OperatingSystem.IsMacOS() || !Directory.Exists(bundle.DirectoryName)) return null;
        var modules = bundle.Directory!.EnumerateFiles().Take(2).ToArray();
        return modules.Length == 1 ? modules[0] : null;
    }

    public static bool MatchesDigest(FileInfo file, string? digest)
    {
        // Standalone .vst3 files such as Iriscope may have no version resource.
        if (file.Length > 64 * 1024 * 1024 || digest is not { Length: 71 }
            || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            using var stream = file.OpenRead();
            return Convert.ToHexString(SHA256.HashData(stream)).Equals(digest[7..], StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static string Inspect(string directory, string name, FileInfo binary)
    {
        var contents = Path.Combine(directory, name, "Contents");
        var module = ReadModule(Path.Combine(contents, "Resources", "moduleinfo.json"))
            ?? ReadModule(Path.Combine(contents, "moduleinfo.json"));
        if (module != null) return module;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(binary.FullName);
            if (!string.IsNullOrWhiteSpace(info.ProductVersion)) return info.ProductVersion.Trim();
            if (!string.IsNullOrWhiteSpace(info.FileVersion)) return info.FileVersion.Trim();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // A running DAW can hold the binary open.
        }
        return Labels.Unknown;
    }

    private static string? ReadModule(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length > 1024 * 1024) return null;
        try
        {
            using var stream = file.OpenRead();
            using var json = JsonDocument.Parse(stream, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("Version", out var value) && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString()))
                return value.GetString()!.Trim();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // A missing or broken module descriptor can still have a versioned binary.
        }
        return null;
    }
}
