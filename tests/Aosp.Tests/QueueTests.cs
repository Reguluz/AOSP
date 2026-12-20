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
        var binary = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "version.dll"));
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

            var transfers = new Transfers(binary);
            using var http = new HttpClient(transfers);
            var installer = new PluginInstaller(http);
            Task<string[]> Start(string key) =>
                library.InstallAsync(installer, plugins[key], plugins[key].Release!, root, default);

            var first = Start("alpha");
            await transfers.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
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
