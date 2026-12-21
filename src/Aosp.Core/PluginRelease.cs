namespace Aosp.Core;

public sealed record PluginRelease(string Version, string Url, bool Prerelease, ReleaseAsset? Asset, string? IconUrl);

public sealed record ReleaseAsset(string Name, string Url, long Size, string? Digest,
    PluginFormat Format = PluginFormat.VST3);
