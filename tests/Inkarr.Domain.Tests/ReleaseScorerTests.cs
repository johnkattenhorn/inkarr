using CsCheck;
using Inkarr.Domain.Books;
using Inkarr.Domain.Scoring;

namespace Inkarr.Domain.Tests;

internal sealed class ReleaseScorerTests
{
    [Test]
    public async Task Matching_epub_scores_above_threshold_and_allows_autopick()
    {
        var target = new ReleaseTarget("Project Hail Mary", ["Andy Weir"], "english", EbookFormat.Epub);
        var candidate = new ReleaseCandidate(
            "Andy Weir - Project Hail Mary (English) [EPUB]",
            SizeBytes: 2_400_000,
            Protocol: "usenet",
            Seeders: null);

        var score = ReleaseScorer.Score(target, candidate);

        await Assert.That(score.AutoPickAllowed).IsTrue();
        await Assert.That(score.Score).IsGreaterThanOrEqualTo(80);
        await Assert.That(score.PositiveSignals).Contains("epub");
        await Assert.That(score.PositiveSignals).Contains("author");
    }

    [Test]
    public async Task Audiobook_releases_are_blocked_from_autopick()
    {
        var target = new ReleaseTarget("Project Hail Mary", ["Andy Weir"], "english", EbookFormat.Epub);
        var candidate = new ReleaseCandidate(
            "Project Hail Mary - Andy Weir [M4B Audiobook Unabridged]",
            SizeBytes: 450_000_000,
            Protocol: "usenet",
            Seeders: null);

        var score = ReleaseScorer.Score(target, candidate);

        await Assert.That(score.AutoPickAllowed).IsFalse();
        await Assert.That(score.NegativeSignals).Contains("audio_release");
    }

    [Test]
    public async Task Short_title_without_author_is_blocked()
    {
        var target = new ReleaseTarget("Dune", ["Frank Herbert"], "english", EbookFormat.Epub);
        var candidate = new ReleaseCandidate(
            "Dune [EPUB]",
            SizeBytes: 1_800_000,
            Protocol: "usenet",
            Seeders: null);

        var score = ReleaseScorer.Score(target, candidate);

        await Assert.That(score.AutoPickAllowed).IsFalse();
        await Assert.That(score.NegativeSignals).Contains("author_missing");
    }

    [Test]
    public async Task Omnibus_or_box_set_is_blocked_for_single_book_request()
    {
        var target = new ReleaseTarget("The Way of Kings", ["Brandon Sanderson"], "english", EbookFormat.Epub);
        var candidate = new ReleaseCandidate(
            "Brandon Sanderson - The Way of Kings Complete Series Box Set [EPUB]",
            SizeBytes: 8_500_000,
            Protocol: "usenet",
            Seeders: null);

        var score = ReleaseScorer.Score(target, candidate);

        await Assert.That(score.AutoPickAllowed).IsFalse();
        await Assert.That(score.NegativeSignals).Contains("not_the_book");
    }

    [Test]
    public async Task Zero_seeder_torrent_is_blocked()
    {
        var target = new ReleaseTarget("Project Hail Mary", ["Andy Weir"], "english", EbookFormat.Epub);
        var candidate = new ReleaseCandidate(
            "Andy Weir - Project Hail Mary [EPUB]",
            SizeBytes: 2_100_000,
            Protocol: "torrent",
            Seeders: 0);

        var score = ReleaseScorer.Score(target, candidate);

        await Assert.That(score.AutoPickAllowed).IsFalse();
        await Assert.That(score.NegativeSignals).Contains("no_seeders");
    }

    [Test]
    public Task Normalize_is_idempotent_across_arbitrary_text()
    {
        Gen.String.Sample(static raw =>
        {
            var once = ReleaseScorer.Normalize(raw);
            var twice = ReleaseScorer.Normalize(once);
            return string.Equals(once, twice, StringComparison.Ordinal);
        });
        return Task.CompletedTask;
    }
}
