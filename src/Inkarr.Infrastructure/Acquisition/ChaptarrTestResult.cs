namespace Inkarr.Infrastructure.Acquisition;

public sealed record ChaptarrTestResult(
    string Version,
    IReadOnlyList<ChaptarrRootFolder> RootFolders,
    IReadOnlyList<ChaptarrOptionItem> QualityProfiles,
    IReadOnlyList<ChaptarrOptionItem> MetadataProfiles);
