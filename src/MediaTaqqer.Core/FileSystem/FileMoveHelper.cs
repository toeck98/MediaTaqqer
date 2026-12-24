namespace MediaTaqqer.Core.FileSystem;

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
    /// Legt <paramref name="path"/> samt fehlender Elternverzeichnisse an und meldet exakt die Verzeichnisse,
    /// die dabei NEU entstanden sind (äußerstes zuerst) - bereits vorhandene Ordner werden nicht gemeldet.
    /// Damit kann ein Undo gezielt nur das wieder entfernen, was die Operation selbst angelegt hat.
    /// </summary>
    public static void CreateDirectoryTracked(string path, ICollection<string> createdDirectories)
    {
        var missing = new Stack<string>();
        var current = Path.TrimEndingDirectorySeparator(path);
        while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
        {
            missing.Push(current);
            current = Path.GetDirectoryName(current);
        }

        Directory.CreateDirectory(path);

        // Stack liefert LIFO: zuletzt hinzugefügt (= äußerstes fehlendes Verzeichnis) zuerst
        foreach (var directory in missing)
        {
            createdDirectories.Add(directory);
        }
    }

    /// <summary>Liefert neben <paramref name="path"/> einen noch freien Zwischennamen.</summary>
    public static string GetFreeTempPath(string path)
    {
        var tempPath = path + TempSuffix;
        for (var i = 1; File.Exists(tempPath); i++)
        {
            tempPath = $"{path}{TempSuffix}{i}";
        }

        return tempPath;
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

        var tempPath = GetFreeTempPath(source);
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
