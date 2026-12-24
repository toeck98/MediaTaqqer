namespace MediaTaqqer.Core.FileSystem;

/// <summary>Kleine Pfadhelfer für die Prüfung von Freigaben. Nach dem Vorbild von ComicBäqqer (PathText).</summary>
internal static class PathText
{
    /// <summary>Unter Windows ist die Groß-/Kleinschreibung egal, sonst nicht.</summary>
    public static StringComparison Comparison { get; } =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Vollständiger Pfad ohne Trennzeichen am Ende (außer bei einer Laufwerkswurzel).</summary>
    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>Ist <paramref name="path"/> gleich <paramref name="parent"/> oder liegt darunter? Beide normalisiert.</summary>
    public static bool IsEqualOrBelow(string path, string parent)
    {
        if (!path.StartsWith(parent, Comparison)) return false;
        return path.Length == parent.Length || IsSeparator(parent[^1]) || IsSeparator(path[parent.Length]);
    }

    /// <summary>Die einzelnen Bestandteile eines Pfads.</summary>
    public static string[] Segments(string path) =>
        path.Split(OperatingSystem.IsWindows() ? ['/', '\\'] : ['/'], StringSplitOptions.RemoveEmptyEntries);

    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;
}
