using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Aosp.Core;

public sealed class ReleaseClient(HttpClient http, PluginFormat format = PluginFormat.VST3)
{
    private sealed record Snapshot(PluginRelease Release, string FirstTag, EntityTagHeaderValue? ETag, DateTimeOffset Fetched);
    private sealed record Feed(string FirstTag, EntityTagHeaderValue? ETag);
    private sealed record ApiRelease(string TagName, bool Draft, bool Prerelease, ApiAsset[] Assets);
    private sealed record ApiAsset(string Name, long Size, string? Digest)
    {
        // Only validated GitLab links override the canonical attachment URL.
        [JsonIgnore] public string? Download { get; init; }
    }
    private sealed record GitLabRelease(string TagName, bool UpcomingRelease, GitLabAssets Assets);
    private sealed record GitLabAssets(GitLabLink[] Links);
    private sealed record GitLabLink(string Name, string Url);

    private readonly ConcurrentDictionary<string, Snapshot> cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private DateTimeOffset apiRetryAt;

    private string? AppPackageSuffix { get; init; }

    // Keep app packages out of plugin scoring and use a separate release cache.
    public static ReleaseClient ForAppUpdates(HttpClient http, string? runtimeIdentifier = null) =>
        new(http)
        {
            AppPackageSuffix = (runtimeIdentifier ?? RuntimeInformation.RuntimeIdentifier) switch
            {
                "win-x64" => "win-x64.zip",
                "osx-x64" => "macos-x64.zip",
                "osx-arm64" => "macos-arm64.zip",
                "linux-x64" => "linux-x64.tar.gz",
                "linux-arm64" => "linux-arm64.tar.gz",
                _ => ""
            }
        };

    public async Task<PluginRelease> GetLatestAsync(Repository repo, CancellationToken cancellationToken)
    {
        if (AppPackageSuffix == null) format.RequireSupported();
        try
        {
            var snapshot = repo.Host switch
            {
                "github.com" => await CheckGitHubAsync(repo, cancellationToken),
                "gitlab.com" or "codeberg.org" => await CheckForgeAsync(repo, cancellationToken),
                _ => throw new FormatException(Labels.UnsupportedHost)
            };
            cache[repo.Key] = snapshot;
            return snapshot.Release;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException(Labels.NotFound, ex);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            throw new InvalidOperationException(Labels.RateLimit(repo.Host), ex);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(Labels.Network(repo.Host), ex);
        }
        catch (XmlException ex)
        {
            throw new InvalidOperationException(Labels.Feed, ex);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(Labels.ReleaseFailed(repo.Host), ex);
        }
    }

    private async Task<Snapshot> CheckForgeAsync(Repository repo, CancellationToken ct)
    {
        string path = $"{repo.Owner}/{repo.Name}";
        string url = repo.Host == "gitlab.com"
            ? $"https://gitlab.com/api/v4/projects/{Uri.EscapeDataString(path)}/releases?per_page=10"
            : $"https://codeberg.org/api/v1/repos/{path}/releases?limit=10";
        cache.TryGetValue(repo.Key, out var cached);
        using var response = await GetAsync(url, ct, cached?.ETag);
        if (cached != null && response.StatusCode == HttpStatusCode.NotModified) return cached;
        response.EnsureSuccessStatusCode();
        if (repo.Host == "codeberg.org")
            return await ReadReleasesAsync(repo, response.Content, response.Headers.ETag, ct);

        var releases = await response.Content.ReadFromJsonAsync<GitLabRelease[]>(Json, ct);
        var current = releases?.FirstOrDefault(r => !r.UpcomingRelease) ?? throw NoReleases();
        var assets = new List<ApiAsset>();
        // GitLab allows arbitrary external links. Only use HTTPS links hosted on GitLab.
        foreach (var link in current.Assets?.Links ?? [])
        {
            if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) || uri.Scheme != "https"
                || uri.Host != repo.Host || !uri.IsDefaultPort || uri.UserInfo.Length > 0) continue;
            string name = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
            if (!PluginFormats.Supported.Any(f => Score(name, f) > 0)) name = link.Name;
            assets.Add(new ApiAsset(name, 0, null) { Download = uri.AbsoluteUri });
        }
        return Build(repo, current.TagName, current.TagName, false, assets, response.Headers.ETag);
    }

    private async Task<Snapshot> CheckGitHubAsync(Repository repo, CancellationToken ct)
    {
        // Poll the public Atom feed to conserve the anonymous REST quota. Refresh metadata
        // hourly even if tags have not changed, e.g. a new binary attached to an existing tag.
        Feed? feed = null;
        if (cache.TryGetValue(repo.Key, out var cached) && DateTimeOffset.UtcNow - cached.Fetched < TimeSpan.FromHours(1))
        {
            try
            {
                feed = await ReadFeedAsync(repo, cached.ETag, ct);
                if (feed is null) return cached;
                if (feed.FirstTag == cached.FirstTag && (cached.ETag == null || cached.ETag.Equals(feed.ETag)))
                    return cached with { ETag = feed.ETag };
            }
            catch (Exception ex) when ((ex is HttpRequestException or XmlException) && DateTimeOffset.UtcNow >= apiRetryAt)
            {
                // Some networks allow api.github.com but block github.com.
            }
        }

        if (DateTimeOffset.UtcNow >= apiRetryAt)
        {
            try
            {
                using var response = await GetAsync($"https://api.github.com/repos/{repo.Key}/releases", ct);
                if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                    apiRetryAt = DateTimeOffset.UtcNow + (response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(15));
                response.EnsureSuccessStatusCode();
                return await ReadReleasesAsync(repo, response.Content, feed?.ETag, ct);
            }
            catch (Exception ex) when (ex is JsonException or HttpRequestException { StatusCode: not HttpStatusCode.NotFound })
            {
                // The public release pages are also available without the REST API.
            }
        }

        feed ??= await ReadFeedAsync(repo, null, ct) ?? throw NoReleases();
        return await ReadWebReleaseAsync(repo, feed, ct);
    }

    private async Task<Snapshot> ReadReleasesAsync(Repository repo, HttpContent content, EntityTagHeaderValue? etag, CancellationToken ct)
    {
        var releases = await content.ReadFromJsonAsync<ApiRelease[]>(Json, ct) ?? throw NoReleases();
        var first = releases.FirstOrDefault(r => !r.Draft) ?? throw NoReleases();
        var latest = releases.FirstOrDefault(r => !r.Draft && !r.Prerelease) ?? first;
        return Build(repo, first.TagName, latest.TagName, latest.Prerelease, latest.Assets ?? [], etag);
    }

    private async Task<Feed?> ReadFeedAsync(Repository repo, EntityTagHeaderValue? etag, CancellationToken ct)
    {
        using var response = await GetAsync($"{repo.Url}/releases.atom", ct, etag);
        if (response.StatusCode == HttpStatusCode.NotModified && etag != null) return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var xml = await XDocument.LoadAsync(stream, LoadOptions.None, ct);
        XNamespace atom = "http://www.w3.org/2005/Atom";
        var link = xml.Root?.Element(atom + "entry")?.Element(atom + "link")?.Attribute("href")?.Value;
        if (link == null) throw NoReleases();
        return new Feed(TagFromLink(link) ?? throw new XmlException(), response.Headers.ETag);
    }

    private static string? TagFromLink(string url)
    {
        const string marker = "/releases/tag/";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host != "github.com") return null;
        int index = uri.AbsolutePath.IndexOf(marker, StringComparison.Ordinal);
        return index < 0 ? null : Uri.UnescapeDataString(uri.AbsolutePath[(index + marker.Length)..]);
    }

    private async Task<Snapshot> ReadWebReleaseAsync(Repository repo, Feed feed, CancellationToken ct)
    {
        // GitHub redirects /latest to /tag/{stable}, or to /releases for prerelease-only projects.
        using var latest = await GetAsync($"{repo.Url}/releases/latest", ct, headersOnly: true);
        latest.EnsureSuccessStatusCode();
        string? stable = TagFromLink(latest.RequestMessage?.RequestUri?.AbsoluteUri ?? "");
        string tag = stable ?? feed.FirstTag;
        using var response = await GetAsync($"{repo.Url}/releases/expanded_assets/{Uri.EscapeDataString(tag)}", ct);
        response.EnsureSuccessStatusCode();
        string html = await response.Content.ReadAsStringAsync(ct);
        var assets = new List<ApiAsset>();
        foreach (var item in html.Split("</li>"))
        {
            var link = Regex.Match(item, @"href=""/[^""]+/releases/download/[^""]+/([^/""]+)""");
            if (!link.Success) continue;
            var name = Uri.UnescapeDataString(WebUtility.HtmlDecode(link.Groups[1].Value));
            var digest = Regex.Match(item, "sha256:[0-9a-fA-F]{64}");
            assets.Add(new ApiAsset(name, 0, digest.Success ? digest.Value : null));
        }
        return Build(repo, feed.FirstTag, tag, stable == null, assets, feed.ETag);
    }

    private Snapshot Build(Repository repo, string firstTag, string tag, bool prerelease,
        IEnumerable<ApiAsset> assets, EntityTagHeaderValue? etag)
    {
        if (string.IsNullOrWhiteSpace(tag)) throw new JsonException();
        string encodedTag = Uri.EscapeDataString(tag);
        ReleaseAsset? Attachment(ApiAsset? asset, PluginFormat target = PluginFormat.VST3) =>
            asset == null ? null : new ReleaseAsset(asset.Name,
                asset.Download ?? $"{repo.Url}/releases/download/{encodedTag}/{Uri.EscapeDataString(asset.Name)}",
                asset.Size, asset.Digest, target);

        string page = repo.Host == "gitlab.com" ? $"{repo.Url}/-/releases/{encodedTag}" : $"{repo.Url}/releases/tag/{encodedTag}";
        string? icon = repo.Host == "github.com" ? $"https://github.com/{repo.Owner}.png?size=96" : null;
        PluginRelease release;
        if (AppPackageSuffix is { } suffix)
        {
            string expected = $"AOSP-v{tag.TrimStart('v', 'V')}-{suffix}";
            var package = suffix.Length == 0 ? null : assets.FirstOrDefault(a =>
                expected.Equals(a.Name, StringComparison.OrdinalIgnoreCase));
            release = new PluginRelease(tag, page, prerelease, Attachment(package), icon);
        }
        else
        {
            // All selected formats must come from one release snapshot.
            ReleaseAsset? SelectAsset(PluginFormat target)
            {
                var best = assets.Select(a => (Asset: a, Score: Score(a.Name, target)))
                    .Where(x => x.Score > 0).OrderByDescending(x => x.Score).FirstOrDefault().Asset;
                return Attachment(best, target);
            }
            var available = PluginFormats.Supported.ToDictionary(f => f, SelectAsset);
            release = new PluginRelease(tag, page, prerelease, available[format], icon) { Available = available };
        }
        return new Snapshot(release, firstTag, etag, DateTimeOffset.UtcNow);
    }

    private static int Score(string file, PluginFormat format)
    {
        if (string.IsNullOrWhiteSpace(file)) return 0;
        string lower = file.ToLowerInvariant();
        bool direct = format.AllowsFile() && format.Matches(lower);
        if (!direct && !lower.EndsWith(".zip", StringComparison.Ordinal)) return 0;
        if (file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return 0;

        string stem = Path.GetFileNameWithoutExtension(lower).Replace("x86_64", "x64").Replace("x86-64", "x64");
        bool au = Regex.IsMatch(stem, @"(^|[._ +()-])(au(v?2)?|component|audiounits?)([._ +()-]|$)");
        bool explicitFormat = direct || format switch
        {
            PluginFormat.AU => au,
            PluginFormat.CLAP => stem.Contains("clap"),
            PluginFormat.AAX => stem.Contains("aax"),
            _ => stem.Contains("vst3")
        };
        if (!explicitFormat && (au || Regex.IsMatch(stem, "vst3|clap|aax|auv3|vst2|standalone|installer|setup"))) return 0;
        if (!OperatingSystem.IsWindows()) return NativePlugin.Score(stem, direct, explicitFormat);
        if (Regex.IsMatch(stem, @"macos|darwin|osx|linux|ubuntu|android|arm64|aarch64|win32|32bit|32-bit|x86|i686|(^|[._ -])(mac|arm|debug|pdb|symbols|src|source|sources)([._ -]|$)"))
            return 0;
        bool windows = Regex.IsMatch(stem, @"windows|win64|(^|[._ -])win([._ -]|$)");
        if (!explicitFormat && !windows) return 0;
        return (explicitFormat ? 8 : 0) + (windows ? 4 : 0) + (Regex.IsMatch(stem, @"x64|amd64|win64|64-?bit") ? 2 : 0) + (direct ? 1 : 0);
    }

    private async Task<HttpResponseMessage> GetAsync(string url, CancellationToken ct, EntityTagHeaderValue? etag = null, bool headersOnly = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (http.DefaultRequestHeaders.UserAgent.Count == 0) request.Headers.UserAgent.ParseAdd("AOSP/1.0");
        if (etag != null) request.Headers.IfNoneMatch.Add(etag);
        return await http.SendAsync(request, headersOnly ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead, ct);
    }

    private static InvalidOperationException NoReleases() => new(Labels.NoReleases);
}
