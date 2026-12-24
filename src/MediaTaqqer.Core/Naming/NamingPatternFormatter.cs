using System.Globalization;
using System.Text.RegularExpressions;
using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.Naming;

/// <summary>Werte, die in ein Namensmuster eingesetzt werden.</summary>
/// <param name="SeriesName">Serien-/Doku-Name.</param>
/// <param name="Season">Staffelnummer.</param>
/// <param name="Episode">Erste (oder einzige) Episodennummer.</param>
/// <param name="SecondEpisode">Zweite Episodennummer bei Doppelfolgen, sonst <c>null</c>.</param>
/// <param name="Title">Episodentitel (darf leer sein).</param>
/// <param name="Year">Erscheinungsjahr, falls bekannt.</param>
/// <param name="EpisodePadding">Stellenzahl für <c>{Episode}</c> ohne explizites Format (2 = E01, 3 = E001).</param>
public sealed record NamingValues(
    string SeriesName,
    int Season,
    int Episode,
    int? SecondEpisode,
    string Title,
    int? Year,
    int EpisodePadding);

/// <summary>
/// Setzt ein konfigurierbares Namensmuster (z. B. <c>{SeriesName} - S{Season:D2}E{Episode:D2} - {Title}</c>) zusammen.
/// <para>
/// Platzhalter (Groß-/Kleinschreibung egal): <c>{SeriesName}</c> (Alias <c>{Series}</c>), <c>{Season}</c>,
/// <c>{Episode}</c>, <c>{Title}</c>, <c>{Year}</c>. Zahlen akzeptieren ein .NET-Zahlenformat, z. B. <c>{Season:D2}</c>.
/// Ohne Format gilt: Staffel 2-stellig (S01), Episode mit der Stellenzahl des Profils (E01 / E001), Jahr 4-stellig.
/// </para>
/// <para>
/// Bei Doppelfolgen wird <c>{Episode}</c> zu <c>01-E02</c> - mit <c>S{Season}E{Episode}</c> ergibt das den
/// Jellyfin-Standard <c>S01E01-E02</c>. Geschweifte Klammern lassen sich mit <c>{{</c> und <c>}}</c> maskieren.
/// </para>
/// <para>
/// Nach dem Einsetzen werden leere Klammern (z. B. <c>()</c> bei unbekanntem Jahr), doppelte Leerzeichen sowie
/// überstehende Trenner (Leerzeichen, '-', '–', '_') an den Rändern entfernt. Pfadtrenner im Muster werden später
/// beim Bereinigen des Dateinamens durch Leerzeichen ersetzt - Unterordner lassen sich damit nicht erzeugen.
/// </para>
/// </summary>
public static partial class NamingPatternFormatter
{
    /// <summary>Jellyfin-Konvention, wenn kein Muster vorgegeben ist.</summary>
    public const string DefaultPattern = SeriesProfile.DefaultNamingPattern;

    /// <summary>Kurzbeschreibung für die UI (Hilfetexte).</summary>
    public const string PlaceholderHelp =
        "Platzhalter: {SeriesName}, {Season}, {Episode}, {Title}, {Year}. Zahlenformat optional, z. B. {Season:D2} oder {Episode:D3}. Leer = Jellyfin-Standard.";

    private static readonly NamingValues SampleValues = new("Beispielserie", 1, 1, 2, "Titel", 2000, 2);

    // '{{' und '}}' (maskierte Klammern) | '{Name}' | '{Name:Format}'
    [GeneratedRegex(@"\{\{|\}\}|\{(?<name>[^{}:]*)(?::(?<format>[^{}]*))?\}")]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"\(\s*\)|\[\s*\]")]
    private static partial Regex EmptyBracketsRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    /// <summary>
    /// Prüft ein Muster (leer/null gilt als gültig und bedeutet Standardmuster).
    /// </summary>
    public static bool TryValidate(string? pattern, out string? error)
    {
        try
        {
            Format(pattern ?? string.Empty, SampleValues);
            error = null;
            return true;
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Setzt <paramref name="values"/> in <paramref name="pattern"/> ein (leer = <see cref="DefaultPattern"/>).
    /// Das Ergebnis enthält keine Dateiendung und ist noch nicht für das Dateisystem bereinigt.
    /// </summary>
    /// <exception cref="FormatException">Unbekannter Platzhalter, ungültiges Format oder unpaarige Klammern.</exception>
    public static string Format(string pattern, NamingValues values)
    {
        var effective = string.IsNullOrWhiteSpace(pattern) ? DefaultPattern : pattern;

        // Nach Entfernen aller gültigen Token dürfen keine einzelnen Klammern übrig sein
        var leftover = TokenRegex().Replace(effective, string.Empty);
        if (leftover.Contains('{') || leftover.Contains('}'))
        {
            throw new FormatException("Geschweifte Klammern sind nicht paarig (literale Klammern als {{ bzw. }} schreiben).");
        }

        var rendered = TokenRegex().Replace(effective, match => Evaluate(match, values));
        rendered = EmptyBracketsRegex().Replace(rendered, string.Empty);
        rendered = WhitespaceRegex().Replace(rendered, " ");
        return rendered.Trim(' ', '-', '–', '_');
    }

    private static string Evaluate(Match match, NamingValues values)
    {
        if (match.Value == "{{") return "{";
        if (match.Value == "}}") return "}";

        var name = match.Groups["name"].Value.Trim();
        var hasFormat = match.Groups["format"].Success;
        var format = match.Groups["format"].Value;

        switch (name.ToLowerInvariant())
        {
            case "seriesname":
            case "series":
                RequireNoFormat(name, hasFormat);
                return values.SeriesName;

            case "title":
                RequireNoFormat(name, hasFormat);
                return values.Title;

            case "season":
                return FormatNumber(name, values.Season, hasFormat ? format : "D2");

            case "episode":
                var episodeFormat = hasFormat ? format : new string('0', Math.Max(1, values.EpisodePadding));
                var first = FormatNumber(name, values.Episode, episodeFormat);
                return values.SecondEpisode.HasValue
                    ? $"{first}-E{FormatNumber(name, values.SecondEpisode.Value, episodeFormat)}"
                    : first;

            case "year":
                return values.Year.HasValue
                    ? FormatNumber(name, values.Year.Value, hasFormat ? format : "D4")
                    : string.Empty;

            default:
                throw new FormatException(
                    $"Unbekannter Platzhalter '{{{name}}}'. Erlaubt sind {{SeriesName}}, {{Season}}, {{Episode}}, {{Title}} und {{Year}}.");
        }
    }

    private static void RequireNoFormat(string placeholder, bool hasFormat)
    {
        if (hasFormat)
        {
            throw new FormatException($"Der Platzhalter '{{{placeholder}}}' unterstützt kein Format.");
        }
    }

    private static string FormatNumber(string placeholder, int value, string format)
    {
        try
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            throw new FormatException($"Ungültiges Zahlenformat '{format}' bei '{{{placeholder}}}' (erlaubt z. B. D2, D3 oder 00).");
        }
    }
}
