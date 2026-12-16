[![License](https://img.shields.io/github/license/SkyCD/SkyCD.Plugin.Metadata.Wikipedia?style=flat-square)](LICENSE)
[![Latest release](https://img.shields.io/github/v/release/SkyCD/SkyCD.Plugin.Metadata.Wikipedia?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Wikipedia/releases)
[![Build status](https://img.shields.io/github/actions/workflow/status/SkyCD/SkyCD.Plugin.Metadata.Wikipedia/nuget.yml?branch=main&style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Wikipedia/actions/workflows/nuget.yml?branch=main)
[![Downloads](https://img.shields.io/github/downloads/SkyCD/SkyCD.Plugin.Metadata.Wikipedia/total?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Wikipedia/releases)
[![SkyCD v3.0+](https://img.shields.io/badge/SkyCD-v3.0%2B-blue?style=flat-square)](https://github.com/SkyCD/SkyCD/releases)

# Wikipedia Metadata

Fills in the details of your video files from [Wikipedia](https://www.wikipedia.org), the free online
encyclopedia. A cataloged film stored as `Blade Runner 2049.mp4` comes back with the article title, a
short plot summary and a poster picture saved on the catalog entry, so searching and description
templates work on real values instead of a file name. SkyCD reads the article through Wikipedia's
public data interface, the endpoint the site publishes so other programs can fetch article text,
instead of reading the web page. Nothing depends on the page layout, so a site redesign leaves the
lookup alone. Only the title you look up leaves your computer, as one request.

## What it needs

- The entry has to be a video file with a known file type, for example `video/mp4` or
  `video/x-matroska`. SkyCD records this while scanning a folder. Anything else is skipped and no
  request is made.
- The entry has to carry at least one value in its `Genre` property. Wikipedia title matching checks
  the genre words in the article's opening sentence against your genres, so with no genre stored the
  lookup stops before it reaches the network.
- Filling descriptions from online facts needs the [OpenSubtitles Video
  Lookup](https://github.com/SkyCD/SkyCD.Plugin.Metadata.OpenSubtitles) plugin enabled. That plugin
  identifies the video by its release hash first and hands SkyCD the series number when it finds one.
- Episode files are left alone. A file name carrying an episode marker such as `Show.S02E03.mkv`, or an
  entry that already stores a series number, skips the title search because one episode has no article
  of its own. A Wikipedia article address you supply is still read directly.

The plugin adds no window of its own. It answers the **Fill missing data** wizard and the description
pass, and it never contacts Wikipedia until one of them asks.

## Installation

### From the SkyCD marketplace (recommended)

1. Open SkyCD and go to **Options → Plugins**.
2. Search for "Wikipedia Metadata" in the marketplace and choose **Install**.
3. SkyCD activates the plugin; restart is not required.

Version 0.1.4 and newer need SkyCD 3.0.3 or newer.

### Manual installation

1. Download the latest `SkyCD.Plugin.Metadata.Wikipedia.<version>.nupkg` from the
   [releases page](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Wikipedia/releases).
2. A `.nupkg` file is a ZIP archive: extract it and copy `lib/net10.0/SkyCD.Plugin.Metadata.Wikipedia.dll`
   into a new folder under your SkyCD plugin folder (set under **Options → Plugins → Plugin folder**).
3. In **Options → Plugins**, rescan the plugin folder if SkyCD does not pick the plugin up.

Releases also feed the marketplace:
[plugins.json manifest](https://skycd.github.io/SkyCD.Plugin.Metadata.Wikipedia/plugins.json) and
[NuGet service index](https://skycd.github.io/SkyCD.Plugin.Metadata.Wikipedia/index.json).

## Usage

1. Add a folder of video files with **Add To List → From Folder**, or drop the folder onto the SkyCD
   window. Scanning reads what each file says about itself and makes no online request.
2. Select the files and choose **Fill missing data…**. The wizard opens and its **Fill data
   automatically** step asks every enabled metadata source for the fields that are still empty. The
   same facts feed the description pass, where [GenDesc](https://github.com/SkyCD/SkyCD.Plugin.Feature.GenDesc)
   renders them into your template.
3. The lookup starts from the entry's `Title` property, and uses the file name without its extension
   when there is none. A messy release name such as `[SubGroup] Blade.Runner.2049.2017.1080p` needs a
   clean `Title` first, for example `Blade Runner 2049`.
4. Wikipedia receives the title plus the variants that add a parenthetical qualifier, such as
   `Blade Runner 2049 (film)`, and returns the opening text of each candidate article. The plugin
   accepts a result only when exactly one article matches the title, its opening sentence describes a
   film or a series of the type your entry declares, and its genre words agree with yours.
5. SkyCD writes the accepted facts as ordinary catalog properties:

   - `Title`: the article title, for example `Blade Runner 2049`
   - `Plot`: the opening section of the article as plain text, cut off at 4000 characters
   - `Image`: the address of the article thumbnail picture
   - `Genre`: the one-line description Wikipedia gives the article, for example `2017 science fiction
     film`, filled only when SkyCD reads a Wikipedia article address directly

   A field Wikipedia leaves empty is not written, so a short list means the source had no value.
6. Read the result back in the entry properties. These keys are also the variables a description
   template can use, so GenDesc can render `{{ Title }}` and `{{ Plot }}` from what Wikipedia stored.

SkyCD asks the Wikipedia edition that matches its own interface language, so a SkyCD set to Lithuanian
queries `lt.wikipedia.org`. An article address you supply keeps the edition written in it, which means
`de.wikipedia.org/wiki/Example` is read from the German edition. Each request gives up after one
second, and a failed source contributes nothing and never blocks the other sources.

### When nothing happens

- The entry is not a video file, or its file type is unknown: it is skipped and no request is made.
- The file name looks like a single episode, or the entry already stores a series number: the title
  search is skipped and nothing is sent.
- The entry stores no `Genre` value: the lookup stops before it reaches the network.
- Several articles share the title, or the opening sentence describes a different kind of work or
  disagrees on genre: no article is accepted and the entry keeps the details it already had.
- Wikipedia is unreachable, slow or offline: only that file's lookup fails, the wizard reports how many
  files could not be updated, and the remaining fields are still offered for manual entry.

## Contributing

- Report bugs and request features through [GitHub Issues](https://github.com/SkyCD/SkyCD.Plugin.Metadata.Wikipedia/issues).
- To fix a bug or add a feature, fork the repository and open a pull request against `main`.
- Development setup: install the current .NET SDK (the version this repository pins is in `global.json`).
  The test project builds against a [SkyCD](https://github.com/SkyCD/SkyCD) checkout at `main` placed
  under `.host/SkyCD`, or point the MSBuild property `SkyCDHostRoot` at an existing checkout. Restore
  requires access to the SkyCD GitHub Packages feed configured in `NuGet.Config`.
- Build and test:
  `dotnet build src/SkyCD.Plugin.Metadata.Wikipedia/SkyCD.Plugin.Metadata.Wikipedia.csproj -c Release`
  and
  `dotnet test tests/SkyCD.Plugin.Metadata.Wikipedia.Tests/SkyCD.Plugin.Metadata.Wikipedia.Tests.csproj -c Release`.
  The test suite answers Wikipedia fixtures from files under `tests/`, so it needs no network.
- Releases: bump `<Version>` in the project file, merge, then tag the commit as `v<version>`. GitHub
  Actions packs the plugin, publishes it to GitHub Packages and attaches the `.nupkg` to the release.

## License

[MIT](LICENSE).