using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Aosp.Core;

public sealed record UninstallTarget(PluginFormat Format, string Directory, string[] PluginNames)
{
    // The directory is canonicalized when the confirmation list is prepared. A renamed
    // directory or a new link at that location must not redirect an approved removal.
    public string? DirectoryIdentity { get; init; }
    [JsonIgnore] public string[] Paths => PluginNames.Select(name => Path.Combine(Directory, name)).ToArray();
}

public sealed class PluginUninstaller
{
    private const int MaxEntries = 100000;
    private const int MaxRequest = 1024 * 1024;

    public Task UninstallAsync(UninstallTarget[] targets, CancellationToken token,
        Action<UninstallTarget>? committed = null)
    {
        ArgumentNullException.ThrowIfNull(targets);
        var snapshot = targets.Select(target => target with { PluginNames = [.. target.PluginNames] }).ToArray();
        return Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            if (snapshot.Length == 0) throw new InvalidOperationException(Labels.NoInstalledPlugins);
            // Validate every name before changing the first destination.
            foreach (var target in snapshot) ValidateTarget(target);
            var failures = new List<string>();
            foreach (var target in snapshot)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var prepared = target.DirectoryIdentity == null ? Capture(target) : target;
                    try { Remove(prepared, token.ThrowIfCancellationRequested, committed); }
                    catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows() && !IsAdministrator())
                    {
                        token.ThrowIfCancellationRequested();
                        Elevate(prepared, token);
                        // The helper can run as a different Windows user. Only the initiating
                        // process updates its receipt store after confirmed helper success.
                        try { committed?.Invoke(prepared); }
                        catch (Exception error)
                        {
                            throw new IOException(Labels.UninstallReceiptFailed, error);
                        }
                    }
                }
                catch (Exception error) when (snapshot.Length > 1 && error is not OperationCanceledException)
                {
                    failures.Add($"{target.Format} · {target.Directory} — {error.Message}");
                }
            }
            if (failures.Count > 0) throw new IOException(Labels.UninstallPartialFailed + string.Join("\n", failures));
        }, token);
    }

    internal static void ValidateTarget(UninstallTarget target)
    {
        target.Format.RequireSupported();
        if (!Path.IsPathFullyQualified(target.Directory) ||
            (OperatingSystem.IsWindows() && target.Directory.StartsWith(@"\\", StringComparison.Ordinal)) ||
            target.PluginNames is not { Length: > 0 } || target.PluginNames.Length > MaxEntries ||
            target.PluginNames.Any(name => !LibraryStore.IsPluginName(name) || !target.Format.Matches(name) ||
                name.Contains(':') || name.EndsWith('.') || name.EndsWith(' ') ||
                Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|$)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) ||
            target.PluginNames.Distinct(PathComparer).Count() != target.PluginNames.Length)
            throw new InvalidDataException(Labels.InvalidUninstallTarget);
    }

    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    // Resolve directory aliases without ever walking through a plugin. In particular,
    // macOS's /var -> /private/var alias is a legitimate parent of temporary folders.
    internal static string CanonicalDirectory(string directory, int depth = 0)
    {
        if (depth > 32 || !Path.IsPathFullyQualified(directory))
            throw new InvalidDataException(Labels.InvalidPath);
        var full = Path.GetFullPath(directory);
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (var segment in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            var info = new DirectoryInfo(current);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                var resolved = info.ResolveLinkTarget(returnFinalTarget: true)
                    ?? throw new IOException(Labels.LinkConflict(current));
                current = CanonicalDirectory(resolved.FullName, depth + 1);
            }
            if (!System.IO.Directory.Exists(current)) throw new DirectoryNotFoundException(current);
        }
        return Path.TrimEndingDirectorySeparator(current);
    }

    internal static UninstallTarget Capture(UninstallTarget target)
    {
        ValidateTarget(target);
        var directory = CanonicalDirectory(target.Directory);
        return target with
        {
            Directory = directory,
            PluginNames = [.. target.PluginNames],
            DirectoryIdentity = GetDirectoryIdentity(directory)
        };
    }

    // Linux may report a changing ctime/mtime as CreationTimeUtc when the filesystem
    // has no birth time. Use device + inode instead. statx has a fixed, architecture-
    // independent UAPI layout, unlike the libc stat structure.
    // https://man7.org/linux/man-pages/man2/statx.2.html
    // https://github.com/torvalds/linux/blob/master/include/uapi/linux/stat.h
    [StructLayout(LayoutKind.Explicit, Size = 0x100)]
    private struct LinuxStatx
    {
        [FieldOffset(0x00)] public uint Mask;
        [FieldOffset(0x1c)] public ushort Mode;
        [FieldOffset(0x20)] public ulong Inode;
        [FieldOffset(0x88)] public uint DeviceMajor;
        [FieldOffset(0x8c)] public uint DeviceMinor;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(int directoryFd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out LinuxStatx result);

    private static string GetDirectoryIdentity(string directory)
    {
        if (OperatingSystem.IsLinux())
        {
            const int atCurrentDirectory = -100;
            const int atSymlinkNoFollow = 0x100;
            const uint required = 0x001 | 0x100; // STATX_TYPE | STATX_INO
            LinuxStatx result;
            try
            {
                if (Statx(atCurrentDirectory, directory, atSymlinkNoFollow, required, out result) != 0)
                    throw new IOException(Labels.UninstallDirectoryChanged,
                        new Win32Exception(Marshal.GetLastPInvokeError()));
            }
            catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException)
            {
                // A missing native facility must not silently weaken verification.
                throw new IOException(Labels.UninstallDirectoryChanged, error);
            }
            if ((result.Mask & required) != required || (result.Mode & 0xf000) != 0x4000)
                throw new IOException(Labels.UninstallDirectoryChanged);
            return $"linux:{result.DeviceMajor:X8}:{result.DeviceMinor:X8}:{result.Inode:X16}";
        }
        var attributes = File.GetAttributes(directory);
        if (!attributes.HasFlag(FileAttributes.Directory) || attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(Labels.UninstallDirectoryChanged);
        return $"birth:{System.IO.Directory.GetCreationTimeUtc(directory).Ticks:X16}";
    }

    private static void CheckDirectory(UninstallTarget target)
    {
        var canonical = CanonicalDirectory(target.Directory);
        if (!PathComparer.Equals(canonical, Path.TrimEndingDirectorySeparator(Path.GetFullPath(target.Directory))) ||
            string.IsNullOrEmpty(target.DirectoryIdentity) ||
            !string.Equals(GetDirectoryIdentity(canonical), target.DirectoryIdentity, StringComparison.Ordinal))
            throw new IOException(Labels.UninstallDirectoryChanged);
    }

    private static void CheckTree(string path, PluginFormat format, Action checkCancellation, bool checkShape = true)
    {
        var attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException(Labels.LinkConflict(path));
        if (checkShape)
        {
            if (attributes.HasFlag(FileAttributes.Directory))
            {
                if (!System.IO.Directory.Exists(Path.Combine(path, "Contents")))
                    throw new IOException(Labels.Conflict(path));
            }
            else if (!format.AllowsFile()) throw new IOException(Labels.Conflict(path));
        }
        var pending = new Stack<string>();
        pending.Push(path);
        int count = 0;
        while (pending.TryPop(out var item))
        {
            checkCancellation();
            if (++count > MaxEntries) throw new InvalidDataException(Labels.TooManyFiles);
            attributes = File.GetAttributes(item);
            if (attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException(Labels.LinkConflict(item));
            if (attributes.HasFlag(FileAttributes.Directory))
            {
                foreach (var child in System.IO.Directory.EnumerateFileSystemEntries(item)) pending.Push(child);
                continue;
            }
            try
            {
                using var probe = File.Open(item, FileMode.Open,
                    OperatingSystem.IsWindows() ? FileAccess.ReadWrite : FileAccess.Read, FileShare.None);
            }
            catch (IOException error) { throw new IOException(Labels.InUse(path), error); }
        }
    }

    private static void Move(string source, string destination)
    {
        if (System.IO.Directory.Exists(source)) System.IO.Directory.Move(source, destination);
        else File.Move(source, destination);
    }

    private sealed class CleanupException(string path, Exception error)
        : IOException(Labels.UninstallCleanupFailed(path), error);

    private sealed class RollbackException(string path, Exception error)
        : IOException(Labels.UninstallRollbackFailed(path), error);

    private static void Remove(UninstallTarget approved, Action checkCancellation, Action<UninstallTarget>? committed,
        Guid? transactionId = null)
    {
        ValidateTarget(approved);
        // Direct callers may omit the confirmation snapshot. Capture one before any IO
        // that changes files, but never recanonicalize an already approved destination.
        var target = approved.DirectoryIdentity == null ? Capture(approved) : approved;
        CheckDirectory(target);
        foreach (var path in target.Paths) CheckTree(path, target.Format, checkCancellation);
        checkCancellation();
        CheckDirectory(target);
        var backup = Path.Combine(target.Directory, ".aosp-uninstall-" + (transactionId ?? Guid.NewGuid()).ToString("N"));
        if (Path.Exists(backup)) throw new IOException(Labels.Conflict(backup));
        System.IO.Directory.CreateDirectory(backup);
        var moved = new List<(string Original, string Backup)>();
        bool keepBackup = false;
        try
        {
            foreach (var name in target.PluginNames)
            {
                checkCancellation();
                CheckDirectory(target);
                if (File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException(Labels.LinkConflict(backup));
                var original = Path.Combine(target.Directory, name);
                CheckTree(original, target.Format, checkCancellation);
                var saved = Path.Combine(backup, name);
                Move(original, saved);
                moved.Add((original, saved));
            }
            checkCancellation();
            CheckDirectory(target);
            // Cancellation is honored up to this commit point. Once the receipt update
            // succeeds, this destination is committed even if later destinations cancel.
            try { committed?.Invoke(approved); }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // A receipt permission failure must roll back, not request elevated deletion.
                throw new IOException(error.Message, error);
            }
        }
        catch
        {
            try
            {
                CheckDirectory(target);
                if (File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException(Labels.LinkConflict(backup));
                foreach (var (original, saved) in moved.AsEnumerable().Reverse()) Move(saved, original);
            }
            catch (Exception error)
            {
                keepBackup = true;
                throw new RollbackException(backup, error);
            }
            throw;
        }
        finally
        {
            if (!keepBackup && moved.All(item => !Path.Exists(item.Backup)))
            {
                CheckDirectory(target);
                System.IO.Directory.Delete(backup);
            }
        }
        // Do not attempt a rollback after permanent cleanup has begun: some files may
        // already have been removed. Leave the surviving backup and report its path.
        try
        {
            CheckDirectory(target);
            CheckTree(backup, target.Format, () => { }, checkShape: false);
            System.IO.Directory.Delete(backup, recursive: true);
        }
        catch (Exception error) { throw new CleanupException(backup, error); }
    }

    private static bool IsAdministrator()
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var user = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(user)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    private static string CancelEvent(string path) => @"Local\AOSP.Uninstall.Cancel." + Path.GetFileNameWithoutExtension(path);

    private static void Elevate(UninstallTarget target, CancellationToken token)
    {
        var id = Guid.NewGuid();
        var request = Path.Combine(Path.GetTempPath(), $"AOSP-{id:N}.uninstall");
        try
        {
            using var input = new FileStream(request, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
            JsonSerializer.Serialize(input, target);
            input.Flush(flushToDisk: true);
            input.Position = 0;
            var digest = Convert.ToHexString(SHA256.HashData(input));
            using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, CancelEvent(request));
            using var cancellation = token.Register(() => signal.Set());
            token.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                Verb = "runas", UseShellExecute = true,
                ArgumentList = { "--uninstall-elevated", request, digest }
            };
            using var helper = Process.Start(start) ?? throw new IOException(Labels.HelperFailed);
            helper.WaitForExit();
            switch (helper.ExitCode)
            {
                case 0: return;
                case 2: throw new InvalidDataException(Labels.VerificationFailed);
                case 3: throw new UnauthorizedAccessException(Labels.AccessDenied);
                case 5: throw new OperationCanceledException(token);
                case 6: throw new IOException(Labels.UninstallCleanupFailed(Path.Combine(target.Directory, $".aosp-uninstall-{id:N}")));
                case 7: throw new IOException(Labels.UninstallRollbackFailed(Path.Combine(target.Directory, $".aosp-uninstall-{id:N}")));
                default: throw new IOException(Labels.UninstallFailed);
            }
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException(Labels.AdminCancelled, error);
        }
        finally { File.Delete(request); }
    }

    public static int RunElevated(string[] args)
    {
        if (!OperatingSystem.IsWindows() || args.Length != 3 || args[0] != "--uninstall-elevated") return 2;
        try
        {
            var path = args[1];
            var name = Path.GetFileName(path);
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
                name.Length != 47 || !name.StartsWith("AOSP-", StringComparison.Ordinal) ||
                !name.EndsWith(".uninstall", StringComparison.Ordinal) ||
                !Guid.TryParseExact(name.AsSpan(5, 32), "N", out var id) ||
                File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return 2;
            // Allow the initiating process's existing write handle, which itself denies
            // new writers. Parse the same bounded snapshot that is hashed, including
            // when the helper is invoked directly without that initiating process.
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (input.Length > MaxRequest) return 2;
            var data = new byte[(int)input.Length];
            input.ReadExactly(data);
            if (input.ReadByte() != -1 ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(data)), args[2], StringComparison.Ordinal)) return 2;
            var target = JsonSerializer.Deserialize<UninstallTarget>(data)
                ?? throw new InvalidDataException(Labels.InvalidUninstallTarget);
            if (string.IsNullOrEmpty(target.DirectoryIdentity)) return 2;
            using var cancellation = EventWaitHandle.OpenExisting(CancelEvent(path));
            void CheckCancellation()
            {
                if (cancellation.WaitOne(0)) throw new OperationCanceledException();
            }
            Remove(target, CheckCancellation, null, id);
            return 0;
        }
        catch (OperationCanceledException) { return 5; }
        catch (CleanupException) { return 6; }
        catch (RollbackException) { return 7; }
        catch (Exception error) when (error is InvalidDataException or JsonException or ArgumentException) { return 2; }
        catch (UnauthorizedAccessException) { return 3; }
        catch (Exception) { return 4; }
    }
}
