using Aosp.Core;

namespace Aosp.Tests;

internal static class MetadataTests
{
    public static Task RunAsync()
    {
        var repo = Repository.Parse("owner/plugin");
        var info = PluginMetadata.Parse(repo, """
            <meta property="og:description" content="Tape &amp; EQ - owner/plugin" />
            <meta property="og:image" content="https://repository-images.githubusercontent.com/123/art" />
            """);
        if (info.Description != "Tape & EQ" || info.Icon != "https://repository-images.githubusercontent.com/123/art")
            throw new Exception("Repository preview metadata");
        var empty = PluginMetadata.Parse(repo, """
            <meta property="og:description" content="Contribute to owner/plugin development by creating an account on GitHub." />
            <meta property="og:image" content="https://example.org/untrusted" />
            """);
        if (empty.Icon != null || empty.Description != null) throw new Exception("Expected offline fallback");
        return Task.CompletedTask;
    }
}
