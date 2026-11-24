namespace VSCodeWorkspaceSwitcher.Core.Search;

/// <summary>
/// Fuzzy subsequence search for the workspace quick search. A query matches when its characters occur in the
/// same order – but not necessarily contiguously – in the text (case-insensitive). The score rates contiguous
/// matches and matches at word starts higher, so the most relevant workspaces come first.
/// </summary>
public static class FuzzyMatcher
{
    /// <summary>Whether the query occurs as a subsequence in the text. An empty query always matches.</summary>
    public static bool IsMatch(string text, string query) => TryScore(text, query, out _);

    /// <summary>
    /// Rates how well the query matches the text (higher = better). Returns <see cref="int.MinValue"/> when
    /// the query does not occur as a subsequence.
    /// </summary>
    public static int Score(string text, string query) => TryScore(text, query, out int score) ? score : int.MinValue;

    /// <summary>
    /// Tries to match the query as a subsequence and returns the score. Returns false (and
    /// <paramref name="score"/> = 0) when not all query characters are found in order.
    /// </summary>
    public static bool TryScore(string text, string query, out int score)
    {
        score = 0;

        if (string.IsNullOrEmpty(query))
        {
            return true;
        }

        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        int queryIndex = 0;
        int streak = 0;
        int firstMatchIndex = -1;
        // The first character counts as a word start.
        bool atWordStart = true;

        for (int textIndex = 0; textIndex < text.Length && queryIndex < query.Length; textIndex++)
        {
            char textChar = char.ToLowerInvariant(text[textIndex]);
            char queryChar = char.ToLowerInvariant(query[queryIndex]);

            if (textChar == queryChar)
            {
                if (firstMatchIndex < 0)
                {
                    firstMatchIndex = textIndex;
                }

                score += 1;
                if (streak > 0)
                {
                    score += 2; // weight contiguous matches more strongly
                }

                if (atWordStart)
                {
                    score += 3; // prefer matches at a word start (e.g. after "_", "-", ".")
                }

                streak++;
                queryIndex++;
            }
            else
            {
                streak = 0;
            }

            // A separator makes the next character a word start.
            atWordStart = !char.IsLetterOrDigit(text[textIndex]);
        }

        if (queryIndex < query.Length)
        {
            score = 0;
            return false;
        }

        // Slightly prefer matches that start earlier; score stays >= 1 for every real match.
        score = Math.Max(1, score - firstMatchIndex);
        return true;
    }
}
