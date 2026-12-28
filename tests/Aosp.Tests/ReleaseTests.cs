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
        MatchPlatforms();
        await ReleaseMetadataAsync();
        await LinkedSuiteAsync();
        await LinkedSuiteWebAsync();
        await FormatsAsync();
        await PollAsync();
        await WebFallbackAsync(stable: true);
        await WebFallbackAsync(stable: false);
        await OtherForgesAsync();
        await NoReleasesAsync();
    }

    private static void MatchPlatforms()
    {
        const ReleasePlatform win = ReleasePlatform.Win, mac = ReleasePlatform.Mac, linux = ReleasePlatform.Linux;
        static ReleasePackage File(string name) => new(new(name, "https://example.org/" + name, 0, null), default);
        var described = new ReleasePackage(new("Echo.vst3", "https://example.org/Echo.vst3", 0, null),
            ReleasePackage.DescriptionHint("Windows x64 only. Linux and Mac coming soon."));
        Check(described.Platforms == win && described.Score(PluginFormat.VST3, win, true) == 0, "Description architecture and planned ports");
        var files = new[]
        {
            "Echo-VST3.zip", "Echo-win32-vst3.zip", "Echo-windows-arm64-vst3.zip",
            "Echo-macos-universal-AU-VST3.zip", "Echo-linux-aarch64-VST3.zip", "Echo-linux-x86_64-vst3.zip",
            "Echo-Windows-x64-VST3.zip", "Echo-darwin-arm64-VST3.zip", "Echo-osx-intel-vst3.zip"
        }.Select(File).ToArray();
        string Select(ReleasePlatform os, bool arm, PluginFormat f = PluginFormat.VST3) =>
            files.MaxBy(p => p.Score(f, os, arm))!.Asset.Name;
        Check(Select(win, false) == "Echo-Windows-x64-VST3.zip" && Select(win, true) == "Echo-windows-arm64-vst3.zip", "Windows CPU");
        Check(Select(mac, true) == "Echo-darwin-arm64-VST3.zip" && Select(mac, false) == "Echo-osx-intel-vst3.zip", "Darwin CPU");
        Check(Select(mac, true, PluginFormat.AU) == "Echo-macos-universal-AU-VST3.zip", "Universal AU");
        Check(Select(linux, false) == "Echo-linux-x86_64-vst3.zip" && Select(linux, true) == "Echo-linux-aarch64-VST3.zip", "Linux CPU");
        Check(File("Echo-darwin-arm64.zip").Platforms == mac && File("Echo-Windows-CLAP.zip").Score(PluginFormat.CLAP, mac, false) == 0,
            "Darwin is not Windows");
        Check(File("Echo-Machine-VST3.zip").Platforms == ReleasePlatform.Unknown, "Unspecified target");
        Check(File("Echo-macOS-debug.zip").Platforms == ReleasePlatform.Unknown && File("Echo-linux-source.zip").Platforms == ReleasePlatform.Unknown,
            "Ignore debug and source archives");
        Check(File("Echo-linux-arm64.tar.gz").Score(PluginFormat.VST3, linux, true, manual: true) > 0 &&
            File("Echo-linux-arm64.tar.gz").Score(PluginFormat.VST3, linux, false, manual: true) == 0, "Native tar download");
        Check(File("Echo-Windows-setup.zip").Score(PluginFormat.VST3, win, false) == 0, "Do not install a setup archive as a plugin");
        Check(File("Echo-linux-vst3.zip").Score(PluginFormat.VST3, mac, false) == 0, "No cross-platform fallback");
    }

    private static async Task ReleaseMetadataAsync()
    {
        using var http = Client(
            _ => Response("""
                [{"tag_name":"v1","body":"Windows x64 only\nNot available yet: macOS / Linux builds","assets":[{"name":"Iriscope.vst3"}]}]
                """),
            _ => Response("""
                [{"tag_name":"v2","assets":[{"name":"Echo.dmg"},{"name":"Echo.msi"},{"name":"Echo-linux.tar.gz"},{"name":"source.zip"}]}]
                """),
            _ => Response("""
                [{"tag_name":"v3","assets":[{"name":"Echo.vst3","label":"Linux x86_64"},{"name":"Manual-Win.pdf"}]}]
                """));
        var client = new ReleaseClient(http);
        var raw = await client.GetLatestAsync(Repo, default);
        Check(raw.Platforms == ReleasePlatform.Win && (raw.Asset != null) == OperatingSystem.IsWindows(), "Use OS description on unlabelled files");
        var status = new PluginStatus(Repo) { LocalVersion = "0" };
        Check(status.AvailableHere == null, "Pending is not incompatible");
        status.Release = raw;
        Check(status.AvailableHere == OperatingSystem.IsWindows() && status.HasUpdate == OperatingSystem.IsWindows(),
            "Windows-only Iriscope belongs in the unavailable list elsewhere");
        status.Error = "offline";
        Check(status.AvailableHere == null && !status.HasUpdate, "Failed checks do not classify stale releases");
        status.Error = null;
        var installer = await client.GetLatestAsync(Repository.Parse("someone/installer"), default);
        status.Release = installer;
        Check(status.AvailableHere == true, "Manual installers are available on this device");
        Check(installer.Platforms == (ReleasePlatform.Win | ReleasePlatform.Mac | ReleasePlatform.Linux) && installer.Asset == null,
            "Show platforms even for download-only installers");
        Check(installer.DownloadOnly?.Name == (OperatingSystem.IsWindows() ? "Echo.msi" : OperatingSystem.IsMacOS() ? "Echo.dmg" : "Echo-linux.tar.gz"),
            "Native manual package");
        var label = await client.GetLatestAsync(Repository.Parse("someone/label"), default);
        status.Release = label;
        Check(status.AvailableHere == (OperatingSystem.IsLinux() && !ReleasePackage.Arm), "Honor CPU and platform");
        Check(label.Platforms == ReleasePlatform.Linux && (label.Asset != null) == (OperatingSystem.IsLinux() && !ReleasePackage.Arm),
            "Use asset label and ignore unrelated documents");
    }

    private static async Task LinkedSuiteAsync()
    {
        const string root = "https://github.com/javelinmaxx/J-SONIC-Processor-Suite/releases/download/0.8.5/";
        const string win = "J-Sonic-ANG-0.8.5-Windows-x64-VST3.zip";
        const string mac = "J-Sonic-ANG-0.8.5-macOS-universal-AU-VST3.zip";
        const string other = "J-Sonic-Tan-0.8.5-Linux-VST3.zip";
        using var http = Client(
            _ => Response($$"""[{"tag_name":"0.8.5","assets":[],"body":"[Mac]({{root}}{{mac}}) [Win]({{root}}{{win}}) [Other]({{root}}{{other}})"}]"""),
            req =>
            {
                Check(req.RequestUri!.AbsolutePath.EndsWith("/J-SONIC-Processor-Suite/releases/tags/0.8.5"), "Pinned release");
                return Response($$"""
                    {"tag_name":"0.8.5","assets":[{"name":"{{other}}"},{"name":"{{mac}}","size":5,"digest":"sha256:mac"},
                     {"name":"{{win}}","size":4,"digest":"sha256:win"},{"name":"J-Sonic-ANG-0.8.5-Linux-VST3.zip"}]}
                    """);
            },
            _ => Response($$"""[{"tag_name":"0.8.6","body":"[New]({{root.Replace("0.8.5", "0.8.6")}}J-Sonic-KuoStereo-Linux-VST3.zip)"}]"""),
            _ => Response("""{"tag_name":"0.8.6","assets":[{"name":"J-Sonic-KuoStereo-Linux-VST3.zip"}]}"""),
            _ => Response($$"""[{"tag_name":"0.8.5","body":"[Linux]({{root}}{{other}})"}]"""),
            _ => Response($$"""[{"tag_name":"0.9","body":"[Wrong version]({{root}}{{win}}) [Other](https://example.org/plugin.zip)"}]"""));
        var client = new ReleaseClient(http);
        var ang = await client.GetLatestAsync(Repository.Parse("javelinmaxx/J-SONIC-AngTuner"), default);
        Check(ang.Platforms == (ReleasePlatform.Win | ReleasePlatform.Mac) && ang.Url.Contains("J-SONIC-AngTuner"), "Only linked, matching packages");
        if (OperatingSystem.IsWindows()) Check(ang.Asset is { Size: 4, Digest: "sha256:win" } && ang.Asset.Url == root + win, "Suite Windows asset");
        if (OperatingSystem.IsMacOS()) Check(ang.Asset is { Size: 5, Digest: "sha256:mac" } && ang.Asset.Url == root + mac &&
            ang.Available![PluginFormat.AU]?.Url == ang.Asset.Url, "Suite shared AU asset");
        if (OperatingSystem.IsLinux()) Check(ang.Asset == null, "No Linux package for ANG");
        var stereo = await client.GetLatestAsync(Repository.Parse("javelinmaxx/J-SONIC-KuoStereo"), default);
        Check(stereo.Platforms == ReleasePlatform.Linux, "Resolve a second suite tag");
        var tan = await client.GetLatestAsync(Repository.Parse("javelinmaxx/J-SONIC-TanTransient"), default);
        Check(tan.Platforms == ReleasePlatform.Linux, "Shared suite metadata cached across repositories");
        var wrong = await client.GetLatestAsync(Repository.Parse("javelinmaxx/J-SONIC-KuoVelvet"), default);
        Check(wrong.Asset == null && wrong.DownloadOnly == null, "No cross-tag or arbitrary links");
    }

    private static async Task LinkedSuiteWebAsync()
    {
        var repo = Repository.Parse("javelinmaxx/J-SONIC-KuoStereo");
        const string path = "/javelinmaxx/J-SONIC-Processor-Suite/releases/download/v1/J-Sonic-KuoStereo-v1-Windows-VST3.zip";
        using var http = Client(
            _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
            _ => Response($"""
                <feed xmlns="http://www.w3.org/2005/Atom"><entry><link href="{repo.Url}/releases/tag/v1"/>
                <content>https://github.com{path}</content></entry></feed>
                """),
            _ => new HttpResponseMessage { RequestMessage = new HttpRequestMessage(HttpMethod.Get, repo.Url + "/releases/tag/v1") },
            _ => Response("<li>Source code</li>"),
            request =>
            {
                Check(request.RequestUri!.AbsolutePath.EndsWith("/J-SONIC-Processor-Suite/releases/expanded_assets/v1"), "Web suite metadata");
                return Response($"""<li><a href="{path}"></a></li>""");
            });
        var release = await new ReleaseClient(http).GetLatestAsync(repo, default);
        Check(release.Platforms == ReleasePlatform.Win && (!OperatingSystem.IsWindows() || release.Asset?.Url == "https://github.com" + path),
            "Resolve split release without REST quota");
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
