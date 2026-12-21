using System.Net;
using System.Net.Http.Headers;
using Aosp.Core;

namespace Aosp.Tests;

public static class ReleaseTests
{
    private static readonly Repository Repo = Repository.Parse("user/plugin");

    public static async Task RunAsync()
    {
        foreach (string input in new[] { "user/plugin", " https://github.com/user/plugin.git/ ", "git@github.com:user/plugin.git", "https://github.com/user/plugin?tab=readme-ov-file" })
            Check(Repository.Parse(input) == Repo, $"Repository parse failed: {input}");
        Check(Repository.Parse("https://hachysu.github.io/iriscope/").Url == "https://github.com/hachysu/iriscope", "Iriscope mapping");
        foreach (string input in new[] { "", "/repo", "owner/..", "a/b/c", "owner/pr%2Fname", "http://github.com/a/b", "https://github.com.evil/a/b", "https://github.com/a/../b", "https://gitlab.com/a/b/-/issues", "git@server:user/plugin.git" })
        {
            try { Repository.Parse(input); }
            catch (FormatException) { continue; }
            throw new Exception($"Invalid repository accepted: {input}");
        }

        await SelectAssetAsync();
        await FormatsAsync();
        await PollAsync();
        await WebFallbackAsync(stable: true);
        await WebFallbackAsync(stable: false);
        await OtherForgesAsync();
        await NoReleasesAsync();
    }

    private static async Task OtherForgesAsync()
    {
        var gitlab = Repository.Parse("https://gitlab.com/group/team/plugin.git");
        var codeberg = Repository.Parse("git@codeberg.org:user/plugin.git");
        Check(gitlab.Key == "gitlab.com/group/team/plugin" && gitlab.Owner == "group/team", "Nested GitLab group");
        Check(codeberg.Url == "https://codeberg.org/user/plugin" && codeberg.Key != Repo.Key, "Host-qualified key");
        using var http = Client(
            request =>
            {
                Check(request.RequestUri?.AbsolutePath == "/api/v4/projects/group%2Fteam%2Fplugin/releases", "Encoded GitLab path");
                return Response("""
                    [{"tag_name":"v2","upcoming_release":true},
                     {"tag_name":"v1","assets":{"links":[
                        {"name":"Windows-x64.vst3","url":"https://other.invalid/Windows-x64.vst3"},
                        {"name":"Plugin","url":"https://gitlab.com/group/team/plugin/-/uploads/1234/Plugin.vst3"}
                     ]}}]
                    """);
            },
            _ => Response("""
                [{"tag_name":"v3","assets":[{"name":"portable-vst3.zip","size":2048}]}]
                """));
        var client = new ReleaseClient(http);
        var first = await client.GetLatestAsync(gitlab, default);
        Check(first is { Version: "v1", Asset.Name: "Plugin.vst3", Url: "https://gitlab.com/group/team/plugin/-/releases/v1" }, "GitLab asset");
        var second = await client.GetLatestAsync(codeberg, default);
        Check(second.Asset?.Url == "https://codeberg.org/user/plugin/releases/download/v3/portable-vst3.zip", "Codeberg asset");
    }

    private static async Task FormatsAsync()
    {
        foreach (var format in PluginFormats.Supported)
        {
            using var http = Client(_ => Response("""
                [{"tag_name":"v1","assets":[{"name":"Echo-AUv3.zip"},{"name":"Echo-VST3.zip"},
                  {"name":"Echo-CLAP.zip"},{"name":"Echo-AAX.zip"},{"name":"Echo-AU.zip"}]}]
                """));
            var release = await new ReleaseClient(http, format).GetLatestAsync(Repo, default);
            Check(release.Asset?.Name == $"Echo-{format}.zip" && release.Asset.Format == format,
                $"Expected {format} asset");
        }
        using var other = Client(_ => Response("""
            [{"tag_name":"v1","assets":[{"name":"Linux-VST3.zip"},{"name":"macOS-AU.zip"},
              {"name":"Windows-AAX.zip"},{"name":"Echo.vst3"}]}]
            """));
        var missing = await new ReleaseClient(other, PluginFormat.CLAP).GetLatestAsync(Repo, default);
        Check(missing.Asset == null, "Do not offer another format");
    }

    private static async Task SelectAssetAsync()
    {
        const string suite = """
            [
              {"tag_name":"dev","draft":true,"assets":[]},
              {"tag_name":"0.8.1","prerelease":true,"assets":[
                {"name":"Suite-Linux-VST3.zip"},
                {"name":"Suite-macOS-universal-VST3.zip"},
                {"name":"Suite-Windows-x86-VST3.zip"},
                {"name":"Suite-Windows-ARM64-VST3.zip"},
                {"name":"Suite-win64.zip"},
                {"name":"Suite-Windows-x64-VST3.zip","size":1303,"digest":"sha256:abc"}
              ]}
            ]
            """;
        using var http = Client(_ => Response(suite), _ => Response("""
            [{"tag_name":"v1.1","assets":[{"name":"Android-vst3.zip"},{"name":"src.zip"},{"name":"win64-CLAP.zip"},{"name":"manual.pdf"}]}]
            """));
        var client = new ReleaseClient(http);
        var release = await client.GetLatestAsync(Repo, default);
        string expected = OperatingSystem.IsWindows() ? "Suite-Windows-x64-VST3.zip"
            : OperatingSystem.IsMacOS() ? "Suite-macOS-universal-VST3.zip" : "Suite-Linux-VST3.zip";
        Check(release is { Version: "0.8.1", Prerelease: true } && release.Asset?.Name == expected, "Native archive");
        if (OperatingSystem.IsWindows()) Check(release.Asset is { Size: 1303, Digest: "sha256:abc" }, "Metadata");
        Check((await client.GetLatestAsync(Repository.Parse("other/plugin"), default)).Asset == null, "Unsupported assets");
    }

    private static async Task PollAsync()
    {
        using var http = Client(
            request =>
            {
                Check(request.RequestUri?.Host == "api.github.com" && request.Headers.UserAgent.Any(), "API request");
                return Response("""
                    [{"tag_name":"v2-beta","prerelease":true,"assets":[]},
                     {"tag_name":"v1","assets":[{"name":"Iriscope.clap"},{"name":"Iriscope.vst3","size":1024}]}]
                    """);
            },
            request =>
            {
                Check(request.RequestUri?.AbsolutePath == "/user/plugin/releases.atom", "Feed request");
                return Feed("v2-beta");
            },
            request =>
            {
                Check(request.Headers.IfNoneMatch.Single().Tag == "\"etag\"", "Conditional request");
                return new HttpResponseMessage(HttpStatusCode.NotModified);
            },
            _ => Feed("v2"),
            _ => Response("""[{"tag_name":"v2","assets":[{"name":"portable-vst3.zip"}]}]"""));
        var client = new ReleaseClient(http);
        for (int i = 0; i < 3; i++)
        {
            var release = await client.GetLatestAsync(Repo, default);
            Check(release is { Version: "v1", Prerelease: false, Asset.Url: "https://github.com/user/plugin/releases/download/v1/Iriscope.vst3" }, "Stable direct VST3");
        }
        Check((await client.GetLatestAsync(Repo, default)) is { Version: "v2", Asset: not null }, "Changed feed triggers new API lookup");
    }

    private static async Task WebFallbackAsync(bool stable)
    {
        string tag = stable ? "v1" : "v2-beta";
        string sha = "sha256:" + new string('b', 64);
        using var http = Client(
            _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
            _ => Feed("v2-beta"),
            _ => new HttpResponseMessage { RequestMessage = new HttpRequestMessage(HttpMethod.Get,
                Repo.Url + (stable ? "/releases/tag/v1" : "/releases")) },
            request =>
            {
                Check(request.RequestUri?.AbsolutePath == "/user/plugin/releases/expanded_assets/" + tag, "Expanded assets URL");
                return Response($"""
                    <li><a href="/user/plugin/archive/refs/tags/{tag}.zip">Source code</a></li>
                    <li><a href="/user/plugin/releases/download/{tag}/Manual.pdf"></a></li>
                    <li><a href="/user/plugin/releases/download/{tag}/My%20Plugin.vst3"></a><span>{sha}</span></li>
                    """);
            });
        var release = await new ReleaseClient(http).GetLatestAsync(Repo, default);
        Check(release.Version == tag && release.Prerelease != stable, "Resolve release without API quota");
        Check(release.Asset is { Name: "My Plugin.vst3", Size: 0 } && release.Asset.Digest == sha, "Web asset and digest");
    }

    private static async Task NoReleasesAsync()
    {
        using var http = Client(_ => Response("[]"));
        try { await new ReleaseClient(http).GetLatestAsync(Repo, default); }
        catch (InvalidOperationException error) when (error.Message.Contains("未发布")) { return; }
        throw new Exception("Missing release error");
    }

    private static HttpResponseMessage Feed(string tag)
    {
        var message = Response($"""
            <feed xmlns="http://www.w3.org/2005/Atom"><entry>
              <link href="https://github.com/user/plugin/releases/tag/{tag}"/>
            </entry></feed>
            """);
        message.Headers.ETag = new EntityTagHeaderValue("\"etag\"", true);
        return message;
    }

    private static HttpResponseMessage Response(string body) => new() { Content = new StringContent(body) };
    private static HttpClient Client(params Func<HttpRequestMessage, HttpResponseMessage>[] replies) => new(new Handler(replies));
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage>[] replies) : HttpMessageHandler
    {
        private int index;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(replies[index++](request));
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
