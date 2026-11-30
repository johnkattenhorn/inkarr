using Inkarr.Domain.Settings;

namespace Inkarr.Infrastructure.Email;

public sealed record SmtpRuntimeConfig(string Password, SmtpSettings Settings);
