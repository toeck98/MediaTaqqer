namespace MediaTaqqer.Core.FileSystem;

/// <summary>
/// Zentrale Regeln, welche Begleitdateien (Sidecars) zu einem Video gehören.
/// Eine Datei gehört nur dann zu einem Video, wenn ihr Name mit dem Basisnamen des Videos beginnt
/// UND direkt danach ein Trennzeichen ('.', '-', '_') oder das Namensende folgt.
/// So wird 'Episode 10.srt' nie 'Episode 1.mkv' zugeordnet.
/// </summary>
public static class SidecarMatcher
{
    /// <summary>Untertitel-Formate (externe Untertitel).</summary>
    public static readonly string[] SubtitleExtensions = [".srt", ".ass", ".ssa", ".sub", ".idx", ".sup", ".vtt"];

    /// <summary>Alle Dateiendungen, die als Begleitdatei eines Videos erkannt werden.</summary>
    public static readonly string[] SidecarExtensions = [.. SubtitleExtensions, ".nfo", "-thumb.jpg", ".jpg", ".png"];

    private static readonly char[] Separators = ['.', '-', '_'];

    /// <summary>Prüft, ob der Dateiname eine bekannte Sidecar-Endung hat.</summary>
    public static bool HasSidecarExtension(string fileName)
    {
        return SidecarExtensions.Any(ext => fileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Untertitel und .nfo dürfen niemals automatisch aufgeräumt (z. B. in einen trash-Ordner verschoben) werden.
    /// </summary>
    public static bool IsProtectedFile(string fileName)
    {
        if (fileName.EndsWith(".nfo", StringComparison.OrdinalIgnoreCase)) return true;
        return IsSubtitle(fileName);
    }

    public static bool IsSubtitle(string path) => SubtitleExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Prüft, ob <paramref name="candidateFileName"/> (nur Dateiname, kein Pfad) zum Video mit dem
    /// Basisnamen <paramref name="videoBaseName"/> (ohne Endung) gehört.
    /// </summary>
    public static bool BelongsTo(string videoBaseName, string candidateFileName)
    {
        if (string.IsNullOrEmpty(videoBaseName) || string.IsNullOrEmpty(candidateFileName))
            return false;

        if (!candidateFileName.StartsWith(videoBaseName, StringComparison.OrdinalIgnoreCase))
            return false;

        if (candidateFileName.Length == videoBaseName.Length)
            return true;

        return Array.IndexOf(Separators, candidateFileName[videoBaseName.Length]) >= 0;
    }

    /// <summary>
    /// Liefert den Namensanteil nach dem Video-Basisnamen (z. B. '.ger.forced.srt').
    /// Gehört die Datei nicht exakt zum Video, wird ersatzweise nur die Dateiendung geliefert.
    /// </summary>
    public static string GetSuffix(string videoBaseName, string candidateFileName)
    {
        return BelongsTo(videoBaseName, candidateFileName)
            ? candidateFileName[videoBaseName.Length..]
            : Path.GetExtension(candidateFileName);
    }
}
