# Wikipedia Metadata for SkyCD

Looks media entries up on Wikipedia through its public JSON APIs and returns title, summary and image facts to description generators.

In SkyCD 3, open **Options → Plugins → Browse**, search for **Wikipedia Metadata**, install the plugin, and restart SkyCD.

Enable the OpenSubtitles plugin for automatic catalog enrichment.

## Build and test

Install the .NET 10 SDK and configure the SkyCD GitHub Packages source with a credential that has `read:packages` access.
The integration tests use a pinned SkyCD host checkout. Set `SkyCDHostRoot` to use an existing checkout.

```sh
git clone https://github.com/SkyCD/SkyCD.git .host/SkyCD
git -C .host/SkyCD checkout 91c4afcf34687277b4826f325a18909990539798
dotnet test tests/SkyCD.Plugin.Metadata.Wikipedia.Tests/SkyCD.Plugin.Metadata.Wikipedia.Tests.csproj -c Release
dotnet pack src/SkyCD.Plugin.Metadata.Wikipedia/SkyCD.Plugin.Metadata.Wikipedia.csproj -c Release
```

## Releases

A version tag prefixed with `v` runs the shared plugin release checks and publishes the package.
GitHub Pages publishes the [marketplace manifest](https://skycd.github.io/SkyCD.Plugin.Metadata.Wikipedia/plugins.json)
and [NuGet feed](https://skycd.github.io/SkyCD.Plugin.Metadata.Wikipedia/index.json).

## License

[MIT](LICENSE)
