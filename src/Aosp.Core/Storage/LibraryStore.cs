using System.Text.Json;

namespace Aosp.Core;

public sealed record FormatPreference(PluginFormat Format, bool Enabled, string[] Paths)
{
    public string Text => string.Join(Environment.NewLine, Paths);
    public static FormatPreference FromText(PluginFormat format, bool enabled, string? text) =>
        new(format, enabled, (text ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

public sealed record InstallTarget(PluginFormat Format, string Directory);

public sealed class LibraryStore
{
    public static string DefaultDirectory => OperatingSystem.IsWindows() ? @"C:\Program Files\Common Files\VST3" :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            OperatingSystem.IsMacOS() ? "Library/Audio/Plug-Ins/VST3" : ".vst3");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string settingsPath;
    private readonly string receiptsPath;

    public LibraryStore(string dataDirectory, string applicationDirectory)
    {
        var root = Directory.CreateDirectory(dataDirectory).FullName;
        SubscriptionsPath = Path.Combine(Path.GetFullPath(applicationDirectory), "subscriptions.json");
        settingsPath = Path.Combine(root, "settings.json");
        receiptsPath = Path.Combine(root, "installs.json");
    }

    public string SubscriptionsPath { get; }

    private static Stream Defaults() => typeof(LibraryStore).Assembly.GetManifestResourceStream("Aosp.Core.subscriptions.json")
        ?? throw new InvalidOperationException(Labels.NoDefaults);

    public IReadOnlyList<Repository> LoadSubscriptions()
    {
        if (!File.Exists(SubscriptionsPath))
        {
            using var defaults = Defaults();
            using var file = new FileStream(SubscriptionsPath, FileMode.CreateNew, FileAccess.Write);
            defaults.CopyTo(file);
        }

        var entries = Read<string[]>(SubscriptionsPath);
        var result = new List<Repository>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            Repository repo;
            try
            {
                repo = Repository.Parse(entry ?? "");
            }
            catch (FormatException error)
            {
                throw new InvalidDataException(Labels.InvalidEntry(result.Count + 1, error.Message), error);
            }
            if (!keys.Add(repo.Key))
                throw new InvalidDataException(Labels.DuplicateEntry(repo.Key));
            result.Add(repo);
        }
        // Replace only the old suite entry, after validating the entire file. Persist once
        // so removing an individual plugin later won't re-subscribe it on restart.
        if (result.Any(JSonic.IsSuite))
        {
            using var defaults = Defaults();
            var projects = JsonSerializer.Deserialize<string[]>(defaults, Json)!.Select(Repository.Parse)
                .Where(repo => JSonic.Product(repo) != null && !keys.Contains(repo.Key)).ToList();
            var migrated = new List<string>();
            for (int i = 0; i < result.Count; i++)
            {
                if (!JSonic.IsSuite(result[i])) migrated.Add(entries[i]);
                else
                {
                    migrated.AddRange(projects.Select(p => p.Url));
                    projects.Clear();
                }
            }
            Save(SubscriptionsPath, migrated);
            return migrated.Select(Repository.Parse).ToArray();
        }
        return result;
    }

    public void Add(Repository repo)
    {
        var repos = LoadSubscriptions();
        if (repos.Any(item => Same(item.Key, repo.Key)))
            throw new InvalidOperationException(Labels.AlreadySubscribed(repo.Key));
        Save(SubscriptionsPath, repos.Append(repo).Select(item => item.Url).ToArray());
    }

    public void Remove(Repository repo)
    {
        var repos = LoadSubscriptions();
        Save(SubscriptionsPath, repos.Where(item => !Same(item.Key, repo.Key)).Select(item => item.Url).ToArray());
    }

    private Settings LoadSettings() => File.Exists(settingsPath) ? Read<Settings>(settingsPath) : new(DefaultDirectory);

    public bool AutoDownload => LoadSettings().AutoDownload ?? true;

    public string Language => LoadSettings().Language switch
    {
        null => Labels.SystemLanguage(),
        Labels.Chinese => Labels.Chinese,
        Labels.Japanese => Labels.Japanese,
        _ => Labels.English
    };

    public void InitializeLanguage()
    {
        try
        {
            var settings = LoadSettings();
            Labels.Use(settings.Language ?? Labels.SystemLanguage());
            if (settings.Language == null)
                Save(settingsPath, settings with { Language = Labels.Language });
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Keep malformed or inaccessible settings intact and let the library show its error.
            Labels.Use(Labels.SystemLanguage());
        }
    }

    public FormatPreference[] Preferences()
    {
        var settings = LoadSettings();
        return PluginFormats.Supported.Select(format =>
        {
            var paths = settings.Paths?.GetValueOrDefault(format) ?? [settings.PathFor(format)];
            return new FormatPreference(format, settings.Enabled?.Contains(format) ?? settings.Format == format, paths);
        }).ToArray();
    }

    public InstallTarget[] Targets()
    {
        var targets = Preferences().Where(p => p.Enabled)
            .SelectMany(p => p.Paths.Select(path => new InstallTarget(p.Format, NormalizeDirectory(path)))).ToArray();
        if (targets.Length == 0) throw new InvalidDataException(Labels.SelectTarget);
        return targets;
    }

    public void SavePreferences(IEnumerable<FormatPreference> preferences, string? language = null, bool? autoDownload = null)
    {
        var paths = new Dictionary<PluginFormat, string[]>();
        var enabled = new List<PluginFormat>();
        foreach (var entry in preferences)
        {
            entry.Format.RequireSupported();
            var locations = entry.Paths.Select(NormalizeDirectory)
                .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).ToArray();
            if (locations.Length == 0 && entry.Enabled)
                throw new ArgumentException(Labels.SelectFolder(entry.Format));
            paths.Add(entry.Format, locations.Length == 0 ? [entry.Format.DefaultPath()] : locations);
            if (entry.Enabled) enabled.Add(entry.Format);
        }
        if (enabled.Count == 0) throw new ArgumentException(Labels.SelectFormat);
        var first = paths.ToDictionary(pair => pair.Key, pair => pair.Value[0]);
        Save(settingsPath, new Settings(first.GetValueOrDefault(PluginFormat.VST3, DefaultDirectory),
            enabled[0], first, enabled.ToArray(), paths, language ?? Language, autoDownload ?? AutoDownload));
    }

    public (PluginFormat Format, string Directory) Target
    {
        get
        {
            var settings = LoadSettings();
            return (settings.Format, settings.PathFor(settings.Format));
        }
    }

    public string DirectoryFor(PluginFormat format) => LoadSettings().PathFor(format);

    public void SelectFormat(PluginFormat format, string directory)
    {
        format.RequireSupported();
        var path = NormalizeDirectory(directory);
        SavePreferences(Preferences().Select(p => p.Format == format
            ? new FormatPreference(format, true, [path]) : p with { Enabled = false }));
    }

    public string InstallDirectory
    {
        get => Target.Directory;
        set => SelectFormat(LoadSettings().Format, value);
    }

    public void RecordInstall(Repository repo, string version, string directory, string[] pluginNames,
        PluginFormat format = PluginFormat.VST3)
    {
        directory = NormalizeDirectory(directory);
        if (pluginNames.Length == 0 || pluginNames.Any(name => !IsPluginName(name) || !format.Matches(name)) || string.IsNullOrWhiteSpace(version))
            throw new InvalidDataException(Labels.MissingVersion);

        var plugins = pluginNames.Select(name =>
        {
            var binary = PluginVersion.FindBinary(directory, name)
                ?? throw new FileNotFoundException(Labels.MissingAfterInstall(name));
            return PluginStamp.FromFile(name, binary);
        }).ToArray();

        var receipts = ReadReceipts();
        receipts.RemoveAll(item => item.Matches(repo, directory, format));
        receipts.Add(new Receipt(repo.Key, directory, version, plugins));
        Save(receiptsPath, receipts);
    }

    public string? GetLocalVersion(Repository repo, string directory, string? assetName = null,
        string? assetDigest = null, string? assetVersion = null, PluginFormat format = PluginFormat.VST3)
    {
        directory = NormalizeDirectory(directory);
        var receipt = ReadReceipts().Find(item => item.Matches(repo, directory, format));
        var names = receipt?.Plugins.Select(p => p.Name).ToArray() ?? PluginVersion.Candidates(repo, directory, assetName, format);
        var found = new List<FileInfo>();
        foreach (var name in names)
        {
            if (PluginVersion.FindBinary(directory, name) is { } binary)
                found.Add(binary);
        }
        if (found.Count == 0) return null;
        if (found.Count < names.Length) return Labels.Unknown;

        // A receipt only describes the exact files that AOSP last installed at this location.
        if (receipt != null && receipt.Plugins.Select((stamp, i) => stamp == PluginStamp.FromFile(names[i], found[i])).All(v => v))
            return receipt.Version;

        if (found.Count == 1 && Same(names[0], assetName) && !string.IsNullOrEmpty(assetVersion)
            && PluginVersion.MatchesDigest(found[0], assetDigest))
            return assetVersion;

        var versions = names.Select((name, i) => PluginVersion.Inspect(directory, name, found[i])).Distinct().ToArray();
        return versions.Length == 1 ? versions[0] : Labels.Unknown;
    }

    public UninstallTarget[] GetUninstallTargets(Repository repo, IEnumerable<InstallTarget> targets,
        PluginRelease? release = null)
    {
        var receipts = ReadReceipts().Where(receipt => Same(receipt.Repository, repo.Key)).ToArray();
        var locations = targets.ToList();
        // Old configured locations and disabled formats can still contain installed files.
        foreach (var receipt in receipts)
            foreach (var format in PluginFormats.Supported.Where(format => receipt.Plugins.Any(plugin => format.Matches(plugin.Name))))
                locations.Add(new InstallTarget(format, NormalizeDirectory(receipt.Directory)));

        var result = new List<UninstallTarget>();
        foreach (var location in locations)
        {
            location.Format.RequireSupported();
            var configured = NormalizeDirectory(location.Directory);
            if (!Directory.Exists(configured)) continue;
            var directory = PluginUninstaller.CanonicalDirectory(configured);
            var recorded = receipts.Where(receipt => SameDirectory(receipt.Directory, directory))
                .SelectMany(receipt => receipt.Plugins)
                .Where(plugin => location.Format.Matches(plugin.Name) && ExistsIncludingLink(Path.Combine(directory, plugin.Name)))
                .Select(plugin => plugin.Name).ToArray();
            var asset = release?.Destinations.FirstOrDefault(destination => destination.Target == location)?.Asset
                ?? (release?.Asset?.Format == location.Format ? release.Asset : null);
            var names = recorded.Length > 0 ? recorded
                : PluginVersion.Candidates(repo, directory, asset?.Name, location.Format);
            names = names.Where(name => IsPluginName(name) && location.Format.Matches(name) &&
                    ExistsIncludingLink(Path.Combine(directory, name)))
                .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).ToArray();
            if (names.Length == 0) continue;
            var existing = result.FindIndex(target => target.Format == location.Format &&
                string.Equals(target.Directory, directory, NativePlugin.PathComparison));
            if (existing >= 0)
            {
                var previous = result[existing];
                result[existing] = previous with
                {
                    PluginNames = previous.PluginNames.Concat(names)
                        .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).ToArray()
                };
            }
            else result.Add(PluginUninstaller.Capture(new(location.Format, directory, names)));
        }
        return result.ToArray();
    }

    public void ForgetInstall(Repository repo, UninstallTarget target)
    {
        PluginUninstaller.ValidateTarget(target);
        var names = target.PluginNames.ToHashSet(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var receipts = ReadReceipts();
        for (int index = receipts.Count - 1; index >= 0; index--)
        {
            var receipt = receipts[index];
            if (!Same(receipt.Repository, repo.Key) || !SameDirectory(receipt.Directory, target.Directory)) continue;
            var remaining = receipt.Plugins.Where(plugin => !names.Contains(plugin.Name)).ToArray();
            if (remaining.Length == 0) receipts.RemoveAt(index);
            else if (remaining.Length != receipt.Plugins.Length) receipts[index] = receipt with { Plugins = remaining };
        }
        Save(receiptsPath, receipts);
    }

    private static bool ExistsIncludingLink(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    private static bool SameDirectory(string first, string second)
    {
        first = NormalizeDirectory(first);
        second = NormalizeDirectory(second);
        if (string.Equals(first, second, NativePlugin.PathComparison)) return true;
        return Directory.Exists(first) && Directory.Exists(second) && string.Equals(
            PluginUninstaller.CanonicalDirectory(first), PluginUninstaller.CanonicalDirectory(second), NativePlugin.PathComparison);
    }

    private List<Receipt> ReadReceipts()
    {
        if (!File.Exists(receiptsPath)) return [];
        var receipts = Read<List<Receipt>>(receiptsPath);
        if (receipts.Any(r => r is null || string.IsNullOrWhiteSpace(r.Repository)
            || string.IsNullOrWhiteSpace(r.Directory) || string.IsNullOrWhiteSpace(r.Version)
            || r.Plugins is not { Length: > 0 } || r.Plugins.Any(p => p is null || !IsPluginName(p.Name))))
            throw new InvalidDataException(Labels.InvalidReceipt);
        return receipts;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    internal static bool IsPluginName(string? name) => !string.IsNullOrWhiteSpace(name)
        && Enum.GetValues<PluginFormat>().Any(f => f.Matches(name))
        && !name.Contains((char)92)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) == -1;

    private static string NormalizeDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path.Trim()))
            throw new ArgumentException(Labels.AbsolutePath);
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal)
            || path[Path.GetPathRoot(path)!.Length..].Split(Path.DirectorySeparatorChar).Any(s => s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new ArgumentException(Labels.InvalidPath);
        if (File.Exists(path)) throw new ArgumentException(Labels.PathIsFile);
        return path;
    }

    private static T Read<T>(string path) where T : class
    {
        try
        {
            using var file = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(file, Json) ?? throw new JsonException();
        }
        catch (JsonException error)
        {
            throw new InvalidDataException(Labels.InvalidJson(Path.GetFileName(path), (error.LineNumber ?? 0) + 1), error);
        }
    }

    private static void Save<T>(string path, T value)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(file, value, Json);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    // Keep the original VST3 field so existing settings remain valid.
    private sealed record Settings(string InstallDirectory, PluginFormat Format = PluginFormat.VST3,
        Dictionary<PluginFormat, string>? Folders = null, PluginFormat[]? Enabled = null,
        Dictionary<PluginFormat, string[]>? Paths = null, string? Language = null, bool? AutoDownload = null)
    {
        public string PathFor(PluginFormat format)
        {
            format.RequireSupported();
            return NormalizeDirectory(format == PluginFormat.VST3 ? InstallDirectory :
                Folders?.GetValueOrDefault(format) ?? format.DefaultPath());
        }
    }
    private sealed record Receipt(string Repository, string Directory, string Version, PluginStamp[] Plugins)
    {
        public bool Matches(Repository repo, string directory, PluginFormat format) =>
            format.Matches(Plugins[0].Name) && Same(Repository, repo.Key) && string.Equals(Directory, directory, NativePlugin.PathComparison);
    }

    private sealed record PluginStamp(string Name, long Length, long LastWriteUtcTicks)
    {
        public static PluginStamp FromFile(string name, FileInfo file) => new(name, file.Length, file.LastWriteTimeUtc.Ticks);
    }
}
