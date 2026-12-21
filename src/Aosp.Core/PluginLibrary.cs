namespace Aosp.Core;

public sealed class PluginStatus(Repository repository)
{
    public Repository Repository { get; } = repository;
    public PluginRelease? Release { get; internal set; }
    public string? LocalVersion { get; internal set; }
    public string? Error { get; internal set; }
    public bool HasUpdate => Error == null && LocalVersion != null && Release != null &&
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
    public PluginFormat Format { get; private set; }
    public string Directory { get; private set; } = "";
    public bool Checking { get; private set; }
    public DateTime? LastCheck { get; private set; }
    public string? ConfigurationError { get; private set; }
    public PluginStatus? Installing => active?.Plugin;
    public bool HasPendingInstalls => active != null;
    public bool CancellationRequested => active?.Cancellation.IsCancellationRequested == true;
    public int Percent { get; private set; }
    public event Action? Changed;
    private bool checkAgain;
    private CancellationTokenSource? round;
    private int installRevision;
    private readonly List<InstallJob> waiting = [];
    private InstallJob? active;

    private sealed class InstallJob(PluginStatus plugin, CancellationTokenSource cancellation)
    {
        public PluginStatus Plugin { get; } = plugin;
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
                    var (format, directory) = store.Target;
                    var previous = Plugins.ToDictionary(p => p.Repository.Key, StringComparer.OrdinalIgnoreCase);
                    Plugins = repos.Select(repo => previous.GetValueOrDefault(repo.Key) ?? new PluginStatus(repo)).ToList();
                    if (format != Format || !string.Equals(Directory, directory, NativePlugin.PathComparison))
                        foreach (var plugin in Plugins)
                        {
                            plugin.LocalVersion = null;
                            plugin.Release = null;
                            plugin.Error = null;
                        }
                    Format = format;
                    Directory = directory;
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
                        plugin.Release = await lookup(Format, plugin.Repository, current.Token);
                        plugin.Error = null;
                    }
                    catch (OperationCanceledException) when (current.IsCancellationRequested) { break; }
                    catch (Exception ex)
                    {
                        plugin.Error = ex is OperationCanceledException ? "连接超时，请稍后再试。" : ex.Message;
                    }

                    if (current.IsCancellationRequested) break;
                    if (plugin != Installing)
                    {
                        try
                        {
                            var release = plugin.Release;
                            var revision = installRevision;
                            var version = await Task.Run(() => store.GetLocalVersion(plugin.Repository, Directory,
                                release?.Asset?.Name, release?.Asset?.Digest, release?.Version, Format));
                            if (plugin != Installing && revision == installRevision) plugin.LocalVersion = version;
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

    private void ValidateInstall(PluginStatus plugin, PluginRelease release, string directory)
    {
        var latest = plugin.Release;
        // The public GitHub fallback omits the byte count. Only tolerate that change
        // when the download and its published digest are otherwise identical.
        if (latest?.Asset is { } current && release.Asset is { Digest.Length: > 0 } approved &&
            (current.Size == 0 || approved.Size == 0))
            latest = latest with { Asset = current with { Size = approved.Size } };
        if (!Plugins.Contains(plugin) || plugin.Error != null || latest != release ||
            directory != Directory || release.Asset == null || ConfigurationError != null || checkAgain ||
            release.Asset.Format != Format || store.Target != (Format, directory) || !store.LoadSubscriptions().Any(r =>
                string.Equals(r.Key, plugin.Repository.Key, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("订阅、版本或安装位置已变化，请重新检查后再试。");
    }

    public async Task<string[]> InstallAsync(PluginInstaller installer, PluginStatus plugin,
        PluginRelease release, string directory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ValidateInstall(plugin, release, directory);
        bool SameRepo(InstallJob item) => string.Equals(item.Plugin.Repository.Key, plugin.Repository.Key,
            StringComparison.OrdinalIgnoreCase);
        if ((active != null && SameRepo(active)) || waiting.Any(SameRepo))
            throw new InvalidOperationException("此插件已有安装任务。");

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

            // Time spent waiting for other downloads does not count towards this transfer.
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, cancellation.Token);
            deadline.CancelAfter(TimeSpan.FromMinutes(15));
            var progress = new Progress<double>(fraction =>
            {
                var next = Math.Clamp((int)Math.Round(fraction * 100), 0, 99);
                // Late progress from a canceled job must not reach a retry of the same plug-in.
                if (active != job || cancellation.IsCancellationRequested || next <= Percent) return;
                Percent = next;
                Changed?.Invoke();
            });
            string[] names;
            try
            {
                names = await Task.Run(() => installer.InstallAsync(release.Asset!, directory, progress, deadline.Token),
                    deadline.Token);
            }
            catch (OperationCanceledException ex) when (!token.IsCancellationRequested && !cancellation.IsCancellationRequested
                && (deadline.IsCancellationRequested || ex.InnerException is TimeoutException))
            {
                throw new TimeoutException("下载或安装超时，请检查网络后重试。", ex);
            }

            // A commit that has already completed must be recorded even if Cancel was clicked concurrently.
            installRevision++;
            if (Directory == directory && Format == release.Asset!.Format) plugin.LocalVersion = release.Version;
            try { store.RecordInstall(plugin.Repository, release.Version, directory, names, release.Asset!.Format); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                throw new IOException($"插件已安装，但无法保存版本记录。{ex.Message}", ex);
            }
            return names;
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
