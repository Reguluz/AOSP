using System.Runtime.InteropServices;

namespace Aosp.Tests;

internal static class Fixtures
{
    public static byte[] Binary()
    {
        string path = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "version.dll")
            : Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(),
                OperatingSystem.IsMacOS() ? "libhostpolicy.dylib" : "libhostpolicy.so");
        return File.ReadAllBytes(path);
    }

    public static string Bundle(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        if (OperatingSystem.IsMacOS()) return $"{name}/Contents/MacOS/{stem}";
        if (OperatingSystem.IsWindows()) return $"{name}/Contents/x86_64-win/{name}";
        var arch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "aarch64" : "x86_64";
        return $"{name}/Contents/{arch}-linux/{stem}.so";
    }
}
