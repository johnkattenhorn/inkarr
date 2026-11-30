namespace Inkarr.Features.Library;

public sealed record ResolvedLibraryFile(
    string FullPath,
    string FileName,
    string ContentType,
    string FormatLabel);
