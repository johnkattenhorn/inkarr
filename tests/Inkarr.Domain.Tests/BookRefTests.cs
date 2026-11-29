using Inkarr.Domain.Books;

namespace Inkarr.Domain.Tests;

internal sealed class BookRefTests
{
    [Test]
    [Arguments("hc:427390")]
    [Arguments("ol:OL82563W")]
    [Arguments("gb:zyTCAlFPjgYC")]
    [Arguments("manual:abc123")]
    public async Task Valid_book_refs_are_accepted(string raw)
    {
        var parsed = BookRef.TryFrom(raw, out var value);

        await Assert.That(parsed).IsTrue();
        await Assert.That(value.Value).IsEqualTo(raw);
    }

    [Test]
    [Arguments("")]
    [Arguments("B0F74K757H")]
    [Arguments("hc:")]
    [Arguments("hc:../etc/passwd")]
    [Arguments("unknown:12345")]
    public async Task Malformed_or_unsupported_book_refs_are_rejected(string raw)
    {
        var parsed = BookRef.TryFrom(raw, out _);

        await Assert.That(parsed).IsFalse();
    }
}
