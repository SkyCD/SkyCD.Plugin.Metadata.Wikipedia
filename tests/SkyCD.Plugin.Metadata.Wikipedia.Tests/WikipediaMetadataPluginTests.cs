using SkyCD.Plugin.Metadata.Wikipedia.Exceptions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Scanning.Metadata.Gathering;
using SkyCD.Plugin.Runtime.Factories;
using SkyCD.Plugin.Metadata.Wikipedia.Parsing;
using Xunit;
using SkyCD.TestSupport;

namespace SkyCD.Plugin.Metadata.Wikipedia.Tests;

public class WikipediaMetadataPluginTests
{
    private static WikipediaMetadataPlugin Plugin(string body = "") =>
        new(new StubMetadataHttpClient(body), new RecordingTranslationService());

    [Theory]
    [InlineData("Series.S02E03.mkv", null)]
    [InlineData("Series.mkv", "123")]
    public async Task CatalogLookupSkipsEpisodeTitleSearch(string fileName, string? seriesId)
    {
        var http = new StubMetadataHttpClient("");
        var target = new MetadataGatheringInput { FileName = "Series.mkv" };
        var properties = OnlineMetadataTestRequest.VideoProperties();
        properties["FileName"] = fileName;
        if (seriesId is not null) properties["SeriesImdbId"] = seriesId;

        var result = await Assert.ThrowsAsync<UnsupportedLookupException>(() =>
            new WikipediaMetadataPlugin(http, new RecordingTranslationService()).GatherAsync(target, properties, CancellationToken.None));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("application/pdf", true)]
    [InlineData("audio/mpeg", false)]
    [InlineData("video/*", false)]
    [InlineData(null, true)]
    [InlineData(null, false)]
    public async Task GatherSkipsIneligibleFilesBeforeMakingRequests(string? contentType, bool direct)
    {
        var http = new StubMetadataHttpClient("");
        var target = direct ? new MetadataGatheringInput { Path = "https://en.wikipedia.org/wiki/Example_Film" } : new MetadataGatheringInput { FileName = "Example Film.mkv" };
        var properties = new Dictionary<string, object>();
        if (contentType is not null) properties["ContentType"] = contentType;

        var result = await Assert.ThrowsAsync<VideoMimeTypeRequiredException>(() =>
            new WikipediaMetadataPlugin(http, new RecordingTranslationService()).GatherAsync(target, properties, CancellationToken.None));
        Assert.Null(result.SourceUrl);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void SummaryExtractsDescriptionAsGenre()
    {
        var facts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        WikipediaPageParser.ParseSummary(OnlineMetadataFixtures.Read("wikipedia-summary.json"), facts);

        Assert.Equal("Example Film", facts["Title"]);
        Assert.Equal("1999 film", facts["Genre"]);
        Assert.Contains("feature directed by Jane Doe", facts["Plot"]);
    }

    [Theory]
    [InlineData("https://de.wikipedia.org/wiki/Der_Himmel_%C3%BCber_Berlin", "de")]
    [InlineData("https://de.m.wikipedia.org/wiki/Der_Himmel_%C3%BCber_Berlin#Handlung", "de")]
    [InlineData("https://zh-min-nan.wikipedia.org/wiki/Der_Himmel_%C3%BCber_Berlin", "zh-min-nan")]
    [InlineData("https://www.wikipedia.org/wiki/Der_Himmel_%C3%BCber_Berlin", "en")]
    public void ResolvesSummaryFromArticleUrl(string article, string edition)
    {
        var url = Plugin().ResolveUrl(new MetadataGatheringInput { Path = article });

        Assert.Equal($"https://{edition}.wikipedia.org/api/rest_v1/page/summary/Der%20Himmel%20%C3%BCber%20Berlin", url);
    }

    [Fact]
    public void CatalogTitleUsesConfiguredLanguage()
    {
        var url = Plugin().ResolveUrl(new MetadataGatheringInput(),
            new Dictionary<string, string> { ["Language"] = "LT", ["Title"] = "Example Film", ["FileName"] = "unrelated.mkv" });

        Assert.NotNull(url);
        Assert.StartsWith("https://lt.wikipedia.org/w/api.php", url);
        Assert.Contains("gapprefix=Example%20Film", url);
    }

    [Fact]
    public void EmptyRequestResolvesNothing()
    {
        Assert.Null(Plugin().ResolveUrl(new MetadataGatheringInput()));
    }

    [Fact]
    public async Task FetchReturnsFactsAndTheFetchedUrl()
    {
        var http = new StubMetadataHttpClient(OnlineMetadataFixtures.Read("wikipedia-summary.json"));
        var plugin = new WikipediaMetadataPlugin(http, new RecordingTranslationService());


        var properties = new Dictionary<string, object>();
        using var input = new MetadataGatheringInput { Path = "https://de.wikipedia.org/wiki/Example_Film", MimeType = "video/mp4" };
        var result = await plugin.GatherAsync(input, properties, CancellationToken.None);

        Assert.False(result.Skipped);
        Assert.Equal("wikipedia", result.SourceId);
        Assert.Equal(http.Requested.Single(), result.SourceUrl);
        Assert.Equal("https://de.wikipedia.org/api/rest_v1/page/summary/Example%20Film", result.SourceUrl);
        Assert.Equal("Example Film", Assert.IsType<string>(properties["Title"]));
    }

    [Theory]
    [InlineData("wikipedia-action.json", "Example Film", null)]
    [InlineData("wikipedia-action-missing.json", "Missing film", null)]
    [InlineData("wikipedia-action-disambiguation.json", "Example", null)]
    [InlineData("wikipedia-summary-disambiguation.json", null, "https://en.wikipedia.org/wiki/Example")]
    public async Task FetchMissingDisambiguationOrInsufficientArticlesReturnsFailure(string fixture, string? query, string? url)
    {
        var http = new StubMetadataHttpClient(OnlineMetadataFixtures.Read(fixture));
        IMetadataGathererCapability plugin = new WikipediaMetadataPlugin(http, new RecordingTranslationService());

        var properties = GenreProperties();
        var result = await Assert.ThrowsAsync<NoUnambiguousArticleException>(() =>
            plugin.GatherAsync((url is null ? new MetadataGatheringInput { FileName = query is null ? null : query + ".mkv" } : new MetadataGatheringInput { Path = url }), properties, CancellationToken.None));
        Assert.DoesNotContain("Title", properties.Keys);
        Assert.Equal(Assert.Single(http.Requested), result.SourceUrl);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public async Task FetchSelectsTheSameTitleWorkWithMatchingGenres()
    {
        var http = new StubMetadataHttpClient("""
            {"query":{"pages":{
                "1":{"title":"Example","pageprops":{"disambiguation":""},"extract":"Example is a horror film."},
                "2":{"title":"Example (1990 film)","extract":"Example is a 1990 romantic comedy film."},
                "3":{"title":"Example (1999 film)","extract":"Example is a 1999 supernatural horror film directed by Jane Doe.",
                     "thumbnail":{"source":"https://upload.wikimedia.org/wikipedia/en/example.png"}},
                "4":{"title":"Example Two","extract":"Example Two is a horror film."}
            }}}
            """);
        var properties = GenreProperties("Action|Horror");
        properties["FileName"] = "Example.mkv";
        var result = await new WikipediaMetadataPlugin(http, new RecordingTranslationService())
            .GatherAsync(new MetadataGatheringInput(), properties, CancellationToken.None);

        Assert.False(result.Skipped);
        Assert.Equal("Example (1999 film)", Assert.IsType<string>(properties["Title"]));
        Assert.Contains("directed by Jane Doe", Assert.IsType<string>(properties["Plot"]));
        Assert.EndsWith("/example.png", Assert.IsType<string>(properties["Image"]));
        Assert.EndsWith("/wiki/Example_%281999_film%29", result.SourceUrl);
        Assert.Single(http.Requested);
    }

    [Theory]
    [InlineData("Example is a romantic comedy film.", "Horror", null)]
    [InlineData("Example is a romantic drama film.", "Horror|Drama", null)]
    [InlineData("Example is a horror film festival.", "Horror", null)]
    [InlineData("Example is a horror novel adapted into a horror film.", "Horror", null)]
    [InlineData("Example is a film. Its protagonist enjoys horror novels.", "Horror", null)]
    [InlineData("Example is a horror television series.", "Horror", "Movie")]
    [InlineData("Example is a horror film.", "Horror", "Anime")]
    [InlineData("Example is a science-fiction television series.", "Sci-Fi", "TVSeries", true)]
    [InlineData("Example is a Japanese animated horror film.", "Horror", "Anime", true)]
    public async Task FetchRequiresGenreEvidenceAndCompatibleWorkType(string lead, string genre, string? type,
        bool succeeds = false)
    {
        var plugin = Plugin(System.Text.Json.JsonSerializer.Serialize(new
        {
            query = new { pages = new Dictionary<string, object> { ["1"] = new { title = "Example", extract = lead } } }
        }));
        var properties = GenreProperties(genre);
        if (type is not null) properties["Type"] = type;

        Task<MetadataGatheringResult> LookupAsync() =>
            plugin.GatherAsync(new MetadataGatheringInput { FileName = "Example.mkv" }, properties, CancellationToken.None);
        if (succeeds)
        {
            Assert.False((await LookupAsync()).Skipped);
        }
        else
        {
            await Assert.ThrowsAsync<NoUnambiguousArticleException>(LookupAsync);
            Assert.DoesNotContain("Title", properties.Keys);
        }
    }

    [Fact]
    public async Task FetchDefersWithoutRequestingWikipediaWhenCatalogGenresAreMissing()
    {
        var http = new StubMetadataHttpClient("");
        var result = await Assert.ThrowsAsync<MissingCatalogGenresException>(() =>
            new WikipediaMetadataPlugin(http, new RecordingTranslationService())
            .GatherAsync(new MetadataGatheringInput { FileName = "Example.mkv" }, OnlineMetadataTestRequest.VideoProperties(), CancellationToken.None));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task FetchDefersWhenCandidatesMayBeIncomplete()
    {
        var plugin = Plugin("""
            {"continue":{"gapcontinue":"Example_(2001_film)"},"query":{"pages":{
                "1":{"title":"Example (1999 film)","extract":"Example is a 1999 horror film."}
            }}}
            """);
        var properties = GenreProperties();
        var result = await Assert.ThrowsAsync<NoUnambiguousArticleException>(() =>
            plugin.GatherAsync(new MetadataGatheringInput { FileName = "Example.mkv" }, properties, CancellationToken.None));
        Assert.DoesNotContain("Title", properties.Keys);
    }

    private static IDictionary<string, object> GenreProperties(string genre = "Horror")
    {
        var properties = OnlineMetadataTestRequest.VideoProperties();
        properties["Genre"] = genre;
        return properties;
    }

    [Fact]
    public async Task FetchRejectsPipeDelimitedTitlesWithoutRequestingWikipedia()
    {
        var http = new StubMetadataHttpClient("{}");
        var result = await Assert.ThrowsAsync<SingleArticleTitleRequiredException>(() =>
            new WikipediaMetadataPlugin(http, new RecordingTranslationService())
            .GatherAsync(new MetadataGatheringInput(), new Dictionary<string, object>(OnlineMetadataTestRequest.VideoProperties()) { ["Title"] = "The Matrix|Alien (film)" }, CancellationToken.None));
        Assert.Contains("single Wikipedia article title", result.Message);
        Assert.Empty(http.Requested);
    }

    [Fact]
    public async Task FetchDefersWhenMoreThanOneCandidateQualifies()
    {
        var plugin = Plugin("""
            {"query":{"pages":{"1":{"title":"Example (1999 film)","extract":"Example is a 1999 horror film."},
                               "2":{"title":"Example (2001 film)","extract":"Example is a 2001 horror film."}}}}
            """);
        var properties = GenreProperties();
        var result = await Assert.ThrowsAsync<NoUnambiguousArticleException>(() =>
            plugin.GatherAsync(new MetadataGatheringInput { FileName = "Example.mkv" }, properties, CancellationToken.None));
        Assert.DoesNotContain("Title", properties.Keys);
    }

    [Fact]
    public async Task FetchWithoutALookupFailsWithoutFetching()
    {
        var http = new StubMetadataHttpClient("{}");
        var result = await Assert.ThrowsAsync<UnsupportedLookupException>(() =>
            new WikipediaMetadataPlugin(http, new RecordingTranslationService())
            .GatherAsync(new MetadataGatheringInput(), OnlineMetadataTestRequest.VideoProperties(), CancellationToken.None));
        Assert.Null(result.SourceUrl);
        Assert.Empty(http.Requested);
    }

    [Fact]
    public async Task FetchConvertsFetcherFailureIntoAResult()
    {
        var result = await Assert.ThrowsAsync<LookupRequestFailedException>(() =>
            new WikipediaMetadataPlugin(new StubMetadataHttpClient(_ => null!), new RecordingTranslationService())
            .GatherAsync(new MetadataGatheringInput { FileName = "Example Film.mkv" }, GenreProperties(), CancellationToken.None));
        Assert.Contains("HttpRequestException", result.Message);
    }

    [Fact]
    public async Task DiscoveredPluginFetchesThroughTheInjectedHttpClient()
    {
        var http = new StubMetadataHttpClient(OnlineMetadataFixtures.Read("wikipedia-summary.json"));
        var plugin = OnlineMetadataDiscovery.Discover<WikipediaMetadataPlugin>(http);
        using var cancellation = new CancellationTokenSource();
        var request = new MetadataGatheringInput { Path = "https://de.wikipedia.org/wiki/Example_Film" };

        var properties = OnlineMetadataTestRequest.VideoProperties();
        var result = await plugin.GatherAsync(request, properties, cancellation.Token);

        Assert.False(result.Skipped);
        Assert.Equal("Example Film", Assert.IsType<string>(properties["Title"]));
        var sent = Assert.Single(http.Requests);
        Assert.Equal("https://de.wikipedia.org/api/rest_v1/page/summary/Example%20Film", sent.Uri?.AbsoluteUri);
        Assert.Equal(System.Net.Http.HttpMethod.Get, sent.Method);
        Assert.Equal(TimeSpan.FromSeconds(1), sent.Interval);
        Assert.Equal(cancellation.Token, sent.Token);
    }

    [Fact]
    public void AssemblyIsDiscoveredAsAnOnlineMetadataSource()
    {
        var plugin = new DiscoveredPluginFactory().BuildFromAssembly(typeof(WikipediaMetadataPlugin).Assembly);

        Assert.Equal("skycd.metadata-wikipedia", plugin.Id);
        var capability = Assert.IsType<WikipediaMetadataPlugin>(
            Assert.Single(plugin.Capabilities.OfType<IMetadataGathererCapability>()));
        Assert.Equal("wikipedia", capability.SourceId);
        Assert.Contains("wikipedia.org", capability.KnownHosts);
    }
}
