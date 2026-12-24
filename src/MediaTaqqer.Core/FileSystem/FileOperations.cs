namespace MediaTaqqer.Core.FileSystem;

/// <summary>
/// Der einzige Weg, auf dem MediaTaqqer Dateien und Ordner verschiebt, anlegt oder entfernt. Jeder Pfad wird vorher gegen
/// die Freigaben geprüft.
/// <para>
/// Verschiebt Dateien robust, auch wenn sich Quell- und Zielpfad nur in der Groß-/Kleinschreibung
/// unterscheiden (z. B. 'show.mkv' -> 'Show.mkv'). Auf case-insensitiven Dateisystemen (NTFS, APFS)
/// gelten beide Pfade als dieselbe Datei, ein direktes <see cref="File.Move(string, string)"/> kann dort fehlschlagen.
/// </para>
/// </summary>
public sealed class FileOperations(IFileAccessPolicy policy)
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
    public void CreateDirectoryTracked(string path, ICollection<string> createdDirectories, IChangeJournal? journal = null)
    {
        if (Directory.Exists(path)) return;
        policy.EnsureAllowed(path, FileAccessKind.Write);

        var missing = new Stack<string>();
        var current = Path.TrimEndingDirectorySeparator(path);
        while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
        {
            missing.Push(current);
            current = Path.GetDirectoryName(current);
        }

        // Stack liefert LIFO: zuletzt hinzugefügt (= äußerstes fehlendes Verzeichnis) zuerst
        foreach (var directory in missing)
        {
            Run(new FileChange(ChangeKind.CreateDirectory, directory, directory), journal, () => Directory.CreateDirectory(directory));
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
    /// <returns>Nummer der Änderung im Journal, 0 ohne Journal.</returns>
    /// <exception cref="IOException">Verschieben fehlgeschlagen (ggf. mit Hinweis auf den Ablageort der Datei).</exception>
    public long MoveFile(string source, string destination, IChangeJournal? journal = null)
    {
        policy.EnsureAllowed(source, FileAccessKind.Write);
        policy.EnsureAllowed(destination, FileAccessKind.Write);
        return Run(new FileChange(ChangeKind.MoveFile, source, destination), journal, () => MoveFileCore(source, destination));
    }

    private static void MoveFileCore(string source, string destination)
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

    /// <summary>Verschiebt einen ganzen Ordner innerhalb eines Dateisystems.</summary>
    public void MoveDirectory(string source, string destination, IChangeJournal? journal = null)
    {
        policy.EnsureAllowed(source, FileAccessKind.Write);
        policy.EnsureAllowed(destination, FileAccessKind.Write);
        Run(new FileChange(ChangeKind.MoveDirectory, source, destination), journal, () => Directory.Move(source, destination));
    }

    /// <summary>Entfernt den Ordner nur, wenn er leer ist. Liefert <c>false</c>, wenn er bleibt.</summary>
    public bool DeleteDirectoryIfEmpty(string path, IChangeJournal? journal = null)
    {
        if (!Directory.Exists(path) || policy.GetDenialReason(path, FileAccessKind.Write) != null) return false;
        if (Directory.EnumerateFileSystemEntries(path).Any()) return false;

        Run(new FileChange(ChangeKind.DeleteDirectory, path, path), journal, () => Directory.Delete(path, recursive: false));
        return true;
    }

    /// <summary>Erst ins Journal schreiben, dann ändern. Lässt sich nichts eintragen, wird auch nichts geändert.</summary>
    private static long Run(FileChange change, IChangeJournal? journal, Action action)
    {
        if (journal == null)
        {
            action();
            return 0;
        }

        var changeId = journal.Begin(change);
        try
        {
            action();
        }
        catch
        {
            journal.Discard(changeId);
            throw;
        }

        journal.Complete(changeId);
        return changeId;
    }
}
