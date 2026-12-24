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

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultipleSpacesRegex();
}
