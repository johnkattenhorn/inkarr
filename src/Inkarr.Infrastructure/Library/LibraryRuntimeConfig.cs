using Inkarr.Domain.Settings;

namespace Inkarr.Infrastructure.Library;

public sealed record LibraryRuntimeConfig(
    string ApiKey,
    string LibraryDirectory,
    LibrarySettings Settings);
