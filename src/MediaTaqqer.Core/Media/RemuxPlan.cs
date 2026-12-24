using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Media;

/// <param name="RemoveUnneeded">Spuren in anderen Sprachen als den gewünschten entfernen.</param>
/// <param name="Sort">Gewünschte Sprache nach vorn, Kommentare nach hinten.</param>
/// <param name="EmbedSubtitles">Untertiteldateien neben dem Video in die Datei übernehmen.</param>
public sealed record RemuxOptions(bool RemoveUnneeded = true, bool Sort = true, bool EmbedSubtitles = false);

/// <summary>Eine Untertiteldatei, die als Spur in das Video kommt.</summary>
public sealed record EmbeddedSubtitle(string Path, string Language, bool IsForced, bool IsHearingImpaired);

/// <summary>Wie die neu geschriebene Datei aussehen soll.</summary>
public sealed record RemuxPlan
{
    public required string FilePath { get; init; }

    /// <summary>Spuren der Datei beim Planen, um Änderungen seitdem zu bemerken.</summary>
    public required IReadOnlyList<MkvTrack> Source { get; init; }

    /// <summary>Bleibende Spuren in ihrer neuen Reihenfolge.</summary>
    public required IReadOnlyList<MkvTrack> Keep { get; init; }
    public IReadOnlyList<MkvTrack> Removed { get; init; } = [];

    /// <summary>Folgen auf die bleibenden Spuren.</summary>
    public IReadOnlyList<EmbeddedSubtitle> Embed { get; init; } = [];

    /// <summary>Tonspur, die Standard wird, weil die bisherige entfällt.</summary>
    public int? NewDefaultAudioId { get; init; }

    /// <summary>Warum etwas anders kommt als gewünscht.</summary>
    public string? Note { get; init; }

    public bool IsReordered => !Keep.Select(t => t.Id).SequenceEqual(Source.Where(Keep.Contains).Select(t => t.Id));
    public bool HasChanges => Removed.Count > 0 || Embed.Count > 0 || IsReordered;
}

/// <summary>Bestimmt, was beim Neuschreiben einer MKV-Datei bleibt. Ändert nichts.</summary>
public static class RemuxPlanner
{
    /// <summary>Formate, die mkvmerge als einzelne Datei annimmt. VobSub besteht aus zwei Dateien und bleibt daneben liegen.</summary>
    private static readonly HashSet<string> Embeddable = new(StringComparer.OrdinalIgnoreCase) { ".srt", ".ass", ".ssa", ".vtt", ".sup" };

    private static readonly HashSet<string> HearingImpairedMarkers = new(StringComparer.OrdinalIgnoreCase) { "sdh", "cc", "hi" };

    /// <param name="languages">Gewünschte Sprachen, die wichtigste zuerst.</param>
    /// <param name="subtitlePaths">Untertiteldateien, die zu diesem Video gehören.</param>
    public static RemuxPlan Create(string filePath, IReadOnlyList<MkvTrack> tracks, IReadOnlyList<string> languages, IEnumerable<string> subtitlePaths, RemuxOptions options)
    {
        var removed = options.RemoveUnneeded ? tracks.Where(t => TrackSelection.IsUnneeded(t, languages)).ToList() : [];
        string? note = null;

        // Lieber fremder Ton als gar keiner, und ein Kommentar allein ist kein Ton zum Ansehen
        var audio = tracks.Where(t => t.Type == TrackType.Audio).ToList();
        if (removed.Any(t => t.Type == TrackType.Audio) && !audio.Any(t => !t.IsCommentary && !removed.Contains(t)))
        {
            removed.RemoveAll(t => t.Type == TrackType.Audio);
            note = "Der Ton bleibt vollständig, denn keine Spur hat eine der gewünschten Sprachen.";
        }

        IEnumerable<MkvTrack> keep = tracks.Where(t => !removed.Contains(t));
        if (options.Sort)
        {
            keep = keep
                .OrderBy(t => t.Type)
                .ThenBy(t => t.IsCommentary)
                .ThenBy(t => t.Type == TrackType.Video ? 0 : GetRank(t.Language, languages))
                .ThenBy(t => t.Type == TrackType.Subtitles && !t.IsForced)
                .ThenBy(t => t.IsHearingImpaired);
        }

        var kept = keep.ToList();
        var keptAudio = kept.Where(t => t.Type == TrackType.Audio).ToList();
        var losesDefault = audio.Any(t => t.IsDefault) && keptAudio.Count > 0 && !keptAudio.Any(t => t.IsDefault);
        return new RemuxPlan
        {
            FilePath = filePath,
            Source = tracks,
            Keep = kept,
            Removed = removed,
            Embed = options.EmbedSubtitles ? subtitlePaths.Where(p => Embeddable.Contains(Path.GetExtension(p))).Order(StringComparer.OrdinalIgnoreCase).Select(p => Read(filePath, p)).ToList() : [],
            NewDefaultAudioId = losesDefault ? (keptAudio.Find(t => !t.IsCommentary) ?? keptAudio[0]).Id : null,
            Note = note
        };
    }

    private static int GetRank(string language, IReadOnlyList<string> languages)
    {
        for (var i = 0; i < languages.Count; i++)
        {
            if (LanguageCodes.AreSame(languages[i], language)) return i;
        }

        return languages.Count;
    }

    private static EmbeddedSubtitle Read(string videoPath, string subtitlePath)
    {
        var baseName = Path.GetFileNameWithoutExtension(videoPath);
        var subtitle = ExternalSubtitleParser.Parse(baseName, Path.GetFileName(subtitlePath));
        var markers = Path.GetFileNameWithoutExtension(SidecarMatcher.GetSuffix(baseName, Path.GetFileName(subtitlePath))).Split('.', '-', '_', ' ', '[', ']', '(', ')');
        var isHearingImpaired = markers.Any(m => HearingImpairedMarkers.Contains(m) && !(m.Equals("hi", StringComparison.OrdinalIgnoreCase) && subtitle.Language == "hi"));
        return new EmbeddedSubtitle(subtitlePath, subtitle.Language ?? LanguageCodes.Undefined, subtitle.IsForced, isHearingImpaired);
    }
}
