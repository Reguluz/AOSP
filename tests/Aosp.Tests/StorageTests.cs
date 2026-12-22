using System.Security.Cryptography;
using Aosp.Core;

namespace Aosp.Tests;

public static class StorageTests
{
    public static Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("AOSP-storage-");
        try
        {
            var data = root.CreateSubdirectory("data").FullName;
            var app = root.CreateSubdirectory("app").FullName;
            var legacy = Path.Combine(data, "subscriptions.json");
            const string stale = """["legacy/plugin"]""";
            File.WriteAllText(legacy, stale);
            var store = new LibraryStore(data, app);
            Check(store.SubscriptionsPath == Path.Combine(app, "subscriptions.json"), "subscriptions beside the executable");
            Subscriptions(store);
            LoginEntries(root.FullName);
            Check(new LibraryStore(data, app).LoadSubscriptions().Count == 0, "existing empty sidecar survives restart");
            Check(File.ReadAllText(legacy) == stale, "legacy subscriptions were modified");
            Versions(root.FullName, data, app);
            foreach (var file in new[] { "settings.json", "installs.json" })
                Check(File.Exists(Path.Combine(data, file)) && !File.Exists(Path.Combine(app, file)), $"{file} belongs in user data");
        }
        finally
        {
            root.Delete(recursive: true);
        }
        return Task.CompletedTask;
    }

    private static void LoginEntries(string root)
    {
        var mac = Path.Combine(root, "Library", "LaunchAgents", "AOSP.plist");
        const string bundle = "/Applications/音频 & Tools/AOSP.app/Contents/MacOS/AOSP";
        LoginStartup.WriteEntry(mac, bundle, mac: true);
        var xml = System.Xml.Linq.XDocument.Load(mac);
        Check(xml.Descendants("array").Single().Elements("string").Select(s => s.Value).SequenceEqual([bundle, "--background"]) &&
            xml.Descendants("true").Count() == 1, "RunAtLoad uses the exact bundle executable and background switch");

        var linux = Path.Combine(root, "autostart", "io.github.reguluz.aosp.desktop");
        LoginStartup.WriteEntry(linux, "/tmp/100% $Music/音频/AOSP", mac: false);
        Check(File.ReadAllLines(linux).Contains("Exec=\"/tmp/100%% \\\\$Music/音频/AOSP\""), "XDG desktop Exec quoting");
        Throws<ArgumentException>(() => LoginStartup.WriteEntry(linux, "/tmp/AOSP\nExec=other", mac: false));
        if (!OperatingSystem.IsLinux()) return;
        var previous = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        try
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", root);
            File.WriteAllText(linux, "[Desktop Entry]\nHidden=true\n");
            Check(!LoginStartup.Enabled, "Honor disabled XDG entry");
            LoginStartup.Enabled = true;
            Check(LoginStartup.Enabled && File.ReadAllText(linux).Contains(Environment.ProcessPath!), "Enable XDG autostart");
            LoginStartup.Enabled = false;
            Check(!LoginStartup.Enabled && !File.Exists(linux), "Remove XDG autostart");
        }
        finally { Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", previous); }
    }

    private static void Subscriptions(LibraryStore store)
    {
        var repos = store.LoadSubscriptions();
        Check(File.Exists(store.SubscriptionsPath), "missing sidecar was not created");
        Check(repos.Count == 14 && repos.Count(r => JSonic.Product(r) != null) == 13 &&
            repos[^1].Key == "hachysu/iriscope", "default repositories");
        Throws<InvalidOperationException>(() => store.Add(Repository.Parse("HACHYSU/IRISCOPE")));

        File.WriteAllText(store.SubscriptionsPath, """["javelinmaxx/Multi-Compressor","hachysu/iriscope"]""");
        Check(store.LoadSubscriptions().SequenceEqual(repos), "migrate unmodified defaults");
        File.WriteAllText(store.SubscriptionsPath, """["someone/custom.git","javelinmaxx/J-SONIC-Processor-Suite","JAVELINMAXX/J-SONIC-ANGTUNER"]""");
        var custom = store.LoadSubscriptions();
        Check(custom.Count == 14 && custom[0].Key == "someone/custom" && custom[^1].Key == "JAVELINMAXX/J-SONIC-ANGTUNER",
            "migrate suite only, preserving existing subscriptions, order and removed Iriscope");
        store.Remove(repos[1]);
        Check(store.LoadSubscriptions().Count == 13 && !store.LoadSubscriptions().Contains(repos[1]), "do not repeat migration");

        File.WriteAllText(store.SubscriptionsPath, """["someone/custom.git"]""");
        store.Add(repos[0]);
        Check(store.LoadSubscriptions().Select(r => r.Key).SequenceEqual(["someone/custom", repos[0].Key]), "respect external edits");
        store.Remove(Repository.Parse("someone/CUSTOM"));
        store.Remove(repos[0]);
        Check(store.LoadSubscriptions().Count == 0, "empty list should not be re-seeded");

        foreach (var invalid in new[] { "[", "null", "[null]", """["invalid"]""", """["a/b","A/B"]""",
            """["javelinmaxx/Multi-Compressor","invalid"]""" })
        {
            File.WriteAllText(store.SubscriptionsPath, invalid);
            Throws<InvalidDataException>(() => store.Add(repos[1]));
            Throws<InvalidDataException>(() => store.Remove(repos[1]));
            Check(File.ReadAllText(store.SubscriptionsPath) == invalid, "invalid JSON was overwritten");
        }
        File.WriteAllText(store.SubscriptionsPath, "[]");
    }

    private static void Versions(string root, string data, string app)
    {
        var store = new LibraryStore(data, app);
        Check(store.InstallDirectory == LibraryStore.DefaultDirectory, "default VST3 directory");
        var directory = Directory.CreateDirectory(Path.Combine(root, "音频 插件")).FullName;
        store.InstallDirectory = directory + Path.DirectorySeparatorChar;
        Throws<ArgumentException>(() => store.InstallDirectory = "relative");
        Throws<ArgumentException>(() => store.InstallDirectory = @"C:\Invalid*");
        Throws<ArgumentException>(() => store.InstallDirectory = store.SubscriptionsPath);
        store = new LibraryStore(data, app);
        Check(store.InstallDirectory == directory, "settings round trip");
        Check(store.AutoDownload, "Default to native automatic package selection");
        store.SavePreferences(store.Preferences(), autoDownload: false);
        store.InstallDirectory = directory;
        Check(!new LibraryStore(data, app).AutoDownload, "Remember manual downloads on restart and path changes");

        var iriscope = Repository.Parse("hachysu/iriscope");
        const string file = "Iriscope.vst3";
        var binary = Path.Combine(directory, file);
        File.WriteAllBytes(binary, [1, 2, 3]);
        var digest = "sha256:" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(binary))).ToLowerInvariant();
        Check(store.GetLocalVersion(iriscope, directory) == "未知", "raw binary without version");
        Check(store.GetLocalVersion(iriscope, directory, file, digest, "v1.1") == "v1.1", "raw binary matched by digest");
        Throws<InvalidDataException>(() => store.RecordInstall(iriscope, "v1.1", directory, [@"..\Iriscope.vst3"]));
        store.RecordInstall(iriscope, "v1.1", directory, [file]);
        store.InstallDirectory = Path.Combine(root, "other");
        Check(store.GetLocalVersion(iriscope, store.InstallDirectory) == null, "no cross-directory receipt");
        Check(store.GetLocalVersion(iriscope, directory) == "v1.1", "original receipt");
        File.WriteAllBytes(binary, [4, 5]);
        Check(store.GetLocalVersion(iriscope, directory, file, digest, "v1.1") == "未知", "manually replaced binary");
        File.Delete(binary);
        Check(store.GetLocalVersion(iriscope, directory) == null, "deleted binary");

        var suite = Repository.Parse("javelinmaxx/Multi-Compressor");
        string[] plugins = ["Kuo Stereo.vst3", "Yinyang Compressor.vst3"];
        foreach (var name in plugins)
        {
            var contents = Path.Combine(directory, name, "Contents");
            var module = Path.Combine(directory, Fixtures.Bundle(name));
            Directory.CreateDirectory(Path.GetDirectoryName(module)!);
            var resources = Directory.CreateDirectory(Path.Combine(contents, "Resources")).FullName;
            File.WriteAllBytes(module, [1]);
            File.WriteAllText(Path.Combine(resources, "moduleinfo.json"), """{"Version":"0.8.1","Classes":[{},],}""");
        }
        Check(store.GetLocalVersion(Repository.Parse("someone/kuo-stereo"), directory) == "0.8.1", "JUCE moduleinfo with trailing commas");
        Check(store.GetLocalVersion(Repository.Parse("javelinmaxx/J-SONIC-KuoStereo"), directory) == "0.8.1",
            "Recognize a previously installed suite member");
        Check(store.GetLocalVersion(suite, directory) == "未知", "partial unmanaged J-Sonic suite");
        store.RecordInstall(suite, "v2", directory, plugins);
        Check(store.GetLocalVersion(suite, directory) == "v2", "managed bundles use the release tag");
        File.Delete(Path.Combine(directory, Fixtures.Bundle(plugins[0])));
        Check(store.GetLocalVersion(suite, directory) == "未知", "partial managed suite");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
}
