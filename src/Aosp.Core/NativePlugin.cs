using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Aosp.Core;

internal static class NativePlugin
{
    internal static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static bool Arm => RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    internal static string BinaryPath(string bundle)
    {
        string name = Path.GetFileNameWithoutExtension(bundle);
        if (OperatingSystem.IsMacOS()) return Path.Combine(bundle, "Contents", "MacOS", name);
        if (OperatingSystem.IsLinux())
            return Path.Combine(bundle, "Contents", Arm ? "aarch64-linux" : "x86_64-linux", name + ".so");
        string architecture = PluginFormat.AAX.Matches(bundle) ? "x64" : "x86_64-win";
        return Path.Combine(bundle, "Contents", architecture, bundle);
    }

    internal static bool IsModule(string bundle, string relative)
    {
        if (OperatingSystem.IsMacOS())
            return Path.GetDirectoryName(relative) == Path.Combine(bundle, "Contents", "MacOS");
        return string.Equals(relative, BinaryPath(bundle), PathComparison);
    }

    // Only inspect headers. Never load a downloaded module into the manager.
    internal static void Validate(Stream input)
    {
        if (RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64))
            throw new PlatformNotSupportedException();
        Span<byte> header = stackalloc byte[64];
        if (input.Length < header.Length) throw Invalid();
        input.ReadExactly(header);
        if (OperatingSystem.IsLinux())
        {
            if (!header.StartsWith("\u007fELF"u8) || header[4] != 2 || header[5] != 1 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header[16..]) != 3 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header[18..]) != (Arm ? 183 : 62)) throw Invalid();
            return;
        }

        uint cpu = Arm ? 0x0100000cu : 0x01000007u;
        uint magic = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (magic is 0xcafebabe or 0xcafebabf)
        {
            // Universal Mach-O files contain a big-endian table of architecture slices.
            int stride = magic == 0xcafebabe ? 20 : 32;
            uint count = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);
            if (count > 64 || input.Length < 8 + count * stride) throw Invalid();
            for (int i = 0; i < count; i++)
            {
                input.Position = 8 + i * stride;
                input.ReadExactly(header[..stride]);
                if (BinaryPrimitives.ReadUInt32BigEndian(header) != cpu) continue;
                long offset = stride == 20 ? BinaryPrimitives.ReadUInt32BigEndian(header[8..])
                    : BinaryPrimitives.ReadInt64BigEndian(header[8..]);
                if (offset < 8 + count * stride || offset > input.Length - 32) throw Invalid();
                input.Position = offset;
                input.ReadExactly(header[..32]);
                break;
            }
        }
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 0xfeedfacf ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != cpu ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[12..]) is not (6 or 8)) throw Invalid();
    }

    private static InvalidDataException Invalid() => new(Labels.Architecture);
}
