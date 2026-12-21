using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Aosp.Core;

public sealed class PluginInstaller(HttpClient http)
{
    private const long MaxDownload = 1024L * 1024 * 1024;

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token,
        [MarshalAs(UnmanagedType.LPWStr)] out string path);

    public static string DownloadsDirectory
    {
        get
        {
            if (!OperatingSystem.IsWindows())
                return Directory.CreateDirectory(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AOSP", "downloads")).FullName;
            Guid id = new("374DE290-123F-4565-9164-39C4925E467B");
            Marshal.ThrowExceptionForHR(SHGetKnownFolderPath(in id, 0x8000, IntPtr.Zero, out var path));
            return path;
        }
    }

    private static string DownloadPath(Guid id) => Path.Combine(DownloadsDirectory, $"AOSP-{id:N}.part");

    public Task<string[]> InstallAsync(ReleaseAsset asset, string installDirectory,
        IProgress<double>? progress, CancellationToken cancellationToken) =>
        InstallTargetsAsync(asset, [new InstallTarget(asset.Format, installDirectory)], progress, cancellationToken);

    // A single release archive can serve several formats and folders. Verify it once and
    // keep it open until all independent, per-directory transactions have completed.
    internal async Task<string[]> InstallTargetsAsync(ReleaseAsset asset, InstallTarget[] targets,
        IProgress<double>? progress, CancellationToken cancellationToken,
        Action<InstallTarget, string[]>? committed = null)
    {
        foreach (var target in targets) target.Format.RequireSupported();
        if (!Uri.TryCreate(asset.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException(Labels.Https);
        var id = Guid.NewGuid();
        var path = DownloadPath(id);
        bool created = false;
        try
        {
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                             FileShare.None, 81920, FileOptions.Asynchronous))
            {
                created = true;
                await DownloadAsync(uri, asset, output, progress, cancellationToken).ConfigureAwait(false);
            }

            // Keep the verified file open without write/delete sharing across the UAC handoff.
            progress?.Report(0.85);
            using var input = File.OpenRead(path);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(input, cancellationToken).ConfigureAwait(false));
            if (!string.IsNullOrWhiteSpace(asset.Digest) &&
                !string.Equals("sha256:" + digest, asset.Digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Labels.HashFailed);

            progress?.Report(0.9);
            var installed = new List<string>();
            var errors = new List<string>();
            foreach (var target in targets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var names = await Task.Run(() => Install(input, asset.Name, target.Directory, target.Format,
                        () => Elevate(path, asset.Name, target.Directory, digest, target.Format, cancellationToken),
                        cancellationToken.ThrowIfCancellationRequested), cancellationToken).ConfigureAwait(false);
                    committed?.Invoke(target, names);
                    installed.AddRange(names);
                }
                catch (Exception ex) when (targets.Length > 1 && ex is not OperationCanceledException)
                {
                    errors.Add($"{target.Format} · {target.Directory} — {ex.Message}");
                }
            }
            if (errors.Count > 0) throw new IOException(string.Join("\n", errors));
            progress?.Report(1);
            return installed.ToArray();
        }
        finally
        {
            if (created) await RemoveDownloadAsync(path).ConfigureAwait(false);
        }
    }

    private static async Task RemoveDownloadAsync(string path)
    {
        // A scanner can still be reading the just-closed file. Cleanup also runs after Cancel.
        for (var attempt = 0; ; attempt++)
        {
            try { File.Delete(path); return; }
            catch (IOException ex) when (attempt < 4 && (ex.HResult & 0xffff) is 32 or 33)
            {
                await Task.Delay(100 << attempt).ConfigureAwait(false);
            }
        }
    }

    private async Task DownloadAsync(Uri uri, ReleaseAsset asset, Stream output,
        IProgress<double>? progress, CancellationToken token)
    {
        using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var size = asset.Size > 0 ? asset.Size : response.Content.Headers.ContentLength ?? 0;
        if (size > MaxDownload) throw new InvalidDataException(Labels.TooLarge);
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var buffer = new byte[81920];
        long total = 0;
        int reported = 0;
        int count;
        while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > MaxDownload || (size > 0 && total > size))
                throw new InvalidDataException(Labels.SizeExceeded);
            await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            // Keep a fast transfer from posting thousands of callbacks to the WPF dispatcher.
            var percent = size > 0 ? (int)(85 * total / size) : 0;
            if (percent > reported)
            {
                reported = percent;
                progress?.Report(percent / 100d);
            }
        }
        if (total == 0 || (size > 0 && total != size))
            throw new InvalidDataException(Labels.IncompleteDownload);
    }

    private static string[] Install(Stream input, string name, string directory, PluginFormat format, Action? elevate, Action checkCancellation)
    {
        if (!Path.IsPathFullyQualified(directory))
            throw new InvalidDataException(Labels.FullPath);
        input.Position = 0;
        using var zip = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true) : null;
        var package = new PluginPackage(name, zip, format, checkCancellation);
        checkCancellation();
        try
        {
            package.InstallTo(Path.GetFullPath(directory), input);
        }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows() && elevate is not null && !IsAdministrator())
        {
            checkCancellation();
            elevate();
        }
        return package.Names;
    }

    private static bool IsAdministrator()
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var user = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(user)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    private static string CancelEvent(string path) => @"Local\AOSP.Cancel." + Path.GetFileNameWithoutExtension(path);

    private static void Elevate(string download, string name, string directory, string digest, PluginFormat format, CancellationToken token)
    {
        // The elevated process must perform its own rollback. Never terminate it mid-replacement.
        using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, CancelEvent(download));
        using var cancel = token.Register(() => signal.Set());
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            Verb = "runas",
            UseShellExecute = true,
            ArgumentList = { "--install-elevated", download, name, directory, digest, "--cancellable", format.ToString() }
        };
        try
        {
            token.ThrowIfCancellationRequested();
            using var helper = Process.Start(start) ?? throw new IOException(Labels.HelperFailed);
            helper.WaitForExit();
            switch (helper.ExitCode)
            {
                case 0: return;
                case 2: throw new InvalidDataException(Labels.VerificationFailed);
                case 3: throw new UnauthorizedAccessException(Labels.AccessDenied);
                case 5: throw new OperationCanceledException(token);
                default: throw new IOException(Labels.InstallFailed);
            }
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException(Labels.AdminCancelled, e);
        }
    }

    // Never execute downloaded code. Re-read the same package and repeat all validation at high integrity.
    public static int RunElevated(string[] args)
    {
        if (!OperatingSystem.IsWindows()) return 2;
        if (args.Length is not (5 or 6 or 7) || args[0] != "--install-elevated" ||
            (args.Length >= 6 && args[5] != "--cancellable"))
            return 2;
        try
        {
            // The user who grants UAC permission can have a different Downloads known folder.
            // Only read our locked, randomly named local file, and recheck its full digest.
            var path = args[1];
            string file = Path.GetFileName(path);
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
                file.Length != 42 || !file.StartsWith("AOSP-", StringComparison.Ordinal) ||
                !file.EndsWith(".part", StringComparison.Ordinal) ||
                !Guid.TryParseExact(file.AsSpan(5, 32), "N", out _) ||
                File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return 2;
            using var cancel = args.Length >= 6 ? EventWaitHandle.OpenExisting(CancelEvent(path)) : null;
            void CheckCancellation()
            {
                if (cancel?.WaitOne(0) == true) throw new OperationCanceledException();
            }
            CheckCancellation();
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxDownload ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), args[4], StringComparison.Ordinal))
                return 2;
            var format = PluginFormat.VST3;
            if (args.Length == 7 && (!Enum.TryParse(args[6], out format) ||
                !PluginFormats.Supported.Contains(format))) return 2;
            Install(stream, args[2], args[3], format, null, CheckCancellation);
            return 0;
        }
        catch (OperationCanceledException) { return 5; }
        catch (InvalidDataException) { return 2; }
        catch (UnauthorizedAccessException) { return 3; }
        catch (Exception) { return 4; }
    }
}
