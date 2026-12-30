using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Aosp.Core;

public static class AppUpdater
{
    public static bool CanInstall(ReleaseAsset? asset) =>
        asset?.Digest is { Length: 71 } digest && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
        && digest.AsSpan(7).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0
        && asset.Url.StartsWith(AppUpdateChecker.DefaultRepository.Url + "/releases/download/", StringComparison.Ordinal)
        && asset.Url.EndsWith("/" + asset.Name, StringComparison.Ordinal);

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("SingleFile", "IL3000",
        Justification = "An empty assembly location identifies the bundled build. Never replace a development apphost.")]
    public static async Task InstallAsync(HttpClient http, ReleaseAsset asset, CancellationToken token)
    {
        if (!CanInstall(asset)) throw new InvalidDataException(Labels.HashFailed);
        var exe = Environment.ProcessPath!;
        var mac = OperatingSystem.IsMacOS();
        var win = OperatingSystem.IsWindows();
        var relative = mac ? "Contents/MacOS/AOSP" : win ? "AOSP.exe" : "AOSP";
        var target = mac ? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe)!, "../..")) : exe;
        if (Path.GetFileName(target) != (mac ? "AOSP.app" : relative) ||
            (mac && Path.Combine(target, relative) != exe) || !string.IsNullOrEmpty(typeof(AppUpdater).Assembly.Location))
            throw new InvalidOperationException(Labels.ManualAppUpdate);

        // Keep staging on the installation volume so renames never copy a partial binary.
        var stage = Path.Combine(Path.GetDirectoryName(target)!, ".aosp-" + Guid.NewGuid().ToString("N"));
        if (win) Directory.CreateDirectory(stage);
        else Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var previous = Path.Combine(stage, "previous");
        bool handedOff = false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(10));
            await Task.Run(() => PrepareAsync(http, asset, stage, deadline.Token), deadline.Token);
            token.ThrowIfCancellationRequested();
            var next = Path.Combine(stage, Path.GetFileName(target));
            var binary = mac ? Path.Combine(next, relative) : next;
            if (new FileInfo(binary).Length == 0) throw new InvalidDataException(asset.Name);
            if (win)
            {
                StartWindowsUpdate(target, stage);
                handedOff = true;
            }
            else
            {
                File.SetUnixFileMode(binary, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                    UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                Swap(target, next, previous, mac, () =>
                {
                    using var process = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)! })
                        ?? throw new IOException(Labels.OpenFailed);
                });
            }
        }
        finally
        {
            if (!handedOff && !Path.Exists(previous)) Cleanup(stage);
        }
    }

    internal static async Task PrepareAsync(HttpClient http, ReleaseAsset asset, string stage, CancellationToken ct)
    {
        using var response = await http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var file = new FileStream(Path.Combine(stage, "package"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        byte[] buffer = new byte[81920];
        int count;
        while ((count = await input.ReadAsync(buffer, ct)) > 0)
        {
            if (file.Length + count > 512L * 1024 * 1024 || asset.Size > 0 && file.Length + count > asset.Size)
                throw new InvalidDataException(Labels.SizeExceeded);
            await file.WriteAsync(buffer.AsMemory(0, count), ct);
        }
        file.Position = 0;
        var digest = "sha256:" + Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
        if (!digest.Equals(asset.Digest, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Labels.HashFailed);
        file.Position = 0;
        if (asset.Name.EndsWith(".tar.gz", StringComparison.Ordinal))
        {
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var tar = new TarReader(gzip);
            while (await tar.GetNextEntryAsync(cancellationToken: ct) is { } entry)
                if (entry.Name == asset.Name[..^7] + "/AOSP" && entry.EntryType == TarEntryType.RegularFile)
                {
                    await entry.ExtractToFileAsync(Path.Combine(stage, "AOSP"), false, ct);
                    return;
                }
            throw new InvalidDataException(asset.Name);
        }
        using var zip = new ZipArchive(file);
        if (asset.Name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase) ||
            asset.Name.EndsWith("-win10-x64.zip", StringComparison.OrdinalIgnoreCase))
            (zip.GetEntry("AOSP.exe") ?? throw new InvalidDataException(asset.Name)).ExtractToFile(Path.Combine(stage, "AOSP.exe"));
        else
            zip.ExtractToDirectory(stage);
    }

    internal static void Swap(string target, string next, string previous, bool bundle, Action restart)
    {
        void Move(string a, string b) { if (bundle) Directory.Move(a, b); else File.Move(a, b); }
        Move(target, previous);
        try
        {
            Move(next, target);
            try { restart(); }
            catch { Move(target, next); throw; }
        }
        catch { Move(previous, target); throw; }
        Cleanup(previous);
    }

    private static void Cleanup(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // Windows holds the single-file executable open until exit. Pass paths as data only.
    private const string WindowsScript = """
        $ErrorActionPreference = 'Stop'
        $stage = $env:AOSP_STAGE
        $exe = $env:AOSP_TARGET
        $old = Join-Path $stage previous
        $next = Join-Path $stage AOSP.exe
        $parent = Get-Process -Id $env:AOSP_PARENT -ErrorAction SilentlyContinue
        if ($parent -and !$parent.WaitForExit(60000)) { exit 1 }
        try {
            [IO.File]::Replace($next, $exe, $old)
            try {
                $start = New-Object System.Diagnostics.ProcessStartInfo
                $start.FileName = $exe
                $start.WorkingDirectory = [IO.Path]::GetDirectoryName($exe)
                $start.UseShellExecute = $false
                $null = [Diagnostics.Process]::Start($start)
            }
            catch { [IO.File]::Replace($old, $exe, $next); throw }
            [IO.File]::Delete($old)
        } catch {
            if (!(Test-Path -LiteralPath $exe) -and (Test-Path -LiteralPath $old)) { [IO.File]::Move($old,$exe) }
            Add-Type -AssemblyName System.Windows.Forms
            [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'AOSP')
        } finally {
            if (!(Test-Path -LiteralPath $old)) { [IO.File]::Delete($next); [IO.File]::Delete((Join-Path $stage package)); [IO.Directory]::Delete($stage) }
        }
        """;

    private static void StartWindowsUpdate(string target, string stage)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            CreateNoWindow = true,
            ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", WindowsScript }
        };
        start.Environment["AOSP_STAGE"] = stage;
        start.Environment["AOSP_TARGET"] = target;
        start.Environment["AOSP_PARENT"] = Environment.ProcessId.ToString();
        using var helper = Process.Start(start) ?? throw new IOException(Labels.OpenFailed);
    }
}
