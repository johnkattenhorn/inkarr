using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Inkarr.Domain.Books;

namespace Inkarr.Domain.Scoring;

public static partial class ReleaseScorer
{
    private const int AutoPickThreshold = 50;
    private const long MinPlausibleBytes = 50L * 1024;
    private const long MaxPlausibleBytes = 80L * 1024 * 1024;

    private static readonly FrozenSet<string> StopWords = FrozenSet.ToFrozenSet(
        ["the", "a", "an", "and", "of", "to", "in", "on", "der", "die", "das", "und", "le", "la", "les"],
        StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string[]> LanguageTokens = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["english"] = ["english", "eng"],
        ["german"] = ["german", "deutsch", "ger"],
        ["french"] = ["french", "francais", "truefrench"],
        ["spanish"] = ["spanish", "espanol", "castellano"],
        ["italian"] = ["italian", "italiano", "ita"],
        ["dutch"] = ["dutch", "nederlands"],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ReleaseScore Score(ReleaseTarget target, ReleaseCandidate candidate)
    {
        var plus = new List<string>();
        var minus = new List<string>();
        var normalized = Normalize(candidate.Title);
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);

        var titleWords = Normalize(target.Title).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(static w => w.Length > 1).ToArray();
        var hitRatio = titleWords.Length == 0
            ? 0.0
            : (double)titleWords.Count(words.Contains) / titleWords.Length;

        var score = (int)Math.Round(hitRatio * 60, MidpointRounding.AwayFromZero);
        if (hitRatio < 0.75)
        {
            minus.Add("title_mismatch");
        }

        score += ScoreAuthor(target, titleWords, words, plus, minus);
        score += ScoreFormat(target.PreferredFormat, normalized, plus, minus);
        score += ScoreLanguage(target, words, plus, minus);
        score += ScoreSizeAndHealth(target.PreferredFormat, candidate, normalized, target.Title, minus);

        var blocked = hitRatio < 0.75
            || minus.Contains("audio_release", StringComparer.Ordinal)
            || minus.Contains("wrong_language", StringComparer.Ordinal)
            || minus.Contains("no_seeders", StringComparer.Ordinal)
            || minus.Contains("author_missing", StringComparer.Ordinal)
            || minus.Contains("not_the_book", StringComparer.Ordinal);

        return new ReleaseScore(score, !blocked && score >= AutoPickThreshold, plus, minus);
    }

    private static int ScoreAuthor(
        ReleaseTarget target,
        string[] titleWords,
        HashSet<string> releaseWords,
        List<string> plus,
        List<string> minus)
    {
        var authorWords = target.Authors
            .SelectMany(static a => Normalize(a).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(static w => w.Length > 2)
            .ToArray();

        if (authorWords.Length == 0)
        {
            return 0;
        }

        if (authorWords.Any(releaseWords.Contains))
        {
            plus.Add("author");
            return 10;
        }

        var shortTitle = titleWords.Count(static w => !StopWords.Contains(w)) <= 2;
        if (shortTitle || target.RequireAuthor)
        {
            minus.Add("author_missing");
            return -25;
        }

        return 0;
    }

    private static int ScoreFormat(EbookFormat preferred, string normalized, List<string> plus, List<string> minus)
    {
        if (AudioPattern().IsMatch(normalized))
        {
            minus.Add("audio_release");
            return -60;
        }

        if (EpubPattern().IsMatch(normalized))
        {
            plus.Add("epub");
            return preferred is EbookFormat.Epub or EbookFormat.Any ? 20 : 10;
        }

        if (KepubOrAzw3Pattern().IsMatch(normalized))
        {
            plus.Add("azw3");
            return preferred is EbookFormat.Azw3 or EbookFormat.Kepub ? 20 : 10;
        }

        if (MobiPattern().IsMatch(normalized))
        {
            plus.Add("mobi");
            return preferred is EbookFormat.Mobi ? 15 : 0;
        }

        if (PdfPattern().IsMatch(normalized))
        {
            if (preferred is EbookFormat.Pdf)
            {
                plus.Add("pdf");
                return 20;
            }

            minus.Add("pdf");
            return -15;
        }

        return 0;
    }

    private static int ScoreLanguage(ReleaseTarget target, HashSet<string> releaseWords, List<string> plus, List<string> minus)
    {
        var want = Normalize(target.Language);
        if (want.Length == 0)
        {
            return 0;
        }

        var titleOwned = Normalize(target.Title).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);
        var matchedLanguages = LanguageTokens
            .Where(kv => kv.Value.Any(t => releaseWords.Contains(t) && !titleOwned.Contains(t)))
            .Select(static kv => kv.Key)
            .ToArray();

        if (matchedLanguages.Contains(want, StringComparer.Ordinal))
        {
            plus.Add("language");
            return 10;
        }

        if (matchedLanguages.Length > 0)
        {
            minus.Add("wrong_language");
            return -50;
        }

        return 0;
    }

    private static int ScoreSizeAndHealth(
        EbookFormat preferred,
        ReleaseCandidate candidate,
        string normalized,
        string targetTitle,
        List<string> minus)
    {
        var delta = 0;

        if (CompanionOrPackPattern().IsMatch(normalized) && !CompanionOrPackPattern().IsMatch(Normalize(targetTitle)))
        {
            minus.Add("not_the_book");
            delta -= 40;
        }

        if (candidate.SizeBytes > 0)
        {
            if (candidate.SizeBytes < MinPlausibleBytes)
            {
                minus.Add("too_small");
                delta -= 30;
            }
            else if (preferred is not EbookFormat.Pdf && candidate.SizeBytes > MaxPlausibleBytes)
            {
                minus.Add("too_large");
                delta -= 30;
            }
        }

        if (string.Equals(candidate.Protocol, "torrent", StringComparison.OrdinalIgnoreCase) && candidate.Seeders is 0)
        {
            minus.Add("no_seeders");
            delta -= 40;
        }

        return delta;
    }

    public static string Normalize(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var decomposed = input.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var lastWasSpace = true;

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
                lastWasSpace = false;
            }
            else if (!lastWasSpace)
            {
                builder.Append(' ');
                lastWasSpace = true;
            }
        }

        return builder.ToString().Trim();
    }

    [GeneratedRegex(@"\b(mp3|m4b|m4a|flac|audiobook|unabridged|abridged|narrated)\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex AudioPattern();

    [GeneratedRegex(@"\bepub\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex EpubPattern();

    [GeneratedRegex(@"\b(kepub|azw3|kfx)\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex KepubOrAzw3Pattern();

    [GeneratedRegex(@"\bmobi\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex MobiPattern();

    [GeneratedRegex(@"\bpdf\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex PdfPattern();

    [GeneratedRegex(@"\b(box ?set|boxed set|omnibus|collection|workbook|study guide|summary|complete series)\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex CompanionOrPackPattern();
}
