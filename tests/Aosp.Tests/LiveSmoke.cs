using System.Security.Cryptography;
using Aosp.Core;

namespace Aosp.Tests;

// Opt-in: downloads real public release assets twice. No plug-in is loaded or executed.
public static class LiveSmoke
{
    public static async Task RunAsync()
    {
        using var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
            { Timeout = TimeSpan.FromSeconds(40) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AOSP/" + AppVersion.FromAssembly(typeof(AppUpdateChecker).Assembly));
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var releases = new ReleaseClient(http);
        var installer = new PluginInstaller(http);
        var downloads = PluginInstaller.DownloadsDirectory;
        var existing = Directory.GetFiles(downloads, "AOSP-*.part");
        var testName = "AOSP-Live-" + Guid.NewGuid().ToString("N");
        var root = Path.GetFullPath(Path.Combine(downloads, testName));
        if (Path.GetRelativePath(downloads, root) != testName || Path.Exists(root))
            throw new IOException("Expected a fresh directory under Downloads.");

        Directory.CreateDirectory(root);
        try
        {
            var config = Path.Combine(root, "data");
            var store = new LibraryStore(config, root);
            var plugins = Directory.CreateDirectory(Path.Combine(root, "音频插件 VST3")).FullName;
            store.InstallDirectory = plugins;
            var library = new PluginLibrary(store, releases.GetLatestAsync);
            await library.CheckAsync(timeout.Token);
            if (library.Plugins.Count != 2 || library.Plugins.Any(p => p.Error != null || p.Release?.Asset == null || p.LocalVersion != null))
                throw new Exception("Cannot install both default repositories from a fresh directory.");
            Task<string[][]> InstallBoth() => Task.WhenAll(library.Plugins.Select(p =>
                library.InstallAsync(installer, p, p.Release!, plugins, timeout.Token)));
            var installed = await InstallBoth();
            var baseline = new Dictionary<string, (string Path, byte[] Hash)>();
            var unmanagedStore = new LibraryStore(Path.Combine(root, "probe"), root);
            foreach (var (plugin, names) in library.Plugins.Zip(installed))
            {
                var repo = plugin.Repository;
                var release = plugin.Release!;
                var asset = release.Asset!;
                Console.WriteLine($"{repo.Key} {release.Version}  {asset.Name}");
                var unmanaged = unmanagedStore.GetLocalVersion(repo, plugins, asset.Name, asset.Digest, release.Version);
                if (unmanaged == null) throw new Exception("Could not detect unmanaged installation.");
                if (new LibraryStore(config, root).GetLocalVersion(repo, plugins) != release.Version)
                    throw new Exception("Installed version did not survive a configuration reload.");
                Console.WriteLine($"  Installed {names.Length} VST3 plug-ins. Detected before receipt: {unmanaged}");

                // Simulate an outdated local binary in the isolated test directory. Confirm
                // the second installation actually replaces it, even for a nested bundle.
                var binary = Path.Combine(plugins, names.First());
                if (Directory.Exists(binary))
                    binary = Path.Combine(binary, "Contents", "x86_64-win", names.First());
                baseline[repo.Key] = (binary, Hash(binary));
                File.WriteAllText(binary, "fixture");
                store.RecordInstall(repo, "0.0.0-test", plugins, names);
            }
            await library.CheckAsync(timeout.Token);
            if (library.Plugins.Any(p => !p.HasUpdate)) throw new Exception("Failed to detect outdated installations.");
            var updated = await InstallBoth();
            for (int i = 0; i < library.Plugins.Count; i++)
            {
                var plugin = library.Plugins[i];
                var (binary, hash) = baseline[plugin.Repository.Key];
                if (!installed[i].ToHashSet().SetEquals(updated[i]) || !hash.SequenceEqual(Hash(binary)) || plugin.HasUpdate
                    || new LibraryStore(config, root).GetLocalVersion(plugin.Repository, plugins) != plugin.Release!.Version)
                    throw new Exception("Update failed to restore the original release.");
                Console.WriteLine($"  {plugin.Repository.Key} existing installation replaced and verified.");
            }
            if (Directory.EnumerateFileSystemEntries(plugins, ".aosp-*").Any())
                throw new Exception("Leftover transaction directory.");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(root) || Directory.GetFiles(downloads, "AOSP-*.part").Except(existing).Any())
                throw new Exception("Temporary files were not cleaned up.");
        }
        Console.WriteLine("PASS LiveSmoke");
    }

    private static byte[] Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }
}
