using System.Text.Json;

namespace Aosp.Core;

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

    public IReadOnlyList<Repository> LoadSubscriptions()
    {
        if (!File.Exists(SubscriptionsPath))
        {
            using var defaults = typeof(LibraryStore).Assembly.GetManifestResourceStream("Aosp.Core.subscriptions.json")
                ?? throw new InvalidOperationException("找不到内置订阅列表。");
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
                throw new InvalidDataException($"subscriptions.json 第 {result.Count + 1} 项无效。{error.Message}", error);
            }
            if (!keys.Add(repo.Key))
                throw new InvalidDataException($"subscriptions.json 中的仓库 {repo.Key} 重复。");
            result.Add(repo);
        }
        return result;
    }

    public void Add(Repository repo)
    {
        var repos = LoadSubscriptions();
        if (repos.Any(item => Same(item.Key, repo.Key)))
            throw new InvalidOperationException($"已订阅 {repo.Key}。");
        Save(SubscriptionsPath, repos.Append(repo).Select(item => item.Url).ToArray());
    }

    public void Remove(Repository repo)
    {
        var repos = LoadSubscriptions();
        Save(SubscriptionsPath, repos.Where(item => !Same(item.Key, repo.Key)).Select(item => item.Url).ToArray());
    }

    public string InstallDirectory
    {
        get => File.Exists(settingsPath) ? NormalizeDirectory(Read<Settings>(settingsPath).InstallDirectory) : DefaultDirectory;
        set => Save(settingsPath, new Settings(NormalizeDirectory(value)));
    }

    public void RecordInstall(Repository repo, string version, string directory, string[] pluginNames)
    {
        directory = NormalizeDirectory(directory);
        if (pluginNames.Length == 0 || pluginNames.Any(name => !IsPluginName(name)) || string.IsNullOrWhiteSpace(version))
            throw new InvalidDataException("缺少有效的 VST3 文件名或版本号。");

        var plugins = pluginNames.Select(name =>
        {
            var binary = PluginVersion.FindBinary(directory, name)
                ?? throw new FileNotFoundException($"安装后未找到插件 {name}。");
            return PluginStamp.FromFile(name, binary);
        }).ToArray();

        var receipts = ReadReceipts();
        receipts.RemoveAll(item => item.Matches(repo, directory));
        receipts.Add(new Receipt(repo.Key, directory, version, plugins));
        Save(receiptsPath, receipts);
    }

    public string? GetLocalVersion(Repository repo, string directory, string? assetName = null,
        string? assetDigest = null, string? assetVersion = null)
    {
        directory = NormalizeDirectory(directory);
        var receipt = ReadReceipts().Find(item => item.Matches(repo, directory));
        var names = receipt?.Plugins.Select(p => p.Name).ToArray() ?? PluginVersion.Candidates(repo, directory, assetName);
        var found = new List<FileInfo>();
        foreach (var name in names)
        {
            if (PluginVersion.FindBinary(directory, name) is { } binary)
                found.Add(binary);
        }
        if (found.Count == 0) return null;
        if (found.Count < names.Length) return "未知";

        // A receipt only describes the exact files that AOSP last installed at this location.
        if (receipt != null && receipt.Plugins.Select((stamp, i) => stamp == PluginStamp.FromFile(names[i], found[i])).All(v => v))
            return receipt.Version;

        if (found.Count == 1 && Same(names[0], assetName) && !string.IsNullOrEmpty(assetVersion)
            && PluginVersion.MatchesDigest(found[0], assetDigest))
            return assetVersion;

        var versions = names.Select((name, i) => PluginVersion.Inspect(directory, name, found[i])).Distinct().ToArray();
        return versions.Length == 1 ? versions[0] : "未知";
    }

    private List<Receipt> ReadReceipts()
    {
        if (!File.Exists(receiptsPath)) return [];
        var receipts = Read<List<Receipt>>(receiptsPath);
        if (receipts.Any(r => r is null || string.IsNullOrWhiteSpace(r.Repository)
            || string.IsNullOrWhiteSpace(r.Directory) || string.IsNullOrWhiteSpace(r.Version)
            || r.Plugins is not { Length: > 0 } || r.Plugins.Any(p => p is null || !IsPluginName(p.Name))))
            throw new InvalidDataException("installs.json 中的安装记录无效。");
        return receipts;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    internal static bool IsPluginName(string? name) => !string.IsNullOrWhiteSpace(name)
        && name.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase)
        && !name.Contains((char)92)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) == -1;

    private static string NormalizeDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path.Trim()))
            throw new ArgumentException("请输入完整的安装目录路径。");
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal)
            || path[Path.GetPathRoot(path)!.Length..].Split(Path.DirectorySeparatorChar).Any(s => s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new ArgumentException("安装目录路径无效。");
        if (File.Exists(path)) throw new ArgumentException("安装路径指向文件，请选择目录。");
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
            throw new InvalidDataException($"{Path.GetFileName(path)} 格式无效，请检查第 {(error.LineNumber ?? 0) + 1} 行。", error);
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

    private sealed record Settings(string InstallDirectory);
    private sealed record Receipt(string Repository, string Directory, string Version, PluginStamp[] Plugins)
    {
        public bool Matches(Repository repo, string directory) => Same(Repository, repo.Key) && string.Equals(Directory, directory, NativePlugin.PathComparison);
    }

    private sealed record PluginStamp(string Name, long Length, long LastWriteUtcTicks)
    {
        public static PluginStamp FromFile(string name, FileInfo file) => new(name, file.Length, file.LastWriteTimeUtc.Ticks);
    }
}
