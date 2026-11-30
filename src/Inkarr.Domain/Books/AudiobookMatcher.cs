using System.Text;

namespace Inkarr.Domain.Books;

public static class AudiobookMatcher
{
    public static AudiobookCandidate? PickBestMatch(
        string targetTitle,
        string targetPrimaryAuthor,
        IReadOnlyList<AudiobookCandidate> candidates)
    {
        var normTitle = NormalizeTitle(targetTitle);
        var normAuthorSurname = ExtractSurname(targetPrimaryAuthor);
        if (string.IsNullOrEmpty(normTitle) || candidates.Count == 0)
        {
            return null;
        }

        AudiobookCandidate? best = null;
        var bestScore = 0;

        for (var i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            var score = ScoreCandidate(normTitle, normAuthorSurname, candidate);
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return bestScore >= 60 ? best : null;
    }

    public static string NormalizeTitle(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var head = raw;
        var colon = head.IndexOf(':', StringComparison.Ordinal);
        if (colon > 2)
        {
            head = head[..colon];
        }

        var paren = head.IndexOf('(', StringComparison.Ordinal);
        if (paren > 2)
        {
            head = head[..paren];
        }

        return CleanTokens(head);
    }

    public static string ExtractSurname(string rawAuthor)
    {
        var clean = CleanTokens(rawAuthor);
        if (string.IsNullOrEmpty(clean))
        {
            return string.Empty;
        }

        var lastSpace = clean.LastIndexOf(' ');
        return lastSpace >= 0 ? clean[(lastSpace + 1)..] : clean;
    }

    private static int ScoreCandidate(string normTitle, string normAuthorSurname, AudiobookCandidate candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate.Asin) || string.IsNullOrWhiteSpace(candidate.Title))
        {
            return 0;
        }

        var candTitle = NormalizeTitle(candidate.Title);
        var titleScore = ScoreTitle(normTitle, candTitle);
        if (titleScore == 0)
        {
            return 0;
        }

        var authorMatches = string.IsNullOrEmpty(normAuthorSurname)
            || MatchesAuthor(normAuthorSurname, candidate.Authors);
        if (!authorMatches)
        {
            return 0;
        }

        var bonus = 0;
        if (string.Equals(candidate.StatusState, "available", StringComparison.OrdinalIgnoreCase))
        {
            bonus += 15;
        }
        else if (!string.IsNullOrEmpty(candidate.StatusState))
        {
            bonus += 10;
        }

        if (!candidate.Abridged)
        {
            bonus += 5;
        }

        return titleScore + bonus;
    }

    private static int ScoreTitle(string target, string candidate)
    {
        if (string.Equals(target, candidate, StringComparison.Ordinal))
        {
            return 100;
        }

        if (candidate.StartsWith(target + " ", StringComparison.Ordinal)
            || target.StartsWith(candidate + " ", StringComparison.Ordinal))
        {
            return 65;
        }

        return 0;
    }

    private static bool MatchesAuthor(string targetSurname, IReadOnlyList<string> candidateAuthors)
    {
        for (var i = 0; i < candidateAuthors.Count; i++)
        {
            var tokens = CleanTokens(candidateAuthors[i]);
            if (tokens.Length == 0)
            {
                continue;
            }

            if (string.Equals(ExtractSurname(tokens), targetSurname, StringComparison.Ordinal)
                || tokens.Split(' ').Any(part => string.Equals(part, targetSurname, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    private static string CleanTokens(string input)
    {
        var sb = new StringBuilder(input.Length);
        var prevSpace = true;
        foreach (var ch in input)
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                prevSpace = false;
            }
            else if (!prevSpace)
            {
                sb.Append(' ');
                prevSpace = true;
            }
        }

        var result = sb.ToString().Trim();
        return result.StartsWith("the ", StringComparison.Ordinal) ? result[4..] : result;
    }
}
