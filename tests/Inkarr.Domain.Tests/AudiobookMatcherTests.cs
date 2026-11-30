using Inkarr.Domain.Books;
using Inkarr.Domain.Settings;

namespace Inkarr.Domain.Tests;

internal sealed class AudiobookMatcherTests
{
    [Test]
    public async Task PickBestMatch_prefers_exact_unabridged_and_available_edition()
    {
        var candidates = new[]
        {
            new AudiobookCandidate("B000000001", "Dune (Abridged)", ["Frank Herbert"], ["Narrator A"], 300, true, null, null, null, null),
            new AudiobookCandidate("B000000002", "Dune", ["Frank Herbert"], ["Scott Brick"], 1262, false, null, "available", "abs-1", null),
            new AudiobookCandidate("B000000003", "Dune", ["Other Author"], ["Narrator C"], 1200, false, null, null, null, null),
        };

        var match = AudiobookMatcher.PickBestMatch("Dune: Deluxe Edition", "Frank Herbert", candidates);

        await Assert.That(match).IsNotNull();
        await Assert.That(match!.Asin).IsEqualTo("B000000002");
    }

    [Test]
    public async Task PickBestMatch_rejects_same_title_with_different_author()
    {
        var candidates = new[]
        {
            new AudiobookCandidate("B000000010", "The Guide", ["Someone Else"], ["Narrator"], 500, false, null, null, null, null),
        };

        var match = AudiobookMatcher.PickBestMatch("The Guide", "Douglas Adams", candidates);

        await Assert.That(match).IsNull();
    }

    [Test]
    public async Task PickBestMatch_matches_subtitle_and_leading_article_variants()
    {
        var candidates = new[]
        {
            new AudiobookCandidate("B002V5D123", "Hitchhiker's Guide to the Galaxy", ["Douglas Adams"], ["Stephen Fry"], 351, false, null, null, null, null),
        };

        var match = AudiobookMatcher.PickBestMatch("The Hitchhiker's Guide to the Galaxy", "Douglas Adams", candidates);

        await Assert.That(match).IsNotNull();
        await Assert.That(match!.Asin).IsEqualTo("B002V5D123");
    }

    [Test]
    public async Task SpokarrSettings_validates_urls_and_username_when_enabled()
    {
        var now = DateTimeOffset.UtcNow;
        var settings = SpokarrSettings.CreateDefault(now);

        var badUrl = settings.Update(true, "ftp://spokarr", "", "john", null, true, now);
        await Assert.That(badUrl.IsError).IsTrue();

        var missingUser = settings.Update(true, "http://spokarr:5057", "", "  ", null, true, now);
        await Assert.That(missingUser.IsError).IsTrue();

        var badPublic = settings.Update(true, "http://spokarr:5057", "not-a-url", "john", "enc", true, now);
        await Assert.That(badPublic.IsError).IsTrue();

        var ok = settings.Update(true, "http://spokarr:5057/", "https://spokarr.khn.family/", "john", "enc", false, now);
        await Assert.That(ok.IsError).IsFalse();
        await Assert.That(settings.ServerAddress).IsEqualTo("http://spokarr:5057");
        await Assert.That(settings.EffectivePublicAddress()).IsEqualTo("https://spokarr.khn.family");
        await Assert.That(settings.AllowMemberRequests).IsFalse();

        var badWhenDisabled = settings.Update(false, "file:///etc/passwd", "", "", null, true, now);
        await Assert.That(badWhenDisabled.IsError).IsTrue();
    }

    [Test]
    public async Task PickBestMatch_exact_title_always_beats_available_sequel_prefix()
    {
        var candidates = new[]
        {
            new AudiobookCandidate("B000000091", "Dune Messiah", ["Frank Herbert"], ["Scott Brick"], 540, false, null, "available", "abs-9", null),
            new AudiobookCandidate("B000000092", "Dune", ["Frank Herbert"], ["Narrator"], 1200, true, null, null, null, null),
        };

        var match = AudiobookMatcher.PickBestMatch("Dune", "Frank Herbert", candidates);

        await Assert.That(match).IsNotNull();
        await Assert.That(match!.Asin).IsEqualTo("B000000092");
    }
}
