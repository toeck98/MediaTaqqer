using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MediaTaqqer.Core.Naming;

/// <summary>
/// Vorlage für einen einzelnen Ordner- oder Dateinamen, z. B. <c>{Titel} ({Jahr}) [tmdbid-{TmdbId}]</c>. Zahlen nehmen ein
/// Format an (<c>{Staffel:00}</c>). Fehlt ein Wert, verschwinden auch die Klammern um ihn herum.
/// </summary>
public static partial class NameTemplate
{
    /// <summary>
    /// Dateisysteme erlauben 255 Bytes je Name. Der Rest bleibt für Versionsangabe, Sprachkürzel und Endung.
    /// </summary>
    public const int MaxBytes = 200;

    [GeneratedRegex(@"\{(?<name>\w+)(?::(?<format>0+))?\}")]
    private static partial Regex Placeholder();

    // Leere Klammern und solche, in denen nur noch der Anfang „tmdbid-“ steht
    [GeneratedRegex(@"\(\s*\)|\[\s*(\w+-)?\s*\]")]
    private static partial Regex EmptyBrackets();

    /// <summary>Was an der Vorlage nicht stimmt, oder <c>null</c>.</summary>
    /// <param name="required">Ohne diese Platzhalter bekämen verschiedene Dateien denselben Namen.</param>
    public static string? GetProblem(string? template, IReadOnlyCollection<string> allowed, params string[] required)
    {
        if (string.IsNullOrWhiteSpace(template)) return "Die Vorlage ist leer.";
        if (template.IndexOfAny(['/', '\\']) >= 0) return "Eine Vorlage steht für genau einen Namen, „/“ und „\\“ sind nicht erlaubt.";

        var names = Placeholder().Matches(template).Select(m => m.Groups["name"].Value).ToList();
        if (names.Find(n => !allowed.Contains(n, StringComparer.OrdinalIgnoreCase)) is { } unknown)
        {
            return $"Unbekannter Platzhalter {{{unknown}}}. Erlaubt: {string.Join(", ", allowed.Select(a => $"{{{a}}}"))}.";
        }

        if (Placeholder().Replace(template, string.Empty).IndexOfAny(['{', '}']) >= 0) return "Ein Platzhalter ist unvollständig, z. B. {Titel} oder {Staffel:00}.";

        return required.FirstOrDefault(r => !names.Contains(r, StringComparer.OrdinalIgnoreCase)) is { } missing
            ? $"Der Platzhalter {{{missing}}} fehlt."
            : null;
    }

    /// <summary>Setzt die Werte ein. Das Ergebnis ist ein gültiger Name ohne Dateiendung.</summary>
    /// <param name="shortenable">Dieser Wert wird gekürzt, wenn der Name zu lang für das Dateisystem wäre.</param>
    public static string Render(string template, IReadOnlyDictionary<string, object?> values, string shortenable)
    {
        var name = Fill(template, values);
        if (values.GetValueOrDefault(shortenable) is not string text) return name;

        while (Encoding.UTF8.GetByteCount(name) > MaxBytes && text.Length > 1)
        {
            // Nicht mitten in einem aus zwei Zeichen bestehenden Symbol trennen
            text = text[..^(char.IsLowSurrogate(text[^1]) ? 2 : 1)];
            name = Fill(template, new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase) { [shortenable] = text.TrimEnd() + "…" });
        }

        return name;
    }

    private static string Fill(string template, IReadOnlyDictionary<string, object?> values)
    {
        var name = Placeholder().Replace(template, match => values.GetValueOrDefault(match.Groups["name"].Value) switch
        {
            int number => number.ToString(match.Groups["format"].Value, CultureInfo.InvariantCulture),
            var value => value?.ToString() ?? string.Empty
        });
        return FileNameSanitizer.ToFileName(EmptyBrackets().Replace(name, string.Empty));
    }
}
