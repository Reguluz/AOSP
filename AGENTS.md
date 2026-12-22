# AOSP packaging

Use the GitHub Actions `Release` workflow in `.github/workflows/release.yml` to generate distribution packages. Local builds and tests are fine for development.

- For a build without publication, dispatch the workflow on the target branch. A push to a `test/**` branch also builds test artifacts.
- For a release, push the version commit and its matching `vX.Y.Z` tag. The tag triggers the Windows, macOS and Linux builds and publishes the archives and `SHA256SUMS.txt` on GitHub Releases.
- Check the run for the intended commit and verify the published files before sharing the release link.
