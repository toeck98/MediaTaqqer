using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Import;

public enum MediaKind
{
    Show,
    Movie
}

/// <summary>Wie weit einer Zuordnung zu trauen ist. Höhere Werte sind schlechter, der schlechteste Hinweis bestimmt die Stufe.</summary>
public enum ImportLevel
{
    /// <summary>Darf vorausgewählt werden.</summary>
    Sure,

    /// <summary>Wahrscheinlich richtig, muss aber bestätigt werden.</summary>
    Check,

    /// <summary>Titel oder Folge fehlt, nicht ausführbar.</summary>
    Open,

    /// <summary>Die Zuordnung mag stimmen, aber Datei oder Ziel sind gerade nicht bereit.</summary>
    Blocked
}

/// <summary>Ein Grund für die Einstufung, im Klartext für die Oberfläche.</summary>
public sealed record ImportIssue(ImportLevel Level, string Message);

/// <summary>Eine Serie oder ein Film, wie TMDb ihn kennt.</summary>
public sealed record TitleInfo
{
    public required MediaKind Kind { get; init; }
    public required int TmdbId { get; init; }

    /// <summary>In der eingestellten Sprache, sonst der Originaltitel.</summary>
    public required string Title { get; init; }

    /// <summary>Sprache, in der der Titel geladen wurde, z. B. „de-DE“. <c>null</c>, wenn unbekannt.</summary>
    public string? Language { get; init; }
    public string OriginalTitle { get; init; } = string.Empty;
    public IReadOnlyList<string> OtherTitles { get; init; } = [];
    public string? OriginalLanguage { get; init; }

    /// <summary>Genre-IDs von TMDb, <c>null</c>, wenn TMDb keine nennt.</summary>
    public IReadOnlyList<int>? Genres { get; init; }
    public int? Year { get; init; }
    public string? ImdbId { get; init; }
    public int? TvdbId { get; init; }

    /// <summary>Laufzeit eines Films, bei Serien steht sie an der Folge.</summary>
    public TimeSpan? Runtime { get; init; }
    public string? PosterUrl { get; init; }

    public string DisplayName => Year == null ? Title : $"{Title} ({Year})";
    public IEnumerable<string> AllTitles => OtherTitles.Prepend(OriginalTitle).Prepend(Title).Where(t => t.Length > 0);
}

/// <summary>Eine Folge, der eine Datei zugeordnet ist.</summary>
/// <param name="HasTitle"><c>false</c>, solange es nur einen Platzhalter wie „Folge 5“ gibt.</param>
public sealed record EpisodeInfo(int Season, int Number, string Title, bool HasTitle = true, TimeSpan? Runtime = null, DateTime? AirDate = null);

/// <summary>Was in der Datei selbst steht, im Unterschied zu den Behauptungen im Namen.</summary>
public sealed record MediaDetails
{
    public TimeSpan? Duration { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public HdrFormats Hdr { get; init; }
    public string? VideoCodec { get; init; }
    public IReadOnlyList<MkvTrack> Tracks { get; init; } = [];

    /// <summary>Anzahl der Tonspuren, <c>null</c>, wenn sie sich nicht ermitteln ließ.</summary>
    public int? AudioTrackCount { get; init; }
    public int? Resolution => Width is { } width && Height is { } height ? VideoFormat.GetResolution(width, height) : null;
}

/// <summary>Alles, was über eine Datei im Eingang bekannt ist. Daraus leiten die Regeln ihre Hinweise ab.</summary>
public sealed record ImportCandidate
{
    public required MediaFile File { get; init; }
    public required ReleaseName Name { get; init; }
    public IReadOnlyList<string> NameConflicts { get; init; } = [];

    /// <summary><c>null</c>, wenn die Datei nicht lesbar war.</summary>
    public MediaDetails? Details { get; init; }
    public TitleInfo? Title { get; init; }
    public IReadOnlyList<EpisodeInfo> Episodes { get; init; } = [];

    /// <summary>Titel und Folge wurden von Hand festgelegt.</summary>
    public bool IsManual { get; init; }

    /// <summary>Die Überwachung hat die Datei lange genug beobachtet, oder ein anderes Programm hat sie als fertig gemeldet.</summary>
    public bool IsComplete { get; init; }

    public TimeSpan? ExpectedRuntime => Title?.Kind == MediaKind.Movie
        ? Title.Runtime
        : Episodes.Count > 0 && Episodes.All(e => e.Runtime != null) ? Episodes.Aggregate(TimeSpan.Zero, (sum, e) => sum + e.Runtime!.Value) : null;
}
