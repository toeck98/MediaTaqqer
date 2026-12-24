using System.Globalization;
using System.Text;

namespace MediaTaqqer.Core.Matching;

/// <summary>
/// Vergleicht Titel so, wie Menschen sie wiedererkennen: ohne Satzzeichen, Groß- und Kleinschreibung und Akzente. „Löwenzahn“,
/// „Loewenzahn“ und „Lowenzahn“ gelten als gleich, ebenso „Law &amp; Order“ und „Law and Order“.
/// </summary>
public static class TitleComparer
{
    /// <summary>Ab dieser Ähnlichkeit (0 bis 1) lohnt eine Rückfrage.</summary>
    public const double SimilarityThreshold = 0.8;

    private static readonly HashSet<string> Articles = ["the", "a", "an", "der", "die", "das"];
    private static readonly HashSet<string> AndWords = ["and", "und", "et"];

    public static bool AreEqual(string first, string second)
    {
        var keys = GetKeys(first);
        return keys.Count > 0 && keys.Overlaps(GetKeys(second));
    }

    /// <summary>1 heißt gleich, 0 nichts gemeinsam.</summary>
    public static double GetSimilarity(string first, string second)
    {
        if (AreEqual(first, second)) return 1;

        var best = 0.0;
        foreach (var a in GetKeys(first))
        {
            foreach (var b in GetKeys(second)) best = Math.Max(best, Compare(a, b));
        }

        // Nur echte Gleichheit ergibt 1
        return Math.Min(best, 0.99);
    }

    /// <summary>Ein eindeutiger Schlüssel, z. B. um Entscheidungen zu merken.</summary>
    public static string GetKey(string title) => Normalize(title, expandUmlauts: true);

    private static HashSet<string> GetKeys(string title)
    {
        var keys = new HashSet<string>();
        foreach (var expand in new[] { true, false })
        {
            var key = Normalize(title, expand);
            if (key.Length > 0) keys.Add(key);
        }

        return keys;
    }

    private static string Normalize(string title, bool expandUmlauts)
    {
        var text = title.ToLowerInvariant().Replace("ß", "ss").Replace("&", " and ").Replace("+", " and ");
        if (expandUmlauts) text = text.Normalize(NormalizationForm.FormC).Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue");

        var builder = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c)) builder.Append(c);
            else if (c is not ('.' or '\'' or '’' or '`') && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(' ');
        }

        var words = builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => AndWords.Contains(w) ? "and" : w).ToList();
        if (words.Count > 1 && Articles.Contains(words[0])) words.RemoveAt(0);

        // Ohne Leerzeichen, denn „Spider-Man“, „Spiderman“ und „Spider Man“ meinen dasselbe
        return string.Concat(words);
    }

    /// <summary>Anteil gleicher Zeichen nach der Zahl nötiger Änderungen (Levenshtein).</summary>
    private static double Compare(string a, string b)
    {
        var longest = Math.Max(a.Length, b.Length);
        if (longest == 0) return 0;

        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            previous = current;
        }

        return 1 - (double)previous[^1] / longest;
    }
}
