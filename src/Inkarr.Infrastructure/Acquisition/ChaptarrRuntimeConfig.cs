using Inkarr.Domain.Settings;

namespace Inkarr.Infrastructure.Acquisition;

public sealed record ChaptarrRuntimeConfig(string ApiKey, ChaptarrSettings Settings);
