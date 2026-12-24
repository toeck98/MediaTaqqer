namespace MediaTaqqer.Core.FileSystem;

/// <summary>Ordner, die in einer Bibliothek keine Filme oder Folgen enthalten.</summary>
public static class MediaFolders
{
    /// <summary>Ordnernamen, die Jellyfin als Bonusmaterial behandelt.</summary>
    private static readonly HashSet<string> Extras = new(StringComparer.OrdinalIgnoreCase)
    {
        "behind the scenes", "deleted scenes", "interviews", "scenes", "samples", "sample", "shorts", "featurettes", "clips", "other", "extras",
        "trailers", "theme-music", "backdrops"
    };

    /// <summary>Verwaltungsordner von Windows, Synology, QNAP und Co.</summary>
    private static readonly HashSet<string> System = new(StringComparer.OrdinalIgnoreCase)
    {
        "@eaDir", "#recycle", "@Recycle", "$RECYCLE.BIN", "System Volume Information", "lost+found", "metadata"
    };

    /// <summary>Kopien ganzer DVDs und Blu-rays. Ihre Einzeldateien sind keine Filme.</summary>
    private static readonly HashSet<string> Discs = new(StringComparer.OrdinalIgnoreCase) { "VIDEO_TS", "BDMV" };

    public static bool IsDisc(string folderName) => Discs.Contains(folderName);

    /// <summary>Beginnt mit einem Punkt oder gehört dem System.</summary>
    public static bool IsHidden(string folderName) => folderName.StartsWith('.') || System.Contains(folderName);

    /// <summary>Beginnt mit einem Punkt, gehört dem System, enthält Bonusmaterial oder eine Disc.</summary>
    public static bool IsIgnored(string folderName) =>
        IsHidden(folderName) || Extras.Contains(folderName) || Discs.Contains(folderName);
}
