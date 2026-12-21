using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Aosp.Core;

namespace Aosp.Tests;

public static class InstallationTests
{
    private sealed class Response(byte[] bytes) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }

    private static byte[] Zip(params (string Name, byte[] Data)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, data) in entries)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(data);
            }
        return stream.ToArray();
    }

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
    }

    private static async Task Reject<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private static async Task FormatsAsync()
    {
        var root = Directory.CreateTempSubdirectory("AOSP-formats-");
        try
        {
            var data = root.FullName;
            var shared = Path.Combine(data, "plugins");
            var store = new LibraryStore(data, data);
            var repo = Repository.Parse("test/Echo");
            File.WriteAllText(store.SubscriptionsPath, """["test/Echo"]""");
            File.WriteAllText(Path.Combine(data, "settings.json"),
                System.Text.Json.JsonSerializer.Serialize(new { installDirectory = shared }));
            Check(store.Target == (PluginFormat.VST3, shared), "Legacy settings");
            Check(PluginFormats.Supported.Contains(PluginFormat.AU) == OperatingSystem.IsMacOS(), "AU availability");
            Check(PluginFormats.Supported.Contains(PluginFormat.AAX) ==
                (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()), "AAX availability");
            foreach (var unavailable in Enum.GetValues<PluginFormat>().Except(PluginFormats.Supported))
                await Reject<PlatformNotSupportedException>(() =>
                {
                    store.SelectFormat(unavailable, shared);
                    return Task.CompletedTask;
                });

            var module = Fixtures.Binary();
            var clap = OperatingSystem.IsMacOS() ? "Echo.clap/Contents/MacOS/Echo" : "Echo.clap";
            var aax = OperatingSystem.IsWindows() ? "Echo.aaxplugin/Contents/x64/Echo.aaxplugin"
                : "Echo.aaxplugin/Contents/MacOS/Echo";
            var archive = Zip((Fixtures.Bundle("Echo.vst3"), module), (clap, module), (aax, module),
                ("Echo.component/Contents/MacOS/EchoAU", module),
                ("Echo.component/Contents/Info.plist", "<plist/>"u8.ToArray()));
            using var http = new HttpClient(new Response(archive));
            var installer = new PluginInstaller(http);
            var library = new PluginLibrary(store, (format, source, _) =>
                Task.FromResult(new PluginRelease($"v-{format}", source.Url, false,
                    new ReleaseAsset("Echo.zip", source.Url, archive.Length, null, format), null)));
            int installed = 0;
            foreach (var format in PluginFormats.Supported)
            {
                store.SelectFormat(format, shared);
                Check(new LibraryStore(data, data).Target == (format, shared), "Persisted target");
                await library.CheckAsync(default, true);
                var plugin = library.Plugins.Single();
                Check(plugin.LocalVersion == null, "Independent format detection");
                var names = await library.InstallAsync(installer, plugin, plugin.Release!, shared, default);
                Check(names.SequenceEqual(["Echo" + format.Extension()]), $"Extract only {format}");
                Check(Directory.GetFileSystemEntries(shared).Length == ++installed, "One package per format");
                if (format == PluginFormat.AU)
                    Check(File.Exists(Path.Combine(shared, "Echo.component/Contents/Info.plist")), "AU metadata");
            }
            foreach (var format in PluginFormats.Supported)
                Check(store.GetLocalVersion(repo, shared, format: format) == $"v-{format}", $"Receipt for {format}");

            var stale = library.Plugins.Single();
            store.SelectFormat(PluginFormat.VST3, shared);
            await Reject<InvalidOperationException>(() =>
                library.InstallAsync(installer, stale, stale.Release!, shared, default));
            var primary = Path.Combine(data, "primary");
            var secondary = Path.Combine(data, "secondary");
            var clapPath = Path.Combine(data, "clap");
            store.SavePreferences([new(PluginFormat.VST3, true, [primary, secondary, primary]),
                new(PluginFormat.CLAP, true, [clapPath])]);
            Check(store.Targets().Length == 3, "Deduplicate paths within each format");
            using var api = new HttpClient(new Response("""
                [{"tag_name":"v3","assets":[{"name":"Echo-VST3-CLAP.zip"}]}]
                """u8.ToArray()));
            var releases = new ReleaseClient(api);
            var batch = new PluginLibrary(store, releases.GetLatestAsync);
            await batch.CheckAsync(default);
            var item = batch.Plugins.Single();
            var downloads = new Response(archive);
            using var client = new HttpClient(downloads);
            var multi = new PluginInstaller(client);
            var result = await batch.InstallAsync(multi, item, item.Release!, primary, default);
            Check(downloads.Requests == 1 && result.Length == 3, "One archive for three targets");
            foreach (var target in store.Targets())
            {
                Check(Directory.GetFileSystemEntries(target.Directory).Single() ==
                    Path.Combine(target.Directory, "Echo" + target.Format.Extension()), "Format-specific routing");
                Check(store.GetLocalVersion(repo, target.Directory, format: target.Format) == "v3", "Batch receipt");
            }
            store.SavePreferences([new(PluginFormat.VST3, true, [primary]), new(PluginFormat.CLAP, false, [clapPath])]);
            await Reject<InvalidOperationException>(() => batch.InstallAsync(multi, item, item.Release!, primary, default));
            Check(downloads.Requests == 1, "Stale preferences must stop the download");

            var blocked = Path.Combine(data, "blocked");
            Directory.CreateDirectory(Path.Combine(blocked, "Echo.vst3"));
            var valid = Path.Combine(data, "valid");
            store.SavePreferences([new(PluginFormat.VST3, true, [blocked, valid]),
                new(PluginFormat.CLAP, false, [clapPath])]);
            using var partialApi = new HttpClient(new Response("""
                [{"tag_name":"v4","assets":[{"name":"Echo-VST3-CLAP.zip"}]}]
                """u8.ToArray()));
            var partial = new PluginLibrary(store, new ReleaseClient(partialApi).GetLatestAsync);
            await partial.CheckAsync(default);
            var retry = partial.Plugins.Single();
            await Reject<IOException>(() => partial.InstallAsync(multi, retry, retry.Release!, blocked, default));
            Check(store.GetLocalVersion(repo, valid) == "v4" && retry.HasUpdate, "Keep successful installs on partial failure");
            Check(store.GetLocalVersion(repo, clapPath, format: PluginFormat.CLAP) == "v3", "Skip unchecked format");
            Check(!Directory.EnumerateFileSystemEntries(Path.Combine(blocked, "Echo.vst3")).Any(),
                "Do not overwrite an unrelated directory");

            using var wrong = new HttpClient(new Response(Zip((Fixtures.Bundle("Echo.vst3"), module))));
            await Reject<InvalidDataException>(() => new PluginInstaller(wrong).InstallAsync(
                new("Wrong.zip", repo.Url, 0, null, PluginFormat.CLAP), shared, null, default));
            if (!OperatingSystem.IsMacOS())
            {
                using var raw = new HttpClient(new Response(module));
                await new PluginInstaller(raw).InstallAsync(
                    new("Direct.clap", repo.Url, module.Length, null, PluginFormat.CLAP), shared, null, default);
                Check(File.Exists(Path.Combine(shared, "Direct.clap")), "Standalone CLAP");
            }
        }
        finally { root.Delete(true); }
    }

    public static async Task RunAsync()
    {
        await FormatsAsync();
        // Use a local native fixture. Neither the fixture nor a downloaded plug-in is ever loaded.
        var pe = Fixtures.Binary();
        var digest = Convert.ToHexString(SHA256.HashData(pe));
        var root = Directory.CreateTempSubdirectory("AOSP-installer-");
        var directory = Path.Combine(root.FullName, "Test VST3");
        var previous = Directory.GetFiles(PluginInstaller.DownloadsDirectory, "AOSP-*.part");
        async Task<string[]> Install(string name, byte[] data, string? hash = null, long? size = null,
            CancellationToken token = default)
        {
            using var client = new HttpClient(new Response(data));
            var asset = new ReleaseAsset(name, "https://example.org/plugin", size ?? data.Length, hash);
            return await new PluginInstaller(client).InstallAsync(asset, directory, null, token);
        }

        try
        {
            var raw = await Install("Test.vst3", pe, "sha256:" + digest.ToLowerInvariant(), 0);
            var target = Path.Combine(directory, "Test.vst3");
            Check(raw.SequenceEqual(["Test.vst3"]) && File.ReadAllBytes(target).SequenceEqual(pe), "Raw install");
            await Reject<InvalidDataException>(() => Install("Test.vst3", pe, "sha256:" + new string('0', 64)));
            await Reject<InvalidDataException>(() => Install("Test.vst3", pe, size: pe.Length + 2));
            await Reject<InvalidDataException>(() => Install("Test.vst3", [1, 2]));
            await Reject<InvalidDataException>(() => Install("../Test.vst3", pe));
            await Reject<OperationCanceledException>(() => Install("Test.vst3", pe, token: new(true)));
            Check(File.ReadAllBytes(target).SequenceEqual(pe), "Validation must precede replacement");

            string binary = "Suite/" + Fixtures.Bundle("Test.vst3");
            const string metadata = "Suite/Test.vst3/Contents/Resources/moduleinfo.json";
            var suite = Zip((binary, pe), (metadata, "{}"u8.ToArray()), ("Suite/Second.vst3", pe),
                ("Suite/example.exe", [1]), ("Suite/Other.vst3/Contents/other/Other", [2]));
            var second = Path.Combine(directory, "Second.vst3");
            File.WriteAllText(target, "original");
            File.WriteAllText(second, "busy");
            using (File.Open(second, FileMode.Open, FileAccess.Read, FileShare.None))
                await Reject<IOException>(() => Install("Suite.zip", suite));
            Check(File.ReadAllText(target) == "original" && File.ReadAllText(second) == "busy", "Suite rollback");
            var names = await Install("Suite.zip", suite);
            Check(names.Length == 2 && names.Contains("Test.vst3") && names.Contains("Second.vst3"), "Suite names");
            Check(File.Exists(Path.Combine(directory, metadata[6..])) && File.Exists(Path.Combine(directory, binary[6..]))
                && Directory.GetFileSystemEntries(directory).Length == 2, "Preserve bundles and ignore non-plug-ins");
            await Install("Suite.zip", suite);
            await Reject<InvalidDataException>(() => Install("Bad.zip", Zip((binary, pe), ("../Outside.vst3", pe))));
            await Reject<InvalidDataException>(() => Install("Bad.zip", Zip(("C:/Outside.vst3", pe))));
            await Reject<InvalidDataException>(() => Install("Bad.zip", Zip(("CON.vst3", pe))));
            await Reject<InvalidDataException>(() => Install("Bad.zip", Zip(("a/One.vst3", pe), ("b/ONE.vst3", pe))));
            Check(!File.Exists(Path.Combine(root.FullName, "Outside.vst3")), "ZIP path traversal");

            if (OperatingSystem.IsWindows())
            {
                // Exercise the helper's argument parsing, digest recheck and install without requesting UAC.
                var id = Guid.NewGuid().ToString("N");
                var file = Path.Combine(PluginInstaller.DownloadsDirectory, $"AOSP-{id}.part");
                File.WriteAllBytes(file, pe);
                try
                {
                    string[] args = ["--install-elevated", file, "Test.vst3", directory, "invalid"];
                    Check(PluginInstaller.RunElevated(args) != 0 && Directory.Exists(target), "Helper digest mismatch");
                    args[4] = digest;
                    using var stop = new EventWaitHandle(true, EventResetMode.ManualReset, @"Local\AOSP.Cancel.AOSP-" + id);
                    Check(PluginInstaller.RunElevated([.. args, "--cancellable"]) == 5 && Directory.Exists(target),
                        "Elevated cancellation must preserve the original bundle");
                    stop.Reset();
                    Check(PluginInstaller.RunElevated([.. args, "--cancellable"]) == 0 && File.Exists(target),
                        "Elevated helper with cooperative cancellation");
                    Check(PluginInstaller.RunElevated(args) == 0 && File.Exists(target), "Helper install");
                }
                finally { File.Delete(file); }
            }
            Check(!Directory.GetFileSystemEntries(directory, ".aosp-*").Any(), "Clean up staged output");
            Check(!Directory.GetFiles(PluginInstaller.DownloadsDirectory, "AOSP-*.part").Except(previous).Any(),
                "Clean up downloads after success, failure and cancellation");
        }
        finally { root.Delete(recursive: true); }
    }
}
