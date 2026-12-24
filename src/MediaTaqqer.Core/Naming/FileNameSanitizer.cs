using System.Text.RegularExpressions;

namespace MediaTaqqer.Core.Naming;

/// <summary>Entfernt Zeichen, die in Dateinamen nicht erlaubt sind oder Ärger machen.</summary>
public static partial class FileNameSanitizer
{
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars()
        .Concat(['~', '#', '%', '&', '*', '{', '}', ':', '<', '>', '?', '/', '\\', '|', '"'])
        .Distinct()
        .ToArray();

    public static string SanitizeTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;

        var sanitized = new string(title
            .Select(c => InvalidFileNameChars.Contains(c) ? ' ' : c)
            .ToArray());

        // Mehrfache Leerzeichen zusammenfassen
        sanitized = MultipleSpacesRegex().Replace(sanitized, " ").Trim();
        return sanitized;
    }

    /// <summary>
    /// Macht aus einem Titel einen Namen, der unter Windows, Linux und auf Netzlaufwerken gilt, und lässt sonst alles stehen:
    /// „Law &amp; Order“ bleibt, aus „Spider-Man: No Way Home“ wird „Spider-Man - No Way Home“.
    /// </summary>
    public static string ToFileName(string text)
    {
        var name = ColonRegex().Replace(text, " - ");
        name = new string(name
            .Where(c => c is not ('?' or '*' or '"'))
            .Select(c => c switch
            {
                '/' or '\\' or '|' or ':' => '-',
                '<' => '(',
                '>' => ')',
                _ => char.IsControl(c) ? ' ' : c
            })
            .ToArray());
        name = MultipleSpacesRegex().Replace(name, " ").Trim();

        // Windows schneidet Punkte am Ende stillschweigend ab und reserviert einige Gerätenamen
        name = name.TrimEnd('.', ' ', '-');
        return ReservedNameRegex().IsMatch(name) ? $"{name}_" : name;
    }

    [GeneratedRegex(@"\s*:\s+")]
    private static partial Regex ColonRegex();

    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)$", RegexOptions.IgnoreCase)]
    private static partial Regex ReservedNameRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultipleSpacesRegex();
}
