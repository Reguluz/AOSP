using System.Net;
using System.Formats.Tar;
using System.IO.Compression;
using Aosp.Core;

namespace Aosp.Tests;

public static class AppUpdateTests
{
    public static async Task RunAsync()
    {
        VersionComparisons();
        await UpdateInstallationAsync();
        await CheckerBehaviorAsync();
        await ReleaseAssetSelectionAsync();
    }

    private sealed class BinaryReply(byte[] data) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
    }

    private static async Task UpdateInstallationAsync()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
        {
            foreach (var entryName in new[] { "AOSP.exe", "subscriptions.json" })
            {
                using var output = new StreamWriter(archive.CreateEntry(entryName).Open());
                output.Write("new");
            }
        }
        var bytes = zip.ToArray();
        using var http = new HttpClient(new BinaryReply(bytes));
        var hash = "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        const string name = "AOSP-v1.2.0-win-x64.zip";
        var asset = new ReleaseAsset(name, "https://github.com/Reguluz/AOSP/releases/download/v1.2.0/" + name, bytes.Length, hash);
        Check(AppUpdater.CanInstall(asset) && !AppUpdater.CanInstall(asset with { Digest = null })
            && !AppUpdater.CanInstall(asset with { Url = "https://example.org/" + name }), "Only verified official updates");
        var root = Directory.CreateTempSubdirectory("aosp-update-");
        try
        {
            await CheckUnixPackages(root);
            var compat = root.CreateSubdirectory("win10").FullName;
            await AppUpdater.PrepareAsync(http, asset with
            {
                Name = name.Replace("win-x64", "win10-x64"),
                Url = asset.Url.Replace("win-x64", "win10-x64")
            }, compat, default);
            Check(File.ReadAllText(Path.Combine(compat, "AOSP.exe")) == "new" &&
                !File.Exists(Path.Combine(compat, "subscriptions.json")), "Win10 update preserves subscriptions");
            var stage = root.CreateSubdirectory("stage").FullName;
            var next = Path.Combine(stage, "AOSP.exe");
            var target = Path.Combine(root.FullName, "AOSP.exe");
            var previous = Path.Combine(stage, "previous");
            File.WriteAllText(target, "old");
            await AppUpdater.PrepareAsync(http, asset, stage, default);
            Check(File.ReadAllText(next) == "new" && !File.Exists(Path.Combine(stage, "subscriptions.json")), "Preserve subscriptions");
            try { AppUpdater.Swap(target, next, previous, false, () => throw new IOException()); }
            catch (IOException) { }
            Check(File.ReadAllText(target) == "old" && File.Exists(next), "Restore after restart failure");
            AppUpdater.Swap(target, next, previous, false, () => { });
            Check(File.ReadAllText(target) == "new" && !File.Exists(previous), "Replace program");
            var bad = root.CreateSubdirectory("bad").FullName;
            try
            {
                await AppUpdater.PrepareAsync(http, asset with { Digest = "sha256:" + new string('0', 64) }, bad, default);
                throw new Exception("Accepted invalid update");
            }
            catch (InvalidDataException) { }
            Check(!File.Exists(Path.Combine(bad, "AOSP.exe")), "Verify before extraction");
            try
            {
                await AppUpdater.PrepareAsync(http, asset, root.CreateSubdirectory("cancel").FullName, new CancellationToken(true));
                throw new Exception("Ignored cancellation");
            }
            catch (OperationCanceledException) { }
        }
        finally { root.Delete(true); }
    }

    private static async Task CheckUnixPackages(DirectoryInfo root)
    {
        async Task Verify(MemoryStream package, string name, string relative)
        {
            var bytes = package.ToArray();
            using var http = new HttpClient(new BinaryReply(bytes));
            var asset = new ReleaseAsset(name, "https://github.com/Reguluz/AOSP/releases/download/v1.2.0/" + name,
                bytes.Length, "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
            var directory = root.CreateSubdirectory(name + ".stage").FullName;
            await AppUpdater.PrepareAsync(http, asset, directory, default);
            Check(File.ReadAllText(Path.Combine(directory, relative)) == "new", name);
        }

        using var mac = new MemoryStream();
        const string binary = "AOSP.app/Contents/MacOS/AOSP";
        using (var zip = new ZipArchive(mac, ZipArchiveMode.Create, true))
        {
            using var writer = new StreamWriter(zip.CreateEntry(binary).Open());
            writer.Write("new");
        }
        await Verify(mac, "AOSP-v1.2.0-macos-arm64.zip", binary);
        using var linux = new MemoryStream();
        const string folder = "AOSP-v1.2.0-linux-x64";
        using (var gzip = new GZipStream(linux, CompressionMode.Compress, true))
        using (var tar = new TarWriter(gzip))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, folder));
            using var data = new MemoryStream("new"u8.ToArray());
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, folder + "/AOSP") { DataStream = data });
        }
        await Verify(linux, folder + ".tar.gz", "AOSP");
    }

    private static void VersionComparisons()
    {
        Check(AppVersion.Clean("v1.2.0+abc1234") == "1.2.0", "Clean version prefix and build metadata");
        Check(AppVersion.FromAssembly(typeof(AppUpdateChecker).Assembly) is { Length: > 0 } current &&
            AppVersion.TryParse(current, out _), "Read assembly version");

        Check(AppVersion.IsUpdateAvailable("1.1.0", "v1.2.0"), "Newer minor version");
        Check(AppVersion.IsUpdateAvailable("1.2.0", "v1.10.0"), "Numeric minor comparison");
        Check(AppVersion.IsUpdateAvailable("1.2", "1.2.1"), "Normalized segment count");
        Check(!AppVersion.IsUpdateAvailable("1.2.0", "v1.2.0"), "Same version");
        Check(!AppVersion.IsUpdateAvailable("1.2.0+deadbeef", "v1.2.0"), "Same version with build metadata");
        Check(!AppVersion.IsUpdateAvailable("1.2.0", "v1.1.0"), "Older version is not an update");
        Check(!AppVersion.IsUpdateAvailable("1.2.0.0", "1.2"), "Trailing zero equality");

        Check(!AppVersion.IsUpdateAvailable("1.2.0", "v1.3.0-beta.1"), "Stable ignores prerelease tag");
        Check(!AppVersion.IsUpdateAvailable("1.2.0", "v1.3.0", candidatePrerelease: true), "Stable ignores prerelease flag");
        Check(AppVersion.IsUpdateAvailable("1.2.0-beta.1", "v1.2.0-beta.2", candidatePrerelease: true), "Prerelease numeric increment");
        Check(AppVersion.IsUpdateAvailable("1.2.0-beta.2", "v1.2.0-beta.10", candidatePrerelease: true), "Prerelease numeric ordering");
        Check(AppVersion.IsUpdateAvailable("1.2.0-beta.2", "v1.2.0"), "Prerelease upgrades to stable");
        Check(!AppVersion.IsUpdateAvailable("1.2.0", "nightly"), "Invalid candidate version");
        Check(!AppVersion.IsUpdateAvailable("1.2.0", "1.3.0-"), "Empty prerelease segment");
    }

    private static async Task CheckerBehaviorAsync()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var version = "v1.2.0";
        bool offline = false;
        bool timeout = false;
        var checker = new AppUpdateChecker("1.1.0", async (repo, ct) =>
        {
            Check(repo == AppUpdateChecker.DefaultRepository, "Default repository");
            calls++;
            await gate.Task.WaitAsync(ct);
            if (timeout) throw new OperationCanceledException("deadline");
            if (offline) throw new InvalidOperationException("offline");
            var asset = new ReleaseAsset($"AOSP-{version}-win-x64.zip", $"{repo.Url}/releases/download/{version}/AOSP-{version}-win-x64.zip", 1024, null);
            return new PluginRelease(version, $"{repo.Url}/releases/tag/{version}", false, asset, null);
        });

        var first = checker.CheckAsync(default);
        await checker.CheckAsync(default);
        Check(calls == 1 && checker.Checking, "Coalesce concurrent checks");
        gate.SetResult();
        await first;
        Check(!checker.Checking && checker.HasUpdate && checker.LatestRelease?.Version == "v1.2.0" && checker.LastCheck != null,
            "Detect newer AOSP release");

        offline = true;
        await checker.CheckAsync(default);
        Check(checker.Error != null && !checker.HasUpdate, "Hide stale update on failure");

        offline = false;
        timeout = true;
        await checker.CheckAsync(default);
        Check(checker.Error == Labels.ConnectionTimeout, "Timeout message");

        timeout = false;
        version = "v1.1.0";
        await checker.CheckAsync(default);
        Check(checker.Error == null && !checker.HasUpdate, "Up-to-date recovery");

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int forceRounds = 0;
        var forced = new AppUpdateChecker("1.1.0", async (repo, ct) =>
        {
            if (++forceRounds == 1)
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, ct);
            }
            return new PluginRelease("v1.3.0", $"{repo.Url}/releases/tag/v1.3.0", false, null, null);
        });
        var pending = forced.CheckAsync(default);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await forced.CheckAsync(default, force: true);
        await pending.WaitAsync(TimeSpan.FromSeconds(5));
        Check(forceRounds == 2 && forced.HasUpdate && forced.LatestRelease?.Version == "v1.3.0",
            "Forced check cancels in-flight round and retries");
    }

    private static async Task ReleaseAssetSelectionAsync()
    {
        using var http = new HttpClient(new SingleReply("""
            [
              {"tag_name":"v1.2.0","draft":false,"prerelease":false,"assets":[
                {"name":"SHA256SUMS.txt","size":90},
                {"name":"AOSP-v1.1.0-linux-x64.tar.gz","size":1},
                {"name":"AOSP-v1.2.0-linux-x64.zip","size":2},
                {"name":"AOSP-v1.2.0-linux-arm64.tar.gz","size":31000000},
                {"name":"AOSP-v1.2.0-linux-x64.tar.gz","size":32000000},
                {"name":"AOSP-v1.2.0-macos-x64.dmg","size":35000000},
                {"name":"AOSP-v1.2.0-macos-arm64.dmg","size":36000000},
                {"name":"AOSP-v1.2.0-macos-x64.zip","size":33000000},
                {"name":"AOSP-v1.2.0-macos-arm64.zip","size":34000000},
                {"name":"AOSP-v1.2.0-win10-x64.zip","size":29000000},
                {"name":"AOSP-v1.2.0-win-x64.zip","size":30000000,"digest":"sha256:abc"}
              ]}
            ]
            """));
        foreach (var (rid, suffix, size) in new[]
        {
            ("win-x64", "win-x64.zip", 30000000),
            ("win10-x64", "win10-x64.zip", 29000000),
            ("linux-arm64", "linux-arm64.tar.gz", 31000000),
            ("linux-x64", "linux-x64.tar.gz", 32000000),
            ("osx-x64", "macos-x64.zip", 33000000),
            ("osx-arm64", "macos-arm64.zip", 34000000)
        })
        {
            var client = ReleaseClient.ForAppUpdates(http, rid);
            var checker = new AppUpdateChecker("1.1.0", client.GetLatestAsync);
            await checker.CheckAsync(default);
            string name = $"AOSP-v1.2.0-{suffix}";
            Check(checker.HasUpdate && checker.LatestRelease?.Asset is { } asset &&
                asset.Name == name && asset.Size == size &&
                asset.Url == $"https://github.com/Reguluz/AOSP/releases/download/v1.2.0/{name}",
                $"Select AOSP update for {rid}");
            var release = checker.LatestRelease!;
            Check(release.AppUpdateUrl(true) == release.Asset!.Url && release.AppUpdateUrl(false) == release.Url,
                $"Automatic or manual download for {rid}");
            Check((release with { Asset = null }).AppUpdateUrl(true) == release.Url, "Absent archive opens release page");
        }
        var unsupported = ReleaseClient.ForAppUpdates(http, "linux-arm");
        var fallback = new AppUpdateChecker("1.1.0", unsupported.GetLatestAsync);
        await fallback.CheckAsync(default);
        Check(fallback.HasUpdate && fallback.LatestRelease is
            { Asset: null, Url: "https://github.com/Reguluz/AOSP/releases/tag/v1.2.0" },
            "Keep release page when no compatible package exists");
    }

    private sealed class SingleReply(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
