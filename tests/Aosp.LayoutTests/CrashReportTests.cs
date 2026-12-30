using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace Aosp.LayoutTests;

internal sealed class CrashReportTests : HttpMessageHandler
{
    private int calls;

    internal static async Task Run(string folder)
    {
        using var http = new HttpClient(new CrashReportTests());
        string file;
        try { throw new InvalidOperationException("private-path", new IOException("private-path")); }
        catch (Exception error) { file = CrashReports.Save(folder, error); }
        var local = File.ReadAllText(Path.ChangeExtension(file, ".log"));
        if (!local.StartsWith("AOSP Bugreport ") || !local.Contains("private-path"))
            throw new Exception("Incomplete local crash log");
        const string url = "https://example.invalid/";
        if (await CrashReports.SendAsync(http, url, file) || !File.Exists(file))
            throw new Exception("Failed webhook lost the pending summary");
        if (!await CrashReports.SendAsync(http, url, file) || File.Exists(file))
            throw new Exception("Accepted webhook was not acknowledged");
        Console.WriteLine("PASS AOSP Bugreport local log, redaction and retry");
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        var text = body.RootElement.GetProperty("content").GetProperty("text").GetString()!;
        if (!text.StartsWith("AOSP Bugreport ") || text.Contains("private-path") || text.Contains(".cs:") ||
            !text.Contains("InvalidOperationException") || !text.Contains("IOException") || !text.Contains("CrashReportTests"))
            throw new Exception("Invalid crash summary");
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(++calls == 1 ? """{"code":9499}""" : """{"code":0}""")
        };
    }
}
