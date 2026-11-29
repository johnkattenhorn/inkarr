using System.Text.RegularExpressions;
using Vogen;

namespace Inkarr.Domain.Books;

[ValueObject<string>]
public readonly partial struct BookRef
{
    private static string NormalizeInput(string input) => input.Trim();

    private static Validation Validate(string value) =>
        Pattern().IsMatch(value)
            ? Validation.Ok
            : Validation.Invalid("BookRef must use prefix hc:, ol:, gb:, or manual: followed by an identifier.");

    [GeneratedRegex(@"^(hc|ol|gb|manual):[A-Za-z0-9_-]{1,64}$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex Pattern();
}
