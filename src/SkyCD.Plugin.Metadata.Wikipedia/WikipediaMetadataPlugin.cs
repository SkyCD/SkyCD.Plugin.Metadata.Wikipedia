using SkyCD.SDK.Localization;
using SkyCD.SDK.Networking;
using SkyCD.SDK.Database.Catalog.Properties;
using SkyCD.Plugin.Metadata.Wikipedia.Exceptions;
using System;
using System.Collections.Generic;
using System.Net.Http.Headers;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Scanning.Metadata.Gathering;
using SkyCD.Plugin.Metadata.Wikipedia.Parsing;

namespace SkyCD.Plugin.Metadata.Wikipedia;

/// <summary>
/// Looks media entries up on Wikipedia through its public JSON APIs, which avoid HTML scraping entirely. A
/// direct <c>/wiki/Title</c> URL is resolved to the REST summary; otherwise the action API looks the title
/// and its parenthetically qualified variants up and validates their plain-text lead sections.
/// </summary>
public sealed class WikipediaMetadataPlugin : IMetadataGathererCapability
{
    /// <summary>Stable source id shared with saved GenDesc settings and template variables.</summary>
    public const string SourceIdValue = "wikipedia";

    private static readonly string[] Hosts = ["wikipedia.org"];

    private static readonly Regex EpisodeFileName = new(
        @"^.+?[ ._-]+(?:S\d{1,3}E\d{1,4}|\d{1,3}x\d{1,4})(?:$|[ ._-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private readonly IHttpClientService http;

    public WikipediaMetadataPlugin(IHttpClientService http, ITranslationService registry)
    {
        this.http = http ?? throw new ArgumentNullException(nameof(http));
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterCatalog(new EmbeddedTranslationCatalog(typeof(WikipediaMetadataPlugin).Assembly,
            "SkyCD.Plugin.Metadata.Wikipedia.Translations."));
    }

    public string SourceId => SourceIdValue;

    public string DisplayName => "Wikipedia";

    public IReadOnlyList<string> KnownHosts => Hosts;

    internal string? ResolveUrl(MetadataGatheringInput input, IDictionary<string, string>? properties = null)
    {
        var language = properties?.TryGetValue("Language", out var requestedLanguage) == true
            ? requestedLanguage.Trim().ToLowerInvariant()
            : "en";
        if (language.Length == 0 || !language.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
            language = "en";
        if (MatchesHost(input.Path, Hosts))
        {
            var article = new Uri(input.Path!, UriKind.Absolute);
            var title = WikipediaTitleFromPath(article.AbsolutePath);
            if (!string.IsNullOrWhiteSpace(title))
            {
                var edition = article.Host.Split('.') switch
                {
                    [var code, "m", "wikipedia", "org"] => code,
                    [var code, "wikipedia", "org"] when code is not ("www" or "m") => code,
                    _ => language
                };
                return $"https://{edition}.wikipedia.org/api/rest_v1/page/summary/{Uri.EscapeDataString(title)}";
            }
        }
        if (properties?.TryGetValue("FileName", out var fileName) == true &&
            (EpisodeFileName.IsMatch(fileName) || properties.ContainsKey("SeriesImdbId")))
        {
            return null;
        }

        var query = ReadTitle(input, properties);
        if (!string.IsNullOrWhiteSpace(query) && !query.Contains('|'))
        {
            // Include the bare title and titles whose parenthetical qualifier starts after it.
            var title = query.Trim();
            return $"https://{language}.wikipedia.org/w/api.php?action=query&format=json&generator=allpages&gaplimit=20&gapfilterredir=nonredirects" +
                   $"&prop=extracts|pageimages|pageprops&ppprop=disambiguation&exintro&explaintext&exlimit=max&piprop=thumbnail&pithumbsize=640&gapprefix={Uri.EscapeDataString(title)}&gapto={Uri.EscapeDataString(title + " )")}";
        }
        return null;
    }

    public async Task<MetadataGatheringResult> GatherAsync(MetadataGatheringInput input, IDictionary<string, object> properties,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var mimeType = input.MimeType
                       ?? (properties.TryGetValue(KnownPropertyKeys.MimeType, out var publishedMime) ? publishedMime as string : null)
                       ?? (properties.TryGetValue("ContentType", out var legacyMime) ? legacyMime as string : null);
        if (!MediaTypeHeaderValue.TryParse(mimeType, out var contentType) ||
            contentType.MediaType is not { } mediaType ||
            !mediaType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ||
            mediaType.AsSpan("video/".Length).Contains('*'))
        {
            throw new VideoMimeTypeRequiredException();
        }

        var textProperties = properties.Where(pair => pair.Value is string)
            .ToDictionary(pair => pair.Key, pair => (string)pair.Value, StringComparer.OrdinalIgnoreCase);
        var url = ResolveUrl(input, textProperties);
        if (url is null)
            throw ReadTitle(input, textProperties)?.Contains('|') == true
                ? new SingleArticleTitleRequiredException()
                : new UnsupportedLookupException();

        var requestUri = new Uri(url);
        var direct = requestUri.AbsolutePath.StartsWith("/api/rest_v1/", StringComparison.Ordinal);
        var genres = WikipediaTitleMatch.ReadGenres(textProperties);
        if (!direct && genres.Count == 0)
            throw new MissingCatalogGenresException();

        try
        {
            var body = await http.GetStringAsync(requestUri, cancellationToken, TimeSpan.FromSeconds(1)).ConfigureAwait(false);
            var facts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (direct)
            {
                WikipediaPageParser.ParseSummary(body, facts);
            }
            else if (WikipediaPageParser.ParseMatch(body, ReadTitle(input, textProperties)!, genres, textProperties, facts) is { } title)
            {
                url = new Uri(requestUri, "/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_'))).AbsoluteUri;
            }
            if (facts.Count == 0)
                throw new NoUnambiguousArticleException(url);

            foreach (var (key, text) in facts)
                properties[key] = text;

            return MetadataGatheringResult.Success(SourceId, url);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is not MetadataLookupException)
        {
            throw new LookupRequestFailedException(url, exception);
        }
    }

    private static string? ReadTitle(MetadataGatheringInput input, IDictionary<string, string>? properties)
    {
        if (properties?.TryGetValue("Title", out var title) == true && !string.IsNullOrWhiteSpace(title))
            return title;

        var fileName = properties?.TryGetValue("FileName", out var name) == true ? name : input.FileName;
        return System.IO.Path.GetFileNameWithoutExtension(fileName);
    }

    private static string WikipediaTitleFromPath(string path)
    {
        var marker = "/wiki/";
        var index = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return string.Empty;
        var tail = path[(index + marker.Length)..];
        var hash = tail.IndexOf('#');
        if (hash >= 0) tail = tail[..hash];
        return Uri.UnescapeDataString(tail.Replace('_', ' ')).Trim();
    }

    private static bool MatchesHost(string? url, string[] hosts)
    {
        if (url is null || !Flurl.Url.IsValid(url)) return false;
        var parsed = new Uri(url);
        return (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps) &&
            hosts.Any(host => parsed.Host.Equals(host, StringComparison.OrdinalIgnoreCase) ||
                parsed.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));
    }
}
