# AOSP packaging

Use the GitHub Actions `Release` workflow in `.github/workflows/release.yml` to generate distribution packages. Local builds and tests are fine for development.

- For a build without publication, dispatch the workflow on the target branch. A push to a `test/**` branch also builds test artifacts.
- For a release, push the version commit and its matching `vX.Y.Z` tag. The tag triggers the Windows, macOS and Linux builds and publishes the archives and `SHA256SUMS.txt` on GitHub Releases.
- Check the run for the intended commit and verify the published files before sharing the release link.

## Plugin catalog maintenance

- On a requested catalog refresh, inspect each subscription's recursive repository tree, README, asset notes, website and any parent suite. Check usage notes and distinguish plugin artwork from dependency and documentation icons.
- Use a genuine plugin icon or standalone brand mark. Check repository assets first, then the official website and README. Never use screenshots, product covers, banners or social cards as catalog icons. Keep existing official marks intact and check the intended background.
- If a plugin has no suitable icon, first understand its signal processing or instrument design from the README and manual. Draw an original square symbol for that function using the plugin's own UI palette. Screenshots are for color and functional reference only. Record the artwork source separately from the palette reference in plugins.json.
- Verify localized descriptions against the plugin README or manual. Preserve the automatic GitHub fallback for unconfigured subscriptions. Check the icons at 44 and 60 pixels and test both desktop clients.
