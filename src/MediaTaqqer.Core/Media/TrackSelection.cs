namespace MediaTaqqer.Core.Media;

/// <summary>Entscheidet, welche Spuren entbehrlich sind.</summary>
public static class TrackSelection
{
    /// <summary>Spuren ohne Sprachangabe und Bilder sind nie entbehrlich, denn niemand weiß, was fehlen würde.</summary>
    public static bool IsUnneeded(MkvTrack track, IReadOnlyCollection<string> languages) =>
        track.Type != TrackType.Video
        && LanguageCodes.Normalize(track.Language) is not (LanguageCodes.Undefined or "mul" or "zxx" or "mis")
        && !languages.Any(l => LanguageCodes.AreSame(l, track.Language));
}
