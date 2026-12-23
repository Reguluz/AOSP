using System.Net;
using System.Security.Cryptography;
using Aosp.Core;

namespace Aosp.Tests;

public static class QueueTests
{
    // Hold the first transfer during cancellation to verify that the next transfer
    // cannot begin until the preceding installer has finished its cleanup.
    private sealed class Transfers(byte[] binary) : HttpMessageHandler
    {
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Cleanup = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource FinishCleanup = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly List<string> Requests = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string name = request.RequestUri!.Segments.Last();
            Requests.Add(name);
            if (name == "alpha")
            {
                Started.SetResult();
                try { await Task.Delay(Timeout.Infinite, token); }
                finally
                {
                    Cleanup.SetResult();
                    await FinishCleanup.Task.WaitAsync(TimeSpan.FromSeconds(10));
                }
            }
            if (name == "fail") return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (name == "timeout") throw new OperationCanceledException("timeout", new TimeoutException());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(binary) };
        }
    }

    public static async Task RunAsync()
    {
        var folder = Directory.CreateTempSubdirectory("AOSP-queue-");
        var root = folder.FullName;
        var store = new LibraryStore(root, root) { InstallDirectory = root };
        var binary = Fixtures.Binary();
        string digest = "sha256:" + Convert.ToHexString(SHA256.HashData(binary));
        bool refreshed = false;
        var library = new PluginLibrary(store, (repo, _) =>
        {
            long size = repo.Name == "bravo" && !refreshed ? 0 : binary.Length;
            var asset = new ReleaseAsset(repo.Name + ".vst3", repo.Url, size, digest);
            string version = repo.Name == "stale" && refreshed ? "v3" : "v2";
            return Task.FromResult(new PluginRelease(version, repo.Url, false, asset, null));
        });
        try
        {
            File.WriteAllText(store.SubscriptionsPath, """
                ["test/alpha", "test/bravo", "test/fail", "test/stale", "test/gone", "test/timeout", "test/delta"]
                """);
            var old = Path.Combine(root, "alpha.vst3");
            File.WriteAllText(old, "existing");
            store.RecordInstall(Repository.Parse("test/alpha"), "v1", root, ["alpha.vst3"]);
            await library.CheckAsync(default);
            var plugins = library.Plugins.ToDictionary(item => item.Repository.Name);
            var alpha = plugins["alpha"];
            var bravo = plugins["bravo"];
            Check(alpha.HasUpdate, "Expected an update on the first plug-in");
            var approvedRemoval = await library.PrepareUninstallAsync(alpha, default);

            var transfers = new Transfers(binary);
            using var http = new HttpClient(transfers);
            var installer = new PluginInstaller(http);
            Task<string[]> Start(string key) =>
                library.InstallAsync(installer, plugins[key], plugins[key].Release!, root, default);

            var first = Start("alpha");
            await transfers.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Reject<InvalidOperationException>(library.PrepareUninstallAsync(alpha, default));
            await Reject<InvalidOperationException>(library.UninstallAsync(new PluginUninstaller(), alpha, approvedRemoval, default));
            Check(File.Exists(old), "Uninstall overlapped an active installation");
            var waiting = Start("bravo");
            var failure = Start("fail");
            Check(library.Installing == alpha && library.QueuePosition(bravo) == 1 &&
                library.QueuePosition(plugins["fail"]) == 2, "Wrong FIFO positions");
            await Reject<InvalidOperationException>(Start("alpha"));
            await Reject<InvalidOperationException>(Start("bravo"));
            Check(library.Cancel(bravo) && !library.Cancel(bravo), "Cancel the waiting download exactly once");
            await Reject<OperationCanceledException>(waiting);
            Check(waiting.IsCanceled && library.QueuePosition(plugins["fail"]) == 1, "Queue did not compact");
            var stale = Start("stale");
            var gone = Start("gone");
            var timeout = Start("timeout");
            var retry = Start("bravo");
            var last = Start("delta");
            refreshed = true;
            await library.CheckAsync(default);
            store.Remove(plugins["gone"].Repository);
            Check(library.Cancel(alpha), "Cancel the current update");
            await transfers.Cleanup.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Check(library.CancellationRequested && library.HasPendingInstalls &&
                transfers.Requests.SequenceEqual(["alpha"]), "Started another download during cleanup");
            transfers.FinishCleanup.SetResult();
            await Reject<OperationCanceledException>(first);
            await Reject<HttpRequestException>(failure);
            await Reject<InvalidOperationException>(stale);
            await Reject<InvalidOperationException>(gone);
            await Reject<TimeoutException>(timeout);
            await Task.WhenAll(retry, last).WaitAsync(TimeSpan.FromSeconds(10));
            Check(transfers.Requests.SequenceEqual(["alpha", "fail", "timeout", "bravo", "delta"]), "Wrong transfer order");
            Check(first.IsCanceled && File.ReadAllText(old) == "existing" && alpha.HasUpdate, "Canceled update changed existing files");
            Check(bravo.LocalVersion == "v2" && store.GetLocalVersion(plugins["delta"].Repository, root) == "v2",
                "Successful queued jobs were not recorded");
            Check(!library.HasPendingInstalls && library.Installing == null && library.Percent == 0, "Queue did not drain");

            using var shutdown = new CancellationTokenSource();
            var pending = new Transfers(binary);
            using var stoppingHttp = new HttpClient(pending);
            var stopping = new PluginInstaller(stoppingHttp);
            var active = library.InstallAsync(stopping, alpha, alpha.Release!, root, shutdown.Token);
            await pending.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var other = plugins["fail"];
            var next = library.InstallAsync(stopping, other, other.Release!, root, shutdown.Token);
            shutdown.Cancel();
            await Reject<OperationCanceledException>(next);
            Check(library.HasPendingInstalls && library.QueuePosition(other) == 0, "Shutdown must wait for cleanup");
            pending.FinishCleanup.SetResult();
            await Reject<OperationCanceledException>(active);
            Check(!library.HasPendingInstalls && pending.Requests.Count == 1, "Shutdown started queued work");
        }
        finally { folder.Delete(true); }
        await UninstallOperationsAsync();
    }

    private static async Task UninstallOperationsAsync()
    {
        var folder = Directory.CreateTempSubdirectory("AOSP-uninstall-library-");
        try
        {
            var root = folder.FullName;
            var store = new LibraryStore(root, root) { InstallDirectory = root };
            File.WriteAllText(store.SubscriptionsPath, """["test/alpha", "test/bravo"]""");
            var repositories = store.LoadSubscriptions();
            var binary = Fixtures.Binary();
            foreach (var repo in repositories)
            {
                File.WriteAllBytes(Path.Combine(root, repo.Name + ".vst3"), binary);
                store.RecordInstall(repo, "v1", root, [repo.Name + ".vst3"]);
            }
            bool offline = true;
            TaskCompletionSource? lookupGate = null;
            var lookupStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var library = new PluginLibrary(store, async (repo, token) =>
            {
                if (lookupGate != null)
                {
                    lookupStarted.TrySetResult();
                    await lookupGate.Task.WaitAsync(token);
                }
                if (offline) throw new HttpRequestException("Offline fixture");
                return new PluginRelease("v2", repo.Url, false,
                    new(repo.Name + ".vst3", repo.Url, binary.Length, null), null);
            });
            store.SavePreferences(store.Preferences(), autoDownload: false);
            await library.CheckAsync(default);
            var alpha = library.Plugins[0];
            var bravo = library.Plugins[1];
            var tile = new PluginTileState(alpha, library);
            var uninstaller = new PluginUninstaller();
            var approved = await library.PrepareUninstallAsync(alpha, default);
            Check(alpha.Release == null && alpha.Error != null && tile.CanUninstall,
                "Offline manual mode must allow uninstall without a release");

            using (var canceled = new CancellationTokenSource())
            {
                canceled.Cancel();
                await Reject<OperationCanceledException>(library.UninstallAsync(uninstaller, alpha, approved, canceled.Token));
            }
            Check(File.Exists(Path.Combine(root, "alpha.vst3")) && !library.HasPendingInstalls,
                "Canceled uninstall changed files or reserved the operation slot");

            store.InstallDirectory = Path.Combine(root, "changed");
            await Reject<InvalidOperationException>(library.UninstallAsync(uninstaller, alpha, approved, default));
            Check(File.Exists(Path.Combine(root, "alpha.vst3")), "Stale target consent deleted a plugin");
            store.InstallDirectory = root;

            // A changed receipt must not silently expand the user's confirmation.
            File.WriteAllBytes(Path.Combine(root, "extra.vst3"), binary);
            store.RecordInstall(alpha.Repository, "v1", root, ["alpha.vst3", "extra.vst3"]);
            await Reject<InvalidOperationException>(library.UninstallAsync(uninstaller, alpha, approved, default));
            Check(File.Exists(Path.Combine(root, "alpha.vst3")) && File.Exists(Path.Combine(root, "extra.vst3")),
                "Uninstall ignored a changed list of approved files");

            offline = false;
            store.SavePreferences(store.Preferences(), autoDownload: true);
            await library.CheckAsync(default);
            approved = await library.PrepareUninstallAsync(alpha, default);
            using (var held = File.Open(Path.Combine(root, "alpha.vst3"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                await Reject<IOException>(library.UninstallAsync(uninstaller, alpha, approved, default));
                Check(alpha.LocalVersion == "v1" && !library.HasPendingInstalls && tile.CanUninstall,
                    "Failed uninstall lost the installed state or left the operation slot busy");
            }

            using var transfers = new Transfers(binary);
            using var http = new HttpClient(transfers);
            var installer = new PluginInstaller(http);
            Task<string[]>? blockedInstall = null;
            bool sawUninstallState = false;
            library.Changed += () =>
            {
                if (!library.IsUninstalling || sawUninstallState) return;
                sawUninstallState = true;
                Check(tile.Busy && tile.Uninstalling && tile.State == Labels.UninstallState && !tile.CanUninstall,
                    "Uninstall did not publish its busy state");
                Check(!new PluginTileState(bravo, library).CanAct, "Install action remained enabled during uninstall");
                blockedInstall = library.InstallAsync(installer, bravo, bravo.Release!, root, default);
            };

            lookupGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var checking = library.CheckAsync(default);
            await lookupStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await library.UninstallAsync(uninstaller, alpha, approved, default);
            Check(sawUninstallState && blockedInstall != null, "Uninstall never reserved the shared operation slot");
            await Reject<InvalidOperationException>(blockedInstall!);
            Check(transfers.Requests.Count == 0, "An installation started during uninstall");
            lookupGate.SetResult();
            await checking;
            Check(alpha.LocalVersion == null && !tile.CanUninstall && !library.HasPendingInstalls && !library.IsUninstalling,
                "A background check restored stale installed state after uninstall");
            Check(!File.Exists(Path.Combine(root, "alpha.vst3")) && !File.Exists(Path.Combine(root, "extra.vst3")) &&
                File.Exists(Path.Combine(root, "bravo.vst3")) && store.LoadSubscriptions().Count == 2,
                "Uninstall deleted a neighbor/subscription or left selected files behind");

            // A fresh offline library has no cached release information at all.
            var localOnly = new PluginLibrary(store, (_, _) => Task.FromException<PluginRelease>(new HttpRequestException("Offline")));
            await localOnly.CheckAsync(default);
            var installed = localOnly.Plugins.Single(p => p.Repository.Name == "bravo");
            store.SavePreferences(store.Preferences(), autoDownload: false);
            await localOnly.CheckAsync(default);
            var localPlan = await localOnly.PrepareUninstallAsync(installed, default);
            await localOnly.UninstallAsync(uninstaller, installed, localPlan, default);
            Check(installed.Release == null && installed.LocalVersion == null && !File.Exists(Path.Combine(root, "bravo.vst3")) &&
                store.LoadSubscriptions().Count == 2, "Offline uninstall depended on remote release metadata");

            var historical = Directory.CreateDirectory(Path.Combine(root, "historical")).FullName;
            foreach (var directory in new[] { root, historical })
            {
                File.WriteAllBytes(Path.Combine(directory, "alpha.vst3"), binary);
                store.RecordInstall(alpha.Repository, "v1", directory, ["alpha.vst3"]);
            }
            await library.CheckAsync(default);
            var bothLocations = await library.PrepareUninstallAsync(alpha, default);
            Check(bothLocations.Length == 2, "Historical installation missing from confirmation");
            using (var held = File.Open(Path.Combine(historical, "alpha.vst3"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                await Reject<IOException>(library.UninstallAsync(uninstaller, alpha, bothLocations, default));
            await library.CheckAsync(default);
            Check(!File.Exists(Path.Combine(root, "alpha.vst3")) && File.Exists(Path.Combine(historical, "alpha.vst3")) &&
                alpha.LocalVersion == null && alpha.HasInstalledFiles && tile.CanUninstall && tile.Local == Labels.OtherLocation,
                "A failed historical destination disappeared from installed state after refresh");
            var retry = await library.PrepareUninstallAsync(alpha, default);
            Check(retry.Length == 1, "Retry should only confirm remaining files");
            await library.UninstallAsync(uninstaller, alpha, retry, default);
            await library.CheckAsync(default);
            Check(!alpha.HasInstalledFiles && !tile.CanUninstall && store.LoadSubscriptions().Count == 2,
                "Historical uninstall retry did not clear installed state while retaining subscriptions");
        }
        finally { folder.Delete(true); }
    }

    private static async Task Reject<T>(Task job) where T : Exception
    {
        try { await job.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (T) when (job.IsCompleted) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
