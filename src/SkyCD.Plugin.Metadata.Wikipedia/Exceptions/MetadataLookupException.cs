using System;

namespace SkyCD.Plugin.Metadata.Wikipedia.Exceptions;

public abstract class MetadataLookupException(string message, string? sourceUrl, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string? SourceUrl { get; } = sourceUrl;
}
