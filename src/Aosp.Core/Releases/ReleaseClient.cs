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
    private sealed record Feed(string FirstTag, EntityTagHeaderValue? ETag, XElement[] Entries);
    private sealed record ApiRelease(string TagName, bool Draft, bool Prerelease, ApiAsset[] Assets, string? Body, string? Name);
    private sealed record ApiAsset(string Name, long Size, string? Digest, string? Label = null)
    {
        // Only validated GitLab links and pinned suite assets override the attachment URL.
        [JsonIgnore] public string? Download { get; init; }
    }
    private sealed record GitLabRelease(string TagName, bool UpcomingRelease, GitLabAssets Assets, string? Description);
    private sealed record GitLabAssets(GitLabLink[] Links);
    private sealed record GitLabLink(string Name, string Url);

    private readonly ConcurrentDictionary<string, Snapshot> cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private DateTimeOffset apiRetryAt;
    private readonly ConcurrentDictionary<string, (ApiAsset[] Assets, DateTimeOffset Fetched)> suiteTags = new();

    private string? AppPackageSuffix { get; init; }

    // Keep app packages out of plugin scoring and use a separate release cache.
    public static ReleaseClient ForAppUpdates(HttpClient http, string? runtimeIdentifier = null) =>
        new(http)
        {
            AppPackageSuffix = (runtimeIdentifier ?? RuntimeInformation.RuntimeIdentifier) switch
            {
                "win-x64" => "win-x64.zip",
                "win10-x64" => "win10-x64.zip",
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
            if (!ReleasePackage.IsPackage(name)) name = link.Name;
            assets.Add(new ApiAsset(name, 0, null, link.Name) { Download = uri.AbsoluteUri });
        }
        return Build(repo, current.TagName, current.TagName, false, assets, response.Headers.ETag, current.Description);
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
        var assets = await ResolveAssetsAsync(repo, latest.TagName, latest.Assets ?? [], latest.Body, ct);
        return Build(repo, first.TagName, latest.TagName, latest.Prerelease, assets, etag, latest.Name + "\n" + latest.Body);
    }

    private async Task<Feed?> ReadFeedAsync(Repository repo, EntityTagHeaderValue? etag, CancellationToken ct)
    {
        using var response = await GetAsync($"{repo.Url}/releases.atom", ct, etag);
        if (response.StatusCode == HttpStatusCode.NotModified && etag != null) return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var xml = await XDocument.LoadAsync(stream, LoadOptions.None, ct);
        XNamespace atom = "http://www.w3.org/2005/Atom";
        var entries = xml.Root?.Elements(atom + "entry").ToArray() ?? [];
        var link = entries.FirstOrDefault()?.Element(atom + "link")?.Attribute("href")?.Value;
        if (link == null) throw NoReleases();
        return new Feed(TagFromLink(link) ?? throw new XmlException(), response.Headers.ETag, entries);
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
        XNamespace atom = "http://www.w3.org/2005/Atom";
        var entry = feed.Entries.FirstOrDefault(e => TagFromLink(e.Element(atom + "link")?.Attribute("href")?.Value ?? "") == tag);
        var body = entry?.Element(atom + "content")?.Value;
        var assets = await ReadWebAssetsAsync(repo, tag, ct);
        var resolved = await ResolveAssetsAsync(repo, tag, assets, body, ct);
        return Build(repo, feed.FirstTag, tag, stable == null, resolved, feed.ETag, body);
    }

    private async Task<ApiAsset[]> ReadWebAssetsAsync(Repository repo, string tag, CancellationToken ct)
    {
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
        return assets.ToArray();
    }

    private async Task<ApiAsset[]> ResolveAssetsAsync(Repository repo, string tag, ApiAsset[] assets, string? body, CancellationToken ct)
    {
        if (JSonic.Product(repo) == null || assets.Any(a => ReleasePackage.IsPackage(a.Name)) || body == null)
            return assets;

        // The individual 0.8.5 releases link back to the matching suite tag. Never
        // download arbitrary links from Markdown or pick another plugin in that tag.
        var prefix = JSonic.ArchivePrefix(repo);
        string baseUrl = $"{JSonic.Suite.Url}/releases/download/{Uri.EscapeDataString(tag)}/";
        if (!body.Contains(baseUrl + prefix, StringComparison.OrdinalIgnoreCase)) return assets;
        // Members can pin different versions in the same library refresh.
        var cutoff = DateTimeOffset.UtcNow.AddHours(-1);
        if (!suiteTags.TryGetValue(tag, out var cached) || cached.Fetched <= cutoff)
        {
            foreach (var entry in suiteTags)
                if (entry.Value.Fetched <= cutoff) suiteTags.TryRemove(entry.Key, out _);
            var files = await ReadSuiteAssetsAsync(tag, ct);
            cached = (files, DateTimeOffset.UtcNow);
            suiteTags[tag] = cached;
        }
        return cached.Assets.Where(a => a.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(a => a with { Download = baseUrl + Uri.EscapeDataString(a.Name) })
            .Where(a => body.Contains(a.Download!, StringComparison.Ordinal)).ToArray();
    }

    private async Task<ApiAsset[]> ReadSuiteAssetsAsync(string tag, CancellationToken ct)
    {
        if (DateTimeOffset.UtcNow >= apiRetryAt)
        {
            try
            {
                using var response = await GetAsync($"https://api.github.com/repos/{JSonic.Suite.Key}/releases/tags/{Uri.EscapeDataString(tag)}", ct);
                response.EnsureSuccessStatusCode();
                var release = await response.Content.ReadFromJsonAsync<ApiRelease>(Json, ct);
                if (release is { Draft: false } && release.TagName == tag) return release.Assets ?? [];
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException) { /* Use public assets below. */ }
        }
        return await ReadWebAssetsAsync(JSonic.Suite, tag, ct);
    }

    private Snapshot Build(Repository repo, string firstTag, string tag, bool prerelease,
        IEnumerable<ApiAsset> assets, EntityTagHeaderValue? etag, string? description)
    {
        if (string.IsNullOrWhiteSpace(tag)) throw new JsonException();
        string encodedTag = Uri.EscapeDataString(tag);
        string page = repo.Host == "gitlab.com" ? $"{repo.Url}/-/releases/{encodedTag}" : $"{repo.Url}/releases/tag/{encodedTag}";
        string? icon = repo.Host == "github.com" ? $"https://github.com/{repo.Owner}.png?size=96" : null;
        ReleaseAsset Attachment(ApiAsset asset) => new(asset.Name,
            asset.Download ?? $"{repo.Url}/releases/download/{encodedTag}/{Uri.EscapeDataString(asset.Name)}",
            asset.Size, asset.Digest);

        if (AppPackageSuffix is { } suffix)
        {
            string expected = $"AOSP-v{tag.TrimStart('v', 'V')}-{suffix}";
            var package = suffix.Length == 0 ? null : assets.FirstOrDefault(a =>
                expected.Equals(a.Name, StringComparison.OrdinalIgnoreCase));
            var update = new PluginRelease(tag, page, prerelease, package == null ? null : Attachment(package), icon);
            return new Snapshot(update, firstTag, etag, DateTimeOffset.UtcNow);
        }

        var hint = ReleasePackage.DescriptionHint(description);
        var packages = assets.Where(a => ReleasePackage.IsPackage(a.Name))
            .Select(a => new ReleasePackage(Attachment(a), hint, a.Label)).ToArray();
        var platforms = packages.Aggregate(ReleasePlatform.Unknown, (result, package) => result | package.Platforms);
        // All selected formats must come from one release snapshot.
        ReleaseAsset? SelectAsset(PluginFormat target, bool manual = false)
        {
            var best = packages.Select(p => (p.Asset, Score: p.Score(target, ReleasePackage.Current, ReleasePackage.Arm, manual)))
                .Where(x => x.Score > 0).OrderByDescending(x => x.Score).FirstOrDefault().Asset;
            return best == null ? null : best with { Format = target };
        }
        var available = PluginFormats.Supported.ToDictionary(f => f, f => SelectAsset(f));
        var asset = available[format];
        var release = new PluginRelease(tag, page, prerelease, asset, icon)
        {
            Available = available,
            HasManualPackage = packages.Any(p => PluginFormats.Supported.Any(f =>
                p.Score(f, ReleasePackage.Current, ReleasePackage.Arm, manual: true) > 0)),
            Platforms = packages.Length == 0 ? hint.Platforms : platforms,
            DownloadOnly = asset == null ? SelectAsset(format, manual: true) : null
        };
        return new Snapshot(release, firstTag, etag, DateTimeOffset.UtcNow);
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
