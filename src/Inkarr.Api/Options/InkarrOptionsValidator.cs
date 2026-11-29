using Microsoft.Extensions.Options;

namespace Inkarr.Api.Options;

[OptionsValidator]
internal sealed partial class InkarrOptionsValidator : IValidateOptions<InkarrOptions>;
