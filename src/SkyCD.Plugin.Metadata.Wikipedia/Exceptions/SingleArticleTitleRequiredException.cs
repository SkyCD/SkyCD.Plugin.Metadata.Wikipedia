namespace SkyCD.Plugin.Metadata.Wikipedia.Exceptions;

public sealed class SingleArticleTitleRequiredException()
    : MetadataLookupException("Provide a single Wikipedia article title.", null);
