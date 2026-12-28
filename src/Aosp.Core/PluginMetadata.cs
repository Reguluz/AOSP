using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Aosp.Core;

internal sealed record PluginMetadata(string? Icon, string? Zh, string? En, string? Ja)
{
    private static readonly Dictionary<string, PluginMetadata> Catalog = Load();

    private static Dictionary<string, PluginMetadata> Load()
    {
        using var file = typeof(PluginMetadata).Assembly.GetManifestResourceStream("Aosp.Core.plugins.json")!;
        return new(JsonSerializer.Deserialize<Dictionary<string, PluginMetadata>>(file)!, StringComparer.OrdinalIgnoreCase);
    }

    public static PluginMetadata? Find(Repository repo) => Catalog.GetValueOrDefault(repo.Key);

    public string? Description => Labels.Language switch
    {
        Labels.Chinese => Zh ?? En,
        Labels.Japanese => Ja ?? En ?? Zh,
        _ => En ?? Zh
    };

    public static PluginMetadata Parse(Repository repo, string html)
    {
        string? Field(string key)
        {
            var match = Regex.Match(html, $"""<meta\s+property="og:{key}"\s+content="([^"]*)""",
                RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : null;
        }

        var description = Field("description");
        var suffix = " - " + repo.Key;
        if (description?.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) == true)
            description = description[..^suffix.Length].Trim();
        if (string.IsNullOrWhiteSpace(description) ||
            description.Contains("development by creating an account on GitHub", StringComparison.OrdinalIgnoreCase))
            description = null;
        var icon = Field("image");
        if (!Uri.TryCreate(icon, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || uri.Host is not ("opengraph.githubassets.com" or "repository-images.githubusercontent.com" or "avatars.githubusercontent.com"))
            icon = null;
        return new(icon, null, description, null);
    }

    public static async Task<PluginMetadata> FetchAsync(Repository repo, HttpClient http, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        using var response = await http.GetAsync(repo.Url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(4 * 1024 * 1024, deadline.Token);
        return Parse(repo, await response.Content.ReadAsStringAsync(deadline.Token));
    }
}
