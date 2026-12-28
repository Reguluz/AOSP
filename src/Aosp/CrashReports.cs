using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Aosp;

internal static class CrashReports
{
    internal const string Marker = "AOSP Bugreport";
    internal static string Stage = "WPF initialization";
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AOSP", "CrashReports");
    private static int captured;

    [STAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception error) Capture(error);
        };
        if (args.FirstOrDefault() is not ("--install-elevated" or "--uninstall-elevated"))
            _ = Task.Run(() => UploadAsync(null));
        App.Main();
    }

    internal static void Capture(Exception error)
    {
        if (Interlocked.Exchange(ref captured, 1) != 0) return;
        try
        {
            var pending = Save(Folder, error);
            // The CLR can terminate immediately after the callback. Bound the final
            // attempt and leave the summary on disk for the next normal launch.
            Task.Run(() => UploadAsync(pending)).Wait(TimeSpan.FromSeconds(2));
        }
        catch { /* Preserve the original exception even if logging fails. */ }
    }

    internal static string Save(string folder, Exception error)
    {
        Directory.CreateDirectory(folder);
        var now = DateTime.UtcNow;
        var id = $"{now:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}";
        var path = Path.Combine(folder, id);
        var header = $"{Marker} {id}\nUTC {now:O} | AOSP {App.CurrentVersion} | Windows {Environment.OSVersion.Version} " +
                     $"| {RuntimeInformation.ProcessArchitecture} | {RuntimeInformation.FrameworkDescription} | {Stage}";
        File.WriteAllText(path + ".log", $"{header}\n{error}");

        // Build the network payload separately. Never forward exception messages,
        // arguments, source paths, subscription data or the full local log.
        if (Environment.GetEnvironmentVariable("AOSP_DISABLE_CRASH_UPLOAD") == "1")
            return path + ".pending";
        var report = new StringBuilder(header);
        Exception? cause = error;
        for (int i = 0; cause != null && i < 6; i++, cause = cause.InnerException)
        {
            report.Append($"\n{cause.GetType().FullName} 0x{cause.HResult:X8}");
            foreach (var frame in new StackTrace(cause, false).GetFrames().Take(10))
            {
                var method = frame.GetMethod();
                report.Append($"\n  {method?.DeclaringType?.FullName}.{method?.Name}");
            }
        }
        File.WriteAllText(path + ".pending", report.ToString(0, Math.Min(report.Length, 3500)));
        return path + ".pending";
    }

    private static async Task UploadAsync(string? pending)
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            if (pending == null)
            {
                foreach (var extension in new[] { "*.log", "*.pending" })
                    foreach (var file in Directory.GetFiles(Folder, extension).OrderDescending().Skip(20))
                        File.Delete(file);
            }
            if (Environment.GetEnvironmentVariable("AOSP_DISABLE_CRASH_UPLOAD") == "1") return;
            using var stream = typeof(CrashReports).Assembly.GetManifestResourceStream("Aosp.Webhook");
            if (stream == null) return;
            using var reader = new StreamReader(stream);
            var url = reader.ReadToEnd().Trim();
            if (!url.StartsWith("https://open.feishu.cn/open-apis/bot/v2/hook/", StringComparison.Ordinal)) return;
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
                { Timeout = TimeSpan.FromSeconds(5) };
            var files = pending == null
                ? Directory.GetFiles(Folder, "*.pending").OrderDescending().Take(5)
                : new[] { pending };
            foreach (var file in files)
                if (!await SendAsync(http, url, file)) break;
        }
        catch { /* Offline, timed out or inaccessible. Retry on the next launch. */ }
    }

    internal static async Task<bool> SendAsync(HttpClient http, string url, string file)
    {
        if (new FileInfo(file).Length > 16000) return true;
        string text = await File.ReadAllTextAsync(file);
        if (!text.StartsWith(Marker + " ", StringComparison.Ordinal)) return true;
        using var response = await http.PostAsJsonAsync(url, new { msg_type = "text", content = new { text } });
        if (!response.IsSuccessStatusCode) return false;
        using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (!result.RootElement.TryGetProperty("code", out var code) || code.GetInt32() != 0) return false;
        File.Delete(file);
        return true;
    }
}
