namespace MediaTaqqer.Services;

/// <summary>
/// Verschiebt Dateien robust, auch wenn sich Quell- und Zielpfad nur in der Groß-/Kleinschreibung
/// unterscheiden (z. B. 'show.mkv' -> 'Show.mkv'). Auf case-insensitiven Dateisystemen (NTFS, APFS)
/// gelten beide Pfade als dieselbe Datei, ein direktes <see cref="File.Move(string, string)"/> kann dort fehlschlagen.
/// </summary>
public static class FileMoveHelper
{
    /// <summary>Endung der temporären Zwischendatei bei einer zweistufigen Umbenennung.</summary>
    public const string TempSuffix = ".tmp_rename";

    /// <summary>
    /// True, wenn beide Pfade ohne Beachtung der Groß-/Kleinschreibung gleich sind, mit Beachtung jedoch verschieden.
    /// </summary>
    public static bool IsCaseOnlyChange(string source, string destination)
    {
        return string.Equals(source, destination, StringComparison.OrdinalIgnoreCase)
               && !string.Equals(source, destination, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verschiebt <paramref name="source"/> nach <paramref name="destination"/>.
    /// Bei einer reinen Groß-/Kleinschreibungs-Änderung erfolgt die Umbenennung zweistufig über einen
    /// temporären Zwischennamen; scheitert der zweite Schritt, wird der Originalname wiederhergestellt.
    /// </summary>
    /// <exception cref="IOException">Verschieben fehlgeschlagen (ggf. mit Hinweis auf den Ablageort der Datei).</exception>
    public static void MoveFile(string source, string destination)
    {
        if (!IsCaseOnlyChange(source, destination))
        {
            File.Move(source, destination);
            return;
        }

        var tempPath = source + TempSuffix;
        for (var i = 1; File.Exists(tempPath); i++)
        {
            tempPath = $"{source}{TempSuffix}{i}";
        }

        File.Move(source, tempPath);

        try
        {
            File.Move(tempPath, destination);
        }
        catch
        {
            try
            {
                File.Move(tempPath, source);
            }
            catch (Exception rollbackEx)
            {
                throw new IOException(
                    $"Umbenennung fehlgeschlagen und Originalname konnte nicht wiederhergestellt werden. Die Datei liegt jetzt unter '{tempPath}'.",
                    rollbackEx);
            }

            throw;
        }
    }
}
