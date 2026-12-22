using System.Globalization;
using System.Reflection;

namespace Aosp.Core;

public readonly struct AppVersion : IComparable<AppVersion>, IEquatable<AppVersion>
{
    private readonly int[] numbers;
    private readonly string[] prerelease;

    private AppVersion(int[] numbers, string[] prerelease)
    {
        this.numbers = numbers;
        this.prerelease = prerelease;
    }

    public bool IsPrerelease => prerelease is { Length: > 0 };

    public static string FromAssembly(Assembly assembly)
    {
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var cleaned = Clean(info);
            if (TryParse(cleaned, out _)) return cleaned;
        }
        var version = assembly.GetName().Version;
        if (version == null) return "0.0.0";
        return version.Revision > 0
            ? $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}.{version.Revision}"
            : $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
    }

    public static string Clean(string? version)
    {
        var text = version?.Trim() ?? "";
        int build = text.IndexOf('+');
        if (build >= 0) text = text[..build].Trim();
        if (text.Length > 1 && text[0] is 'v' or 'V' && char.IsAsciiDigit(text[1])) text = text[1..];
        return text;
    }

    public static bool TryParse(string? input, out AppVersion version)
    {
        version = default;
        var text = Clean(input);
        if (text.Length == 0) return false;

        string core = text;
        string[] pre = [];
        int dash = text.IndexOf('-');
        if (dash >= 0)
        {
            core = text[..dash];
            var suffix = text[(dash + 1)..];
            if (suffix.Length == 0) return false;
            pre = suffix.Split('.');
            if (pre.Any(part => part.Length == 0)) return false;
        }

        var segments = core.Split('.');
        if (segments.Length is < 1 or > 4) return false;
        var parsed = new int[segments.Length];
        for (int i = 0; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], NumberStyles.None, CultureInfo.InvariantCulture, out parsed[i]))
                return false;
        }
        version = new AppVersion(parsed, pre);
        return true;
    }

    public static bool IsUpdateAvailable(string current, string candidate, bool candidatePrerelease = false)
    {
        if (!TryParse(current, out var currentVersion) || !TryParse(candidate, out var candidateVersion))
            return false;
        if ((candidatePrerelease || candidateVersion.IsPrerelease) && !currentVersion.IsPrerelease)
            return false;
        return candidateVersion.CompareTo(currentVersion) > 0;
    }

    public int CompareTo(AppVersion other)
    {
        var left = numbers ?? [];
        var right = other.numbers ?? [];
        int length = Math.Max(left.Length, right.Length);
        for (int i = 0; i < length; i++)
        {
            int a = i < left.Length ? left[i] : 0;
            int b = i < right.Length ? right[i] : 0;
            int cmp = a.CompareTo(b);
            if (cmp != 0) return cmp;
        }

        var leftPre = prerelease ?? [];
        var rightPre = other.prerelease ?? [];
        if (leftPre.Length == 0 && rightPre.Length == 0) return 0;
        if (leftPre.Length == 0) return 1;
        if (rightPre.Length == 0) return -1;

        int preLength = Math.Min(leftPre.Length, rightPre.Length);
        for (int i = 0; i < preLength; i++)
        {
            bool leftNum = long.TryParse(leftPre[i], NumberStyles.None, CultureInfo.InvariantCulture, out long a);
            bool rightNum = long.TryParse(rightPre[i], NumberStyles.None, CultureInfo.InvariantCulture, out long b);
            int cmp = (leftNum, rightNum) switch
            {
                (true, true) => a.CompareTo(b),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.Compare(leftPre[i], rightPre[i], StringComparison.OrdinalIgnoreCase)
            };
            if (cmp != 0) return cmp;
        }
        return leftPre.Length.CompareTo(rightPre.Length);
    }

    public bool Equals(AppVersion other) => CompareTo(other) == 0;
    public override bool Equals(object? obj) => obj is AppVersion other && Equals(other);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        var parts = numbers ?? [];
        int end = parts.Length;
        while (end > 1 && parts[end - 1] == 0) end--;
        for (int i = 0; i < end; i++) hash.Add(parts[i]);
        foreach (var part in prerelease ?? []) hash.Add(part, StringComparer.OrdinalIgnoreCase);
        return hash.ToHashCode();
    }
}

// Called on the application's dispatcher. Only network requests run asynchronously.
public sealed class AppUpdateChecker(
    string currentVersion,
    Func<Repository, CancellationToken, Task<PluginRelease>> lookup,
    Repository? repository = null)
{
    public static readonly Repository DefaultRepository = new("Reguluz", "AOSP");

    internal static ReleaseAsset? SelectPackage(IEnumerable<ReleaseAsset> assets, string tag, ReleasePlatform os, bool arm)
    {
        string arch = arm ? "arm64" : "x64";
        string? suffix = os switch
        {
            ReleasePlatform.Win => $"win-{arch}.zip",
            ReleasePlatform.Mac => $"macos-{arch}.zip",
            ReleasePlatform.Linux => $"linux-{arch}.tar.gz",
            _ => null
        };
        string name = $"AOSP-v{AppVersion.Clean(tag)}-{suffix}";
        return suffix == null ? null : assets.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public Repository Repository { get; } = repository ?? DefaultRepository;
    public string CurrentVersion { get; } = AppVersion.Clean(currentVersion);
    public PluginRelease? LatestRelease { get; private set; }
    public string? Error { get; private set; }
    public bool Checking { get; private set; }
    public DateTime? LastCheck { get; private set; }
    public bool HasUpdate => Error == null && LatestRelease is { } release &&
        AppVersion.IsUpdateAvailable(CurrentVersion, release.Version, release.Prerelease);
    public event Action? Changed;

    private bool checkAgain;
    private CancellationTokenSource? round;

    public async Task CheckAsync(CancellationToken token, bool force = false)
    {
        if (Checking)
        {
            if (force)
            {
                checkAgain = true;
                round?.Cancel();
            }
            return;
        }

        Checking = true;
        Changed?.Invoke();
        try
        {
            do
            {
                checkAgain = false;
                using var current = CancellationTokenSource.CreateLinkedTokenSource(token);
                round = current;
                try
                {
                    LatestRelease = await lookup(Repository, current.Token);
                    Error = null;
                    LastCheck = DateTime.Now;
                }
                catch (OperationCanceledException) when (current.IsCancellationRequested)
                {
                    if (!checkAgain) break;
                }
                catch (Exception ex)
                {
                    Error = ex is OperationCanceledException ? Labels.ConnectionTimeout : ex.Message;
                }
            } while (checkAgain && !token.IsCancellationRequested);
        }
        finally
        {
            round = null;
            Checking = false;
            Changed?.Invoke();
        }
    }
}
