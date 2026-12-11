namespace SkyCD.Plugin.Metadata.Wikipedia.Exceptions;

public sealed class UnsupportedLookupException()
    : MetadataLookupException("The source cannot serve this request.", null);
