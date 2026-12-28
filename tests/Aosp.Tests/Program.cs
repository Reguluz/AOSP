using Aosp.Tests;

if (args is ["--live"])
{
    await LiveSmoke.RunAsync();
    return;
}

var groups = new Dictionary<string, Func<Task>>(StringComparer.OrdinalIgnoreCase)
{
    [nameof(AppUpdateTests)] = AppUpdateTests.RunAsync,
    [nameof(InstallationTests)] = InstallationTests.RunAsync,
    [nameof(UninstallationTests)] = UninstallationTests.RunAsync,
    [nameof(LibraryTests)] = LibraryTests.RunAsync,
    [nameof(QueueTests)] = QueueTests.RunAsync,
    [nameof(ReleaseTests)] = ReleaseTests.RunAsync,
    [nameof(MetadataTests)] = MetadataTests.RunAsync,
    [nameof(StorageTests)] = StorageTests.RunAsync
};
foreach (var group in args.Length == 0 ? groups.Keys.ToArray() : args)
{
    Console.WriteLine($"Running {group}");
    await groups[group]();
    Console.WriteLine($"PASS {group}");
}
