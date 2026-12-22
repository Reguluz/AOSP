using System.Xml.Linq;
using Microsoft.Win32;

namespace Aosp.Core;

// Read the actual per-user login entry. Merely loading settings never enables startup.
public static class LoginStartup
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Label = "com.reguluz.aosp.login";
    private static string Executable => Environment.ProcessPath ?? throw new InvalidOperationException(Labels.FileFailed);
    private static string WindowsCommand => $"\"{Executable}\" --background";
    private static string EntryPath
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS()) return Path.Combine(home, "Library", "LaunchAgents", Label + ".plist");
            if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
            var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrEmpty(config) || !Path.IsPathFullyQualified(config)) config = Path.Combine(home, ".config");
            return Path.Combine(config, "autostart", "io.github.reguluz.aosp.desktop");
        }
    }

    public static bool Enabled
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Registry.CurrentUser.OpenSubKey(Run);
                return string.Equals(key?.GetValue("AOSP") as string, WindowsCommand, StringComparison.OrdinalIgnoreCase);
            }
            var path = EntryPath;
            if (!File.Exists(path)) return false;
            if (OperatingSystem.IsMacOS()) return true;
            return !File.ReadLines(path).Any(line => line.Trim() is "Hidden=true" or "X-GNOME-Autostart-enabled=false");
        }
        set
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Registry.CurrentUser.CreateSubKey(Run);
                if (value) key.SetValue("AOSP", WindowsCommand);
                else key.DeleteValue("AOSP", false);
                return;
            }
            var path = EntryPath;
            if (!value) { File.Delete(path); return; }
            WriteEntry(path, Executable, OperatingSystem.IsMacOS());
        }
    }

    internal static void WriteEntry(string path, string executable, bool mac)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (mac)
            {
                var plist = new XDocument(new XElement("plist", new XAttribute("version", "1.0"),
                    new XElement("dict", new XElement("key", "Label"), new XElement("string", Label),
                        new XElement("key", "ProgramArguments"), new XElement("array",
                            new XElement("string", executable), new XElement("string", "--background")),
                        new XElement("key", "RunAtLoad"), new XElement("true"))));
                plist.Save(temporary);
            }
            else
            {
                // Desktop entries decode string escapes first, then Exec quoting and field codes.
                if (executable.IndexOfAny(['\r', '\n', '=']) >= 0) throw new ArgumentException(Labels.InvalidPath);
                string escaped = executable.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "\\$")
                    .Replace("`", "\\`").Replace("%", "%%").Replace("\\", "\\\\");
                File.WriteAllText(temporary, "[Desktop Entry]\nType=Application\nName=AOSP\n" +
                    $"Exec=\"{escaped}\"\nTerminal=false\n");
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
