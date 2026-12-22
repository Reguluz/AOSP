using System.Net;
using Aosp.Core;

namespace Aosp.Tests;

public static class AppUpdateTests
{
    public static async Task RunAsync()
    {
        VersionComparisons();
        await CheckerBehaviorAsync();
        await ReleaseAssetSelectionAsync();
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
                {"name":"AOSP-v1.2.0-macos-x64.zip","size":33000000},
                {"name":"AOSP-v1.2.0-macos-arm64.zip","size":34000000},
                {"name":"AOSP-v1.2.0-win-x64.zip","size":30000000,"digest":"sha256:abc"}
              ]}
            ]
            """));
        foreach (var (rid, suffix, size) in new[]
        {
            ("win-x64", "win-x64.zip", 30000000),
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
