using Aosp.Core;

namespace Aosp.Tests;

public static class LibraryTests
{
    public static async Task RunAsync()
    {
        if (PluginLibrary.Interval(true) != TimeSpan.FromMinutes(1) ||
            PluginLibrary.Interval(false) != TimeSpan.FromHours(1)) throw new Exception("Polling interval");
        var root = Directory.CreateTempSubdirectory("aosp-check-").FullName;
        try
        {
            var store = new LibraryStore(root, root) { InstallDirectory = root };
            File.WriteAllText(store.SubscriptionsPath, """["other/plugin","hachysu/iriscope"]""");
            var subs = store.LoadSubscriptions();
            var iris = subs.Single(r => r.Name.Equals("iriscope", StringComparison.OrdinalIgnoreCase));
            await File.WriteAllTextAsync(Path.Combine(root, "Iriscope.vst3"), "fixture");
            store.RecordInstall(iris, "1.0", root, ["Iriscope.vst3"]);
            var first = new TaskCompletionSource();
            var calls = new List<string>();
            var latest = "v1.1";
            bool offline = false;
            var library = new PluginLibrary(store, async (repo, ct) =>
            {
                calls.Add(repo.Key);
                await first.Task.WaitAsync(ct);
                if (repo != iris || offline) throw new HttpRequestException("Unavailable");
                return new PluginRelease(latest, repo.Url, false, new("Iriscope.vst3", repo.Url, 7, null), null);
            });
            var initial = library.CheckAsync(default);
            await library.CheckAsync(default);
            if (calls.Count != 1) throw new Exception("Parallel check");
            first.SetResult();
            await initial;
            if (!calls.SequenceEqual(subs.Select(r => r.Key)) || library.Plugins[0].Error == null ||
                !library.Plugins[1].HasUpdate || library.LastCheck == null)
                throw new Exception("Check order, failure isolation, version comparison");
            var plugin = library.Plugins[1];
            var release = plugin.Release!;
            using var http = new HttpClient();
            async Task MustNotInstall()
            {
                try { await library.InstallAsync(new PluginInstaller(http), plugin, release, root, default); }
                catch (InvalidOperationException) { return; }
                throw new Exception("A stale confirmation must be rejected");
            }
            offline = true;
            await library.CheckAsync(default);
            if (plugin.Error == null || plugin.HasUpdate) throw new Exception("Stale update after failed check");
            await MustNotInstall();
            offline = false;
            await library.CheckAsync(default);
            store.SavePreferences(store.Preferences(), autoDownload: false);
            await MustNotInstall();
            await library.CheckAsync(default);
            var tile = new PluginTileState(plugin, library);
            if (tile.Supported || tile.Action != Labels.ViewRelease || !tile.CanAct)
                throw new Exception("Manual download mode should open the release page");
            store.SavePreferences(store.Preferences(), autoDownload: true);
            await library.CheckAsync(default);
            if (!tile.Supported || tile.Action != Labels.Update) throw new Exception("Restore native download");
            store.InstallDirectory = Path.Combine(root, "different");
            await MustNotInstall();
            store.InstallDirectory = root;
            latest = "v1.0";
            store.Remove(subs[0]);
            await library.CheckAsync(default);
            if (library.Plugins.Single().HasUpdate) throw new Exception("v prefix");
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int roundCount = 0;
            var slow = new PluginLibrary(store, async (_, ct) =>
            {
                if (++roundCount == 1)
                {
                    started.SetResult();
                    await Task.Delay(Timeout.Infinite, ct);
                }
                return release;
            });
            var running = slow.CheckAsync(default);
            await started.Task;
            store.InstallDirectory = Path.Combine(root, "changed");
            await slow.CheckAsync(default, force: true);
            await running.WaitAsync(TimeSpan.FromSeconds(5));
            if (roundCount != 2 || slow.Directory != store.InstallDirectory || slow.Plugins[0].LocalVersion != null)
                throw new Exception("Forced refresh did not cancel and reload configuration");
            await File.WriteAllTextAsync(store.SubscriptionsPath, "[");
            await library.CheckAsync(default);
            if (library.ConfigurationError == null || library.Plugins.Count != 1 || library.Checking)
                throw new Exception("Config recovery");
        }
        finally { Directory.Delete(root, true); }
    }
}
