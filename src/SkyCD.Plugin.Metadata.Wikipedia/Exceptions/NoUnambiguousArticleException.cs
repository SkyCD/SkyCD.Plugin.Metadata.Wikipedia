namespace SkyCD.Plugin.Metadata.Wikipedia.Exceptions;

public sealed class NoUnambiguousArticleException(string? sourceUrl)
    : MetadataLookupException("No unambiguous Wikipedia article supplied metadata.", sourceUrl);
