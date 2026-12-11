namespace SkyCD.Plugin.Metadata.Wikipedia.Exceptions;

public sealed class MissingCatalogGenresException()
    : MetadataLookupException("Wikipedia title matching requires catalog genres.", null);
