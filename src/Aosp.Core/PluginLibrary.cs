namespace Aosp.Core;

public sealed class PluginStatus(Repository repository)
{
    public Repository Repository { get; } = repository;
    public PluginRelease? Release { get; internal set; }
    public string? LocalVersion { get; internal set; }
    internal bool HasOtherInstalledFiles { get; set; }
    public bool HasInstalledFiles => LocalVersion != null || HasOtherInstalledFiles;
    public string? Error { get; internal set; }
    // A failed lookup cannot establish compatibility, even if a previous release is cached.
    public bool? AvailableHere => Error != null || Release == null ? null :
        Release.Asset != null || Release.DownloadOnly != null || Release.Available?.Values.Any(a => a != null) == true ||
        Release.HasManualPackage;
    public bool HasUpdate => AvailableHere == true && LocalVersion != null && Release != null &&
        !string.Equals(Normalize(LocalVersion), Normalize(Release.Version), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string tag)
    {
        tag = tag.Trim();
        if (tag.Length > 1 && tag[0] is 'v' or 'V' && char.IsAsciiDigit(tag[1])) tag = tag[1..];
        return tag;
    }
}

// Called on the application's dispatcher. Only downloads and file inspection run on workers.
public sealed class PluginLibrary(LibraryStore store,
    Func<PluginFormat, Repository, CancellationToken, Task<PluginRelease>> lookup)
{
    public PluginLibrary(LibraryStore store, Func<Repository, CancellationToken, Task<PluginRelease>> lookup)
        : this(store, (_, repo, token) => lookup(repo, token)) { }

    public IReadOnlyList<PluginStatus> Plugins { get; private set; } = [];
    public IReadOnlyList<InstallTarget> Targets { get; private set; } = [];
    public string FormatSummary => string.Join(" · ", Targets.GroupBy(t => t.Format).Select(g => $"{g.Key} × {g.Count()}"));
    public PluginFormat Format { get; private set; }
    public string Directory { get; private set; } = "";
    public bool Checking { get; private set; }
    public bool AutoDownload { get; private set; } = true;
    public DateTime? LastCheck { get; private set; }
    public string? ConfigurationError { get; private set; }
    public PluginStatus? Installing => active?.Plugin;
    public bool IsUninstalling => active?.Uninstall == true;
    public bool HasPendingInstalls => active != null;
    public bool CancellationRequested => active?.Cancellation.IsCancellationRequested == true;
    public int Percent { get; private set; }
    public event Action? Changed;
    private bool checkAgain;
    private CancellationTokenSource? round;
    private int installRevision;
    private readonly List<InstallJob> waiting = [];
    private InstallJob? active;

    private sealed class InstallJob(PluginStatus plugin, CancellationTokenSource cancellation, bool uninstall = false)
    {
        public PluginStatus Plugin { get; } = plugin;
        public bool Uninstall { get; } = uninstall;
        public CancellationTokenSource Cancellation { get; } = cancellation;
        public TaskCompletionSource Turn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public static TimeSpan Interval(bool visible) =>
        visible ? TimeSpan.FromMinutes(1) : TimeSpan.FromHours(1);

    public async Task CheckAsync(CancellationToken token, bool force = false)
    {
        // A slow network must not start a second round in parallel. Coalesce user edits.
        if (Checking)
        {
            if (force)
            {
                checkAgain = true;
                round?.Cancel();
            }
            return;
        }

        Checking = true;
        try
        {
            do
            {
                checkAgain = false;
                using var current = CancellationTokenSource.CreateLinkedTokenSource(token);
                round = current;
                try
                {
                    var repos = store.LoadSubscriptions();
                    var targets = store.Targets();
                    AutoDownload = store.AutoDownload;
                    var previous = Plugins.ToDictionary(p => p.Repository.Key, StringComparer.OrdinalIgnoreCase);
                    Plugins = repos.Select(repo => previous.GetValueOrDefault(repo.Key) ?? new PluginStatus(repo)).ToList();
                    if (!Targets.SequenceEqual(targets))
                        foreach (var plugin in Plugins)
                        {
                            plugin.LocalVersion = null;
                            plugin.HasOtherInstalledFiles = false;
                            plugin.Release = null;
                            plugin.Error = null;
                        }
                    Targets = targets;
                    Format = targets[0].Format;
                    Directory = targets[0].Directory;
                    ConfigurationError = null;
                }
                catch (Exception ex)
                {
                    ConfigurationError = ex.Message;
                    return;
                }

                Changed?.Invoke();
                foreach (var plugin in Plugins)
                {
                    if (checkAgain || token.IsCancellationRequested) break;
                    try
                    {
                        var snapshot = await lookup(Format, plugin.Repository, current.Token);
                        var destinations = Targets.Select(target => new InstallDestination(target,
                            snapshot.Available != null ? snapshot.Available[target.Format] :
                            snapshot.Asset?.Format == target.Format ? snapshot.Asset : null)).ToArray();
                        plugin.Release = snapshot with
                        {
                            Asset = destinations.FirstOrDefault(d => d.Asset != null)?.Asset,
                            Destinations = destinations
                        };
                        plugin.Error = null;
                    }
                    catch (OperationCanceledException) when (current.IsCancellationRequested) { break; }
                    catch (Exception ex)
                    {
                        plugin.Error = ex is OperationCanceledException ? Labels.ConnectionTimeout : ex.Message;
                    }

                    if (current.IsCancellationRequested) break;
                    if (plugin != Installing)
                    {
                        try
                        {
                            var release = plugin.Release;
                            var revision = installRevision;
                            var local = await Task.Run(() => LocalState(plugin.Repository, release));
                            if (plugin != Installing && revision == installRevision)
                            {
                                plugin.LocalVersion = local.Version;
                                plugin.HasOtherInstalledFiles = local.OtherInstalled;
                            }
                        }
                        catch (Exception ex) { plugin.Error = ex.Message; }
                    }
                    Changed?.Invoke();
                }
                if (!checkAgain && !token.IsCancellationRequested) LastCheck = DateTime.Now;
            } while (checkAgain && !token.IsCancellationRequested);
        }
        finally
        {
            round = null;
            Checking = false;
            Changed?.Invoke();
        }
    }

    public int QueuePosition(PluginStatus plugin) => waiting.FindIndex(job => job.Plugin == plugin) + 1;

    public bool Cancel(PluginStatus plugin)
    {
        if (active is { } job && job.Plugin == plugin)
        {
            if (job.Cancellation.IsCancellationRequested) return false;
            // Keep the slot until the installer has rolled back and removed its temporary files.
            job.Cancellation.Cancel();
        }
        else
        {
            var index = waiting.FindIndex(item => item.Plugin == plugin);
            if (index < 0) return false;
            var queued = waiting[index];
            waiting.RemoveAt(index);
            queued.Turn.TrySetCanceled();
        }
        Changed?.Invoke();
        return true;
    }

    private string? LocalVersion(Repository repo, PluginRelease? release)
    {
        var versions = new List<string?>();
        foreach (var target in Targets)
        {
            var asset = release?.Destinations.FirstOrDefault(d => d.Target == target)?.Asset;
            if (release?.Asset != null && asset == null) continue;
            versions.Add(store.GetLocalVersion(repo, target.Directory, asset?.Name, asset?.Digest,
                release?.Version, target.Format));
        }
        if (versions.All(v => v == null)) return null;
        return versions.Distinct().Count() == 1 ? versions[0] : Labels.Partial;
    }

    private (string? Version, bool OtherInstalled) LocalState(Repository repo, PluginRelease? release)
    {
        var version = LocalVersion(repo, release);
        // Keep historical destinations discoverable for uninstall and retry, without
        // treating an old location as an installation in the currently selected folders.
        return (version, version == null && store.GetUninstallTargets(repo, Targets, release).Length > 0);
    }

    private static bool SameDestination(InstallDestination current, InstallDestination approved)
    {
        if (current.Target != approved.Target) return false;
        if (current.Asset == approved.Asset) return true;
        // GitHub's public fallback sometimes omits the byte count.
        return current.Asset is { } asset && approved.Asset is { Digest.Length: > 0 } old &&
            (asset.Size == 0 || old.Size == 0) && asset with { Size = old.Size } == old;
    }

    private void ValidateInstall(PluginStatus plugin, PluginRelease release, string directory)
    {
        var latest = plugin.Release;
        if (!Plugins.Contains(plugin) || plugin.Error != null || latest == null ||
            latest.Version != release.Version || latest.Url != release.Url || latest.Prerelease != release.Prerelease ||
            latest.Destinations.Count != release.Destinations.Count ||
            !latest.Destinations.Zip(release.Destinations, SameDestination).All(match => match) ||
            directory != Directory || release.Asset == null || !AutoDownload || !store.AutoDownload || IsUninstalling || ConfigurationError != null || checkAgain ||
            !store.Targets().SequenceEqual(release.Destinations.Select(d => d.Target)) ||
            !store.LoadSubscriptions().Any(r => string.Equals(r.Key, plugin.Repository.Key, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Labels.Stale);
    }

    private void ValidateUninstall(PluginStatus plugin, IReadOnlyList<InstallTarget> targets)
    {
        // Uninstall is a local operation: failed release checks and manual download mode
        // must not prevent it. Configuration and subscription changes still invalidate consent.
        if (!Plugins.Contains(plugin) || ConfigurationError != null ||
            !Targets.SequenceEqual(targets) || !store.Targets().SequenceEqual(targets) ||
            !store.LoadSubscriptions().Any(r => string.Equals(r.Key, plugin.Repository.Key, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Labels.Stale);
    }

    public async Task<UninstallTarget[]> PrepareUninstallAsync(PluginStatus plugin, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (HasPendingInstalls) throw new InvalidOperationException(Labels.Stale);
        var targets = Targets.ToArray();
        ValidateUninstall(plugin, targets);
        var release = plugin.Release;
        var approved = await Task.Run(() => store.GetUninstallTargets(plugin.Repository, targets, release), token);
        token.ThrowIfCancellationRequested();
        ValidateUninstall(plugin, targets);
        if (HasPendingInstalls) throw new InvalidOperationException(Labels.Stale);
        if (approved.Length == 0) throw new InvalidOperationException(Labels.NoInstalledPlugins);
        return approved;
    }

    private static bool SameUninstallTargets(UninstallTarget[] current, UninstallTarget[] approved)
    {
        var paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        return current.Length == approved.Length && current.All(target => approved.Any(old =>
            target.Format == old.Format && paths.Equals(target.Directory, old.Directory) &&
            target.DirectoryIdentity == old.DirectoryIdentity &&
            target.PluginNames.Length == old.PluginNames.Length &&
            target.PluginNames.ToHashSet(paths).SetEquals(old.PluginNames)));
    }

    public async Task UninstallAsync(PluginUninstaller uninstaller, PluginStatus plugin,
        UninstallTarget[] approved, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (HasPendingInstalls || approved.Length == 0) throw new InvalidOperationException(Labels.Stale);
        var targets = Targets.ToArray();
        ValidateUninstall(plugin, targets);
        // Reserve the same operation slot as installs before yielding. No installer may
        // start while the confirmed paths are being revalidated or removed.
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var job = new InstallJob(plugin, cancellation, uninstall: true);
        active = job;
        installRevision++;
        try
        {
            Changed?.Invoke();
            var current = await Task.Run(() => store.GetUninstallTargets(plugin.Repository, targets, plugin.Release), cancellation.Token);
            ValidateUninstall(plugin, targets);
            if (!SameUninstallTargets(current, approved)) throw new InvalidOperationException(Labels.Stale);
            await Task.Run(() => uninstaller.UninstallAsync(approved, cancellation.Token,
                target => store.ForgetInstall(plugin.Repository, target)), cancellation.Token);
        }
        finally
        {
            installRevision++;
            try
            {
                // Always rescan, including partial failure/cancellation. Never mark a
                // failed destination uninstalled, or resurrect a deleted one from a receipt.
                var local = await Task.Run(() => LocalState(plugin.Repository, plugin.Release));
                plugin.LocalVersion = local.Version;
                plugin.HasOtherInstalledFiles = local.OtherInstalled;
            }
            catch (Exception ex) { plugin.Error = ex.Message; }
            active = null;
            Percent = 0;
            Changed?.Invoke();
        }
    }

    public async Task<string[]> InstallAsync(PluginInstaller installer, PluginStatus plugin,
        PluginRelease release, string directory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ValidateInstall(plugin, release, directory);
        bool SameRepo(InstallJob item) => string.Equals(item.Plugin.Repository.Key, plugin.Repository.Key,
            StringComparison.OrdinalIgnoreCase);
        if ((active != null && SameRepo(active)) || waiting.Any(SameRepo))
            throw new InvalidOperationException(Labels.DuplicateJob);

        using var cancellation = new CancellationTokenSource();
        var job = new InstallJob(plugin, cancellation);
        bool queued = active != null;
        if (queued) waiting.Add(job);
        else active = job;
        try
        {
            Changed?.Invoke();
            if (queued)
            {
                await job.Turn.Task.WaitAsync(token);
                token.ThrowIfCancellationRequested();
                cancellation.Token.ThrowIfCancellationRequested();
                ValidateInstall(plugin, release, directory);
            }

            var packages = release.Destinations.Where(d => d.Asset != null)
                .GroupBy(d => (d.Asset!.Url, d.Asset.Name, d.Asset.Size, d.Asset.Digest))
                .ToArray();
            var installed = new List<string>();
            var failures = new List<string>();
            for (int i = 0; i < packages.Length; i++)
            {
                var package = packages[i];
                var targets = package.Select(d => d.Target).ToArray();
                int index = i;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, cancellation.Token);
                deadline.Token.ThrowIfCancellationRequested();
                deadline.CancelAfter(TimeSpan.FromMinutes(15));
                var progress = new Progress<double>(fraction =>
                {
                    int next = Math.Clamp((int)Math.Round((index + fraction) * 100 / packages.Length), 0, 99);
                    if (active != job || cancellation.IsCancellationRequested || next <= Percent) return;
                    Percent = next;
                    Changed?.Invoke();
                });
                try
                {
                    var names = await Task.Run(() => installer.InstallTargetsAsync(package.First().Asset!,
                        targets, progress, deadline.Token, (target, files) =>
                        {
                            // Record each completed rename even if another destination fails or is cancelled.
                            store.RecordInstall(plugin.Repository, release.Version, target.Directory, files, target.Format);
                        }), deadline.Token);
                    installed.AddRange(names);
                }
                catch (OperationCanceledException ex) when (!token.IsCancellationRequested && !cancellation.IsCancellationRequested
                    && (deadline.IsCancellationRequested || ex.InnerException is TimeoutException))
                {
                    throw new TimeoutException(Labels.Timeout, ex);
                }
                catch (Exception ex) when (packages.Length > 1 && ex is not OperationCanceledException)
                {
                    failures.Add($"{package.Key.Name} — {ex.Message}");
                }
                finally { installRevision++; }
            }
            if (failures.Count != 0)
                throw new IOException(Labels.PartialFailed + string.Join("\n", failures));
            plugin.LocalVersion = release.Version;
            return installed.ToArray();
        }
        catch when (active == job && release.Destinations.Count > 1)
        {
            // Earlier destinations may have committed before a later failure or cancellation.
            try { plugin.LocalVersion = await Task.Run(() => LocalVersion(plugin.Repository, release)); }
            catch (Exception ex) { plugin.Error = ex.Message; }
            throw;
        }
        finally
        {
            if (active == job)
            {
                Percent = 0;
                active = waiting.FirstOrDefault();
                if (active != null)
                {
                    waiting.RemoveAt(0);
                    active.Turn.TrySetResult();
                }
                Changed?.Invoke();
            }
            else if (waiting.Remove(job)) Changed?.Invoke();
        }
    }
}
