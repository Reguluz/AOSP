using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace Aosp.Core;

internal sealed class PluginPackage
{
    private const long MaxExpandedSize = 2L * 1024 * 1024 * 1024;
    private static readonly StringComparer FileNames = StringComparer.OrdinalIgnoreCase;
    private readonly Dictionary<string, ZipArchiveEntry?> files = new(FileNames);
    private readonly Action checkCancellation;
    public string[] Names { get; }

    public PluginPackage(string name, ZipArchive? zip, PluginFormat format, Action checkCancellation)
    {
        format.RequireSupported();
        this.checkCancellation = checkCancellation;
        ValidateSegment(name);
        if (zip is null)
        {
            if (!format.AllowsFile() || !format.Matches(name))
                throw new InvalidDataException(Labels.BadPackage(format));
            files.Add(name, null);
            Names = [name];
            return;
        }

        // Only inspect outer packages. A module nested in another format is not a separate plugin.
        if (zip.Entries.Count > 20000) throw new InvalidDataException(Labels.TooManyFiles);
        var groups = new Dictionary<string, List<(string Relative, ZipArchiveEntry Entry)>>(FileNames);
        long remaining = MaxExpandedSize;
        foreach (var entry in zip.Entries)
        {
            checkCancellation();
            if (((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException(Labels.Links);
            var path = entry.FullName.Replace('/', '\\');
            if (path.EndsWith('\\')) continue;
            var parts = path.Split('\\').Where(p => p != ".").ToArray();
            if (parts.Contains("__MACOSX") || parts.LastOrDefault()?.StartsWith("._") == true) continue;
            foreach (var part in parts) ValidateSegment(part);
            var first = Array.FindIndex(parts, LibraryStore.IsPluginName);
            if (first < 0 || !format.Matches(parts[first])) continue;
            if (entry.Length > remaining) throw new InvalidDataException(Labels.ExpandedSize);
            remaining -= entry.Length;
            string origin = Path.Combine(parts[..(first + 1)]);
            if (!groups.TryGetValue(origin, out var group)) groups.Add(origin, group = []);
            group.Add((Path.Combine(parts[first..]), entry));
        }

        var names = new HashSet<string>(FileNames);
        foreach (var (origin, entries) in groups)
        {
            var root = Path.GetFileName(origin);
            bool standalone = format.AllowsFile() && entries.Any(e => FileNames.Equals(e.Relative, root));
            bool bundle = (format != PluginFormat.CLAP || OperatingSystem.IsMacOS()) &&
                entries.Any(e => NativePlugin.IsModule(root, e.Relative));
            if (!standalone && !bundle) continue;
            if (!names.Add(root)) throw new InvalidDataException(Labels.DuplicatePlugin(root));
            foreach (var (relative, entry) in entries)
                if (!files.TryAdd(relative, entry)) throw new InvalidDataException(Labels.DuplicateFiles);
        }
        if (names.Count == 0) throw new InvalidDataException(Labels.NoCompatible(format));
        Names = names.ToArray();
    }

    private static void ValidateSegment(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment) || segment.Contains(':') || segment.Contains('\\') || segment.Length > 255 || segment.EndsWith('.') ||
            segment.EndsWith(' ') || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            Regex.IsMatch(segment, @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidDataException(Labels.UnsafeName);
    }

    private void Extract(string staging, Stream raw)
    {
        byte[] buffer = new byte[81920];
        foreach (var (relative, entry) in files)
        {
            var path = Path.Combine(staging, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var compressed = entry?.Open();
            var source = compressed ?? raw;
            long left = entry?.Length ?? raw.Length;
            while (left > 0)
            {
                checkCancellation();
                int count = source.Read(buffer, 0, (int)Math.Min(left, buffer.Length));
                if (count == 0) throw new InvalidDataException(Labels.IncompleteFile);
                output.Write(buffer, 0, count);
                left -= count;
            }
            if (source.ReadByte() != -1) throw new InvalidDataException(Labels.BadLength);
        }
        foreach (var name in Names)
        {
            checkCancellation();
            var binary = PluginVersion.FindBinary(staging, name)
                ?? throw new InvalidDataException(Labels.Module(name));
            using var stream = binary.OpenRead();
            if (!OperatingSystem.IsWindows())
            {
                NativePlugin.Validate(stream);
                File.SetUnixFileMode(stream.Name, File.GetUnixFileMode(stream.Name) | UnixFileMode.UserExecute);
                continue;
            }
            using var pe = new PEReader(stream);
            try
            {
                if (pe.PEHeaders.CoffHeader.Machine != Machine.Amd64 || !pe.PEHeaders.IsDll)
                    throw new BadImageFormatException();
            }
            catch (BadImageFormatException e)
            {
                throw new InvalidDataException(Labels.InvalidWindows(name), e);
            }
        }
    }

    public void InstallTo(string directory, Stream raw)
    {
        // Stage on the target volume so each rename is atomic, even with Downloads on another drive.
        var transaction = Path.Combine(directory, ".aosp-" + Guid.NewGuid().ToString("N"));
        var staging = Path.Combine(transaction, "new");
        var backup = Path.Combine(transaction, "old");
        Directory.CreateDirectory(transaction);
        bool keepBackup = false;
        var undo = new Stack<(string Source, string Target)>();
        try
        {
            Directory.CreateDirectory(backup);
            Extract(staging, raw);
            foreach (var name in Names)
            {
                checkCancellation();
                var target = Path.Combine(directory, name);
                if (Path.Exists(target))
                {
                    CheckExisting(target);
                    var saved = Path.Combine(backup, name);
                    Move(target, saved);
                    undo.Push((saved, target));
                }
                checkCancellation();
                var staged = Path.Combine(staging, name);
                Move(staged, target);
                undo.Push((target, staged));
            }
            checkCancellation();
        }
        catch
        {
            try
            {
                foreach (var (from, to) in undo) Move(from, to);
            }
            catch (Exception e)
            {
                keepBackup = true;
                throw new IOException(Labels.Backup(backup), e);
            }
            throw;
        }
        finally
        {
            if (!keepBackup) Directory.Delete(transaction, recursive: true);
        }
    }

    private static void Move(string source, string target)
    {
        if (Directory.Exists(source)) Directory.Move(source, target);
        else File.Move(source, target);
    }

    private void CheckExisting(string path)
    {
        if (Directory.Exists(path) && !Directory.Exists(Path.Combine(path, "Contents")))
            throw new IOException(Labels.Conflict(path));
        var pending = new Stack<string>();
        pending.Push(path);
        while (pending.TryPop(out var item))
        {
            checkCancellation();
            var attributes = File.GetAttributes(item);
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(Labels.LinkConflict(item));
            if (attributes.HasFlag(FileAttributes.Directory))
            {
                foreach (var child in Directory.EnumerateFileSystemEntries(item)) pending.Push(child);
                continue;
            }
            try
            {
                using var check = File.Open(item, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException e)
            {
                throw new IOException(Labels.InUse(path), e);
            }
        }
    }
}
