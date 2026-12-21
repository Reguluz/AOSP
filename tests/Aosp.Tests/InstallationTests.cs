using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Aosp.Core;

namespace Aosp.Tests;

public static class InstallationTests
{
    private sealed class Response(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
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

    public static async Task RunAsync()
    {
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
