using System.Text.RegularExpressions;

namespace MediaTaqqer.Library.Online;

/// <summary>Erkennt Platzhalter, die TMDb statt eines fehlenden Folgentitels liefert.</summary>
public static partial class TmdbTitles
{
    [GeneratedRegex(@"^(folge|episode|épisode|episodio|tba|tbd)\s*#?\d*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    public static bool IsReal(string? title) => !string.IsNullOrWhiteSpace(title) && !Placeholder().IsMatch(title.Trim());
}
