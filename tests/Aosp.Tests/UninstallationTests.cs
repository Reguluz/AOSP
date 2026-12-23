using System.Security.Cryptography;
using System.Text.Json;
using Aosp.Core;

namespace Aosp.Tests;

public static class UninstallationTests
{
    private static readonly Repository Echo = Repository.Parse("test/Echo");

    public static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("AOSP-uninstall-");
        try
        {
            await RemoveFilesAndReceipts(root.CreateSubdirectory("receipts").FullName);
            await DiscoverHistoricalAndUnmanaged(root.CreateSubdirectory("discovery").FullName);
            await FailuresAndCancellation(root.CreateSubdirectory("failures").FullName);
            await StableDirectoryIdentity(root.CreateSubdirectory("identity").FullName);
            await UnsafeTargets(root.CreateSubdirectory("unsafe").FullName);
            await Permissions(root.CreateSubdirectory("permissions").FullName);
            ElevatedArguments(root.CreateSubdirectory("elevated").FullName);
        }
        finally { root.Delete(recursive: true); }
    }

    private static string Bundle(string directory, string name)
    {
        var path = Path.Combine(directory, Fixtures.Bundle(name));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1, 2, 3]);
        File.WriteAllText(Path.Combine(directory, name, "Contents", "Info.plist"), "metadata");
        return Path.Combine(directory, name);
    }

    private static LibraryStore Store(string root, string directory)
    {
        var store = new LibraryStore(Path.Combine(root, "data"), Directory.CreateDirectory(Path.Combine(root, "app")).FullName)
        { InstallDirectory = directory };
        File.WriteAllText(store.SubscriptionsPath, "[\"test/Echo\",\"test/Neighbor\"]");
        return store;
    }

    private static async Task RemoveFilesAndReceipts(string root)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, "plugins")).FullName;
        var store = Store(root, directory);
        var echo = Bundle(directory, "Echo.vst3");
        var another = Path.Combine(directory, "Another.vst3");
        File.WriteAllText(another, "standalone");
        var neighbor = Path.Combine(directory, "Neighbor.vst3");
        File.WriteAllText(neighbor, "neighbor");
        File.WriteAllText(Path.Combine(directory, "presets.txt"), "presets");
        store.RecordInstall(Echo, "v2", directory, ["Echo.vst3", "Another.vst3"]);
        store.RecordInstall(Repository.Parse("test/Neighbor"), "v1", directory, ["Neighbor.vst3"]);
        var subscriptions = File.ReadAllText(store.SubscriptionsPath);
        var target = store.GetUninstallTargets(Echo, store.Targets()).Single();
        Check(target.PluginNames.ToHashSet().SetEquals(["Echo.vst3", "Another.vst3"]), "Receipt filenames were not preserved");
        var uninstaller = new PluginUninstaller();
        await uninstaller.UninstallAsync([target with { PluginNames = ["Another.vst3"] }], default,
            removed => store.ForgetInstall(Echo, removed));
        Check(!File.Exists(another) && Directory.Exists(echo), "Partial receipt removal deleted its sibling");
        Check(store.GetLocalVersion(Echo, directory) == "v2", "Remaining receipt entry lost its version");
        await uninstaller.UninstallAsync(store.GetUninstallTargets(Echo, store.Targets()), default,
            removed => store.ForgetInstall(Echo, removed));
        Check(!Directory.Exists(echo) && File.ReadAllText(neighbor) == "neighbor", "Bundle removal affected another plugin");
        Check(File.ReadAllText(Path.Combine(directory, "presets.txt")) == "presets", "Removed non-plugin data");
        Check(Directory.Exists(directory) && !Directory.EnumerateDirectories(directory, ".aosp-uninstall-*").Any(), "Transaction folder remained");
        Check(store.GetLocalVersion(Echo, directory) == null && store.GetUninstallTargets(Echo, store.Targets()).Length == 0,
            "Uninstalled plugin still appears installed");
        Check(store.GetLocalVersion(Repository.Parse("test/Neighbor"), directory) == "v1", "Neighbor receipt was removed");
        Check(File.ReadAllText(store.SubscriptionsPath) == subscriptions, "Uninstall changed subscriptions");
        Bundle(directory, "Echo.vst3");
        store.RecordInstall(Echo, "v3", directory, ["Echo.vst3"]);
        Check(store.GetLocalVersion(Echo, directory) == "v3", "Could not install again after uninstall");
    }

    private static async Task DiscoverHistoricalAndUnmanaged(string root)
    {
        var current = Directory.CreateDirectory(Path.Combine(root, "current")).FullName;
        var historical = Directory.CreateDirectory(Path.Combine(root, "old")).FullName;
        var store = Store(root, current);
        Bundle(historical, "Old Name.vst3");
        store.RecordInstall(Echo, "v1", historical, ["Old Name.vst3"]);
        var format = OperatingSystem.IsMacOS() ? PluginFormat.AU : PluginFormat.CLAP;
        var alternate = "Echo" + format.Extension();
        if (format.AllowsFile()) File.WriteAllText(Path.Combine(historical, alternate), "plugin");
        else Bundle(historical, alternate);
        store.RecordInstall(Echo, "v2", historical, [alternate], format);
        File.WriteAllText(Path.Combine(current, "Echo.vst3"), "manually installed");
        store.SavePreferences(store.Preferences(), autoDownload: false);
        var targets = store.GetUninstallTargets(Echo, [.. store.Targets(), .. store.Targets()]);
        Check(targets.Length == 3, "Missing old folders, disabled formats, or duplicate targets");
        await new PluginUninstaller().UninstallAsync(targets, default, target => store.ForgetInstall(Echo, target));
        Check(!Directory.EnumerateFileSystemEntries(current).Any() && !Directory.EnumerateFileSystemEntries(historical).Any(),
            "Historical or manually installed files remained");
        Check(store.GetUninstallTargets(Echo, store.Targets()).Length == 0, "Removed receipts remained discoverable");

        var sonic = Repository.Parse("javelinmaxx/J-SONIC-KuoStereo");
        Bundle(current, "Kuo Stereo.vst3");
        Bundle(current, "Yinyang Compressor.vst3");
        var member = store.GetUninstallTargets(sonic, store.Targets());
        Check(member.Single().PluginNames.SequenceEqual(["Kuo Stereo.vst3"]), "Suite member discovery included its neighbors");
        await new PluginUninstaller().UninstallAsync(member, default);
        Check(Directory.Exists(Path.Combine(current, "Yinyang Compressor.vst3")), "Uninstalled another suite member");

        if (!OperatingSystem.IsWindows())
        {
            var alias = Path.Combine(root, "alias");
            Directory.CreateSymbolicLink(alias, current);
            File.WriteAllText(Path.Combine(current, "Echo.vst3"), "alias installation");
            store.RecordInstall(Echo, "v4", alias, ["Echo.vst3"]);
            var captured = store.GetUninstallTargets(Echo, [new(PluginFormat.VST3, alias)]).Single();
            Check(captured.Directory == PluginUninstaller.CanonicalDirectory(current) && captured.DirectoryIdentity != null,
                "Confirmation did not capture the real directory");
            await new PluginUninstaller().UninstallAsync([captured], default, target => store.ForgetInstall(Echo, target));
            Check(!File.ReadAllText(Path.Combine(root, "data", "installs.json")).Contains("alias"), "Alias receipt was not cleaned up");
            Directory.Delete(alias);
        }
    }

    private static async Task FailuresAndCancellation(string root)
    {
        var first = Directory.CreateDirectory(Path.Combine(root, "first")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(root, "second")).FullName;
        File.WriteAllText(Path.Combine(first, "Echo.vst3"), "first");
        File.WriteAllText(Path.Combine(first, "Extra.vst3"), "extra");
        File.WriteAllText(Path.Combine(second, "Echo.vst3"), "second");
        var targets = new[] { new UninstallTarget(PluginFormat.VST3, first, ["Echo.vst3", "Extra.vst3"]),
            new UninstallTarget(PluginFormat.VST3, second, ["Echo.vst3"]) };
        var uninstaller = new PluginUninstaller();
        await Reject<OperationCanceledException>(() => uninstaller.UninstallAsync(targets, new CancellationToken(true)));
        Check(File.Exists(Path.Combine(first, "Echo.vst3")), "Pre-canceled removal changed files");
        await Reject<IOException>(() => uninstaller.UninstallAsync([targets[0]], default,
            _ => throw new IOException("receipt write failed")));
        Check(File.ReadAllText(Path.Combine(first, "Echo.vst3")) == "first" &&
            File.ReadAllText(Path.Combine(first, "Extra.vst3")) == "extra", "Receipt failure did not restore all files");
        await Reject<IOException>(() => uninstaller.UninstallAsync([targets[0]], default,
            _ => throw new UnauthorizedAccessException("receipt is read-only")));
        Check(File.Exists(Path.Combine(first, "Echo.vst3")), "Receipt permissions triggered deletion instead of rollback");
        await Reject<OperationCanceledException>(() => uninstaller.UninstallAsync([targets[0]], default,
            _ => throw new OperationCanceledException()));
        Check(File.Exists(Path.Combine(first, "Extra.vst3")), "Canceled transaction was not restored");
        using var cancellation = new CancellationTokenSource();
        int committed = 0;
        await Reject<OperationCanceledException>(() => uninstaller.UninstallAsync(targets, cancellation.Token, _ =>
        {
            committed++;
            cancellation.Cancel();
        }));
        Check(committed == 1 && !File.Exists(Path.Combine(first, "Echo.vst3")) &&
            File.Exists(Path.Combine(second, "Echo.vst3")), "Cancellation crossed the commit boundary");

        File.WriteAllText(Path.Combine(first, "Echo.vst3"), "first");
        int completed = 0;
        await Reject<IOException>(() => uninstaller.UninstallAsync(
            [new(PluginFormat.VST3, first, ["Missing.vst3"]), targets[1]], default, _ => completed++));
        Check(completed == 1 && !File.Exists(Path.Combine(second, "Echo.vst3")), "One failed destination stopped all removals");
        Check(!Directory.EnumerateDirectories(root, ".aosp-uninstall-*", SearchOption.AllDirectories).Any(), "Failed removal leaked a transaction");
    }

    private static async Task UnsafeTargets(string root)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, "plugins")).FullName;
        var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
        var external = Path.Combine(outside, "keep.txt");
        File.WriteAllText(external, "keep");
        File.WriteAllText(Path.Combine(directory, "Echo.vst3"), "plugin");
        var uninstaller = new PluginUninstaller();
        foreach (var name in new[] { "../Echo.vst3", @"..\Echo.vst3", external, "CON.vst3", "Echo.clap", "Echo.vst3 " })
            await Reject<InvalidDataException>(() => uninstaller.UninstallAsync([new(PluginFormat.VST3, directory, [name])], default));
        await Reject<InvalidDataException>(() => uninstaller.UninstallAsync([new(PluginFormat.VST3, "relative", ["Echo.vst3"])], default));
        await Reject<InvalidDataException>(() => uninstaller.UninstallAsync([new(PluginFormat.VST3, directory, ["Echo.vst3", "Echo.vst3"])], default));
        await Reject<InvalidOperationException>(() => uninstaller.UninstallAsync([], default));
        Check(File.ReadAllText(external) == "keep" && File.Exists(Path.Combine(directory, "Echo.vst3")), "Invalid target changed files");

        var captured = PluginUninstaller.Capture(new(PluginFormat.VST3, directory, ["Echo.vst3"]));
        await Reject<IOException>(() => uninstaller.UninstallAsync([captured with { DirectoryIdentity = "changed" }], default));
        Check(File.Exists(Path.Combine(directory, "Echo.vst3")), "Directory identity mismatch was ignored");
        if (OperatingSystem.IsWindows()) return;

        var linked = Path.Combine(directory, "Linked.vst3");
        Directory.CreateSymbolicLink(linked, outside);
        await Reject<IOException>(() => uninstaller.UninstallAsync([new(PluginFormat.VST3, directory, ["Linked.vst3"])], default));
        Directory.Delete(linked);
        var bundle = Bundle(directory, "Bundle.vst3");
        var nested = Path.Combine(bundle, "Contents", "external");
        File.CreateSymbolicLink(nested, external);
        await Reject<IOException>(() => uninstaller.UninstallAsync([new(PluginFormat.VST3, directory, ["Bundle.vst3"])], default));
        Check(Directory.Exists(bundle) && File.ReadAllText(external) == "keep", "A bundle link was followed");
        File.Delete(nested);

        var renamed = directory + "-old";
        Directory.Move(directory, renamed);
        Directory.CreateSymbolicLink(directory, outside);
        await Reject<IOException>(() => uninstaller.UninstallAsync([captured], default));
        Check(File.ReadAllText(external) == "keep" && File.Exists(Path.Combine(renamed, "Echo.vst3")), "Redirected directory was followed");
        Directory.Delete(directory);
        Directory.Move(renamed, directory);

        // Cleanup failures must retain a recoverable backup and never follow a new link.
        var saved = "";
        await Reject<IOException>(() => uninstaller.UninstallAsync([new(PluginFormat.VST3, directory, ["Echo.vst3"])], default, target =>
        {
            saved = Directory.EnumerateDirectories(target.Directory, ".aosp-uninstall-*").Single();
            File.CreateSymbolicLink(Path.Combine(saved, "external"), external);
        }));
        Check(Directory.Exists(saved) && File.Exists(Path.Combine(saved, "Echo.vst3")) && File.ReadAllText(external) == "keep",
            "Cleanup failure discarded a backup or followed a link");
        File.Delete(Path.Combine(saved, "external"));
    }

    private static async Task StableDirectoryIdentity(string root)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, "plugins")).FullName;
        var plugin = Path.Combine(directory, "Echo.vst3");
        File.WriteAllText(plugin, "original");
        var captured = PluginUninstaller.Capture(new(PluginFormat.VST3, directory, ["Echo.vst3"]));

        var unrelatedFile = Path.Combine(directory, "unrelated.txt");
        var unrelatedFolder = Path.Combine(directory, "unrelated-folder");
        File.WriteAllText(unrelatedFile, "temporary");
        Directory.CreateDirectory(unrelatedFolder);
        File.Delete(unrelatedFile);
        Directory.Delete(unrelatedFolder);
        // Metadata time changes are not identity changes, including filesystems where
        // .NET has to approximate CreationTimeUtc using a modification/change time.
        Directory.SetLastWriteTimeUtc(directory, DateTime.UtcNow.AddDays(-1));
        var refreshed = PluginUninstaller.Capture(new(PluginFormat.VST3, directory, ["Echo.vst3"]));
        Check(captured.DirectoryIdentity == refreshed.DirectoryIdentity,
            "Unrelated directory contents or timestamps changed its identity");
        await new PluginUninstaller().UninstallAsync([captured], default);
        Check(!File.Exists(plugin) && Directory.Exists(directory),
            "An unchanged directory was rejected after unrelated file activity");

        File.WriteAllText(plugin, "original");
        captured = PluginUninstaller.Capture(new(PluginFormat.VST3, directory, ["Echo.vst3"]));
        var replacement = Directory.CreateDirectory(Path.Combine(root, "replacement")).FullName;
        File.WriteAllText(Path.Combine(replacement, "Echo.vst3"), "replacement");
        // Make the birth times unambiguously different on timestamp-based platforms.
        if (!OperatingSystem.IsLinux())
            Directory.SetCreationTimeUtc(replacement, Directory.GetCreationTimeUtc(directory).AddMinutes(-1));
        var previous = directory + "-previous";
        Directory.Move(directory, previous);
        Directory.Move(replacement, directory);
        await Reject<IOException>(() => new PluginUninstaller().UninstallAsync([captured], default));
        Check(File.ReadAllText(plugin) == "replacement" &&
            File.ReadAllText(Path.Combine(previous, "Echo.vst3")) == "original",
            "A replacement directory was accepted or changed either set of files");
        await Reject<IOException>(() => new PluginUninstaller().UninstallAsync(
            [captured with { DirectoryIdentity = "" }], default));
    }

    private static async Task Permissions(string root)
    {
        var file = Path.Combine(root, "Echo.vst3");
        File.WriteAllText(file, "plugin");
        var target = new UninstallTarget(PluginFormat.VST3, root, ["Echo.vst3"]);
        using (var locked = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await Reject<IOException>(() => new PluginUninstaller().UninstallAsync([target], default));
        Check(File.Exists(file), "Locked plugin disappeared");
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;
        var mode = File.GetUnixFileMode(root);
        try
        {
            File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            await Reject<UnauthorizedAccessException>(() => new PluginUninstaller().UninstallAsync([target], default));
            Check(File.Exists(file), "Permission failure deleted the plugin");
        }
        finally { File.SetUnixFileMode(root, mode); }
    }

    private static void ElevatedArguments(string root)
    {
        Check(PluginUninstaller.RunElevated([]) == 2 && PluginUninstaller.RunElevated(["--uninstall-elevated", "bad", "bad"]) == 2,
            "Malformed helper arguments accepted");
        if (!OperatingSystem.IsWindows()) return;
        var directory = Directory.CreateDirectory(Path.Combine(root, "plugins")).FullName;
        var file = Path.Combine(directory, "Echo.vst3");
        File.WriteAllText(file, "plugin");
        var target = PluginUninstaller.Capture(new(PluginFormat.VST3, directory, ["Echo.vst3"]));
        var id = Guid.NewGuid();
        var request = Path.Combine(root, $"AOSP-{id:N}.uninstall");
        // Match the initiating process's live lock, including Windows' bidirectional
        // sharing checks when the helper opens this request in another handle.
        using var requestStream = new FileStream(request, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
        JsonSerializer.Serialize(requestStream, target);
        requestStream.Flush(flushToDisk: true);
        requestStream.Position = 0;
        var digest = Convert.ToHexString(SHA256.HashData(requestStream));
        using var stop = new EventWaitHandle(true, EventResetMode.ManualReset, @"Local\AOSP.Uninstall.Cancel.AOSP-" + id.ToString("N"));
        Check(PluginUninstaller.RunElevated(["--uninstall-elevated", request, "bad"]) == 2 && File.Exists(file), "Helper accepted an altered request");
        Check(PluginUninstaller.RunElevated(["--uninstall-elevated", request, digest]) == 5 && File.Exists(file), "Helper ignored cancellation");
        stop.Reset();
        Check(PluginUninstaller.RunElevated(["--uninstall-elevated", request, digest]) == 0 && !File.Exists(file), "Helper did not remove the approved plugin");
    }

    private static async Task Reject<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
