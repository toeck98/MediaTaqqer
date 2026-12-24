namespace MediaTaqqer.Core.Parsing;

public enum VideoSource
{
    Unknown,
    Cam,
    Dvd,
    Tv,
    WebRip,
    WebDl,
    BluRay,
    Remux
}

[Flags]
public enum HdrFormats
{
    None = 0,
    Hlg = 1,
    Hdr10 = 2,
    Hdr10Plus = 4,
    DolbyVision = 8
}

/// <summary>Was sich aus einem Datei- oder Ordnernamen lesen lässt. Fehlt eine Angabe, ist sie leer, geraten wird nichts.</summary>
public sealed record ReleaseName
{
    /// <summary>Titel ohne Jahr, Nummern und technische Angaben. Leer, wenn der Name nur aus Angaben besteht („S01E02.mkv“).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Andere mögliche Lesarten, z. B. „Death Race 2000“ neben „Death Race“ mit Jahr 2000.</summary>
    public IReadOnlyList<string> TitleVariants { get; init; } = [];
    public int? Year { get; init; }

    /// <summary>0 steht für Specials.</summary>
    public int? Season { get; init; }
    public IReadOnlyList<int> Episodes { get; init; } = [];

    /// <summary>Durchlaufende Nummer ohne Staffel, wie bei Anime üblich.</summary>
    public IReadOnlyList<int> AbsoluteEpisodes { get; init; } = [];

    /// <summary>Buchstabe einer aufgeteilten Folge („S01E05a“).</summary>
    public char? EpisodePart { get; init; }

    /// <summary>Text hinter der Folgennummer.</summary>
    public string? EpisodeTitle { get; init; }
    public DateOnly? AirDate { get; init; }

    /// <summary>Steht für eine ganze Staffel oder mehrere, nicht für eine Folge.</summary>
    public bool IsSeasonPack { get; init; }

    /// <summary>Teil eines Films auf mehreren Datenträgern („CD1“).</summary>
    public int? DiscNumber { get; init; }

    /// <summary>Zeilenzahl, z. B. 1080.</summary>
    public int? Resolution { get; init; }
    public VideoSource Source { get; init; }
    public HdrFormats Hdr { get; init; }

    /// <summary>Zweistellige Codes der genannten Tonspuren.</summary>
    public IReadOnlyList<string> Languages { get; init; } = [];

    /// <summary>„DL“ oder „ML“: Die Originalsprache ist zusätzlich enthalten.</summary>
    public bool IncludesOriginalLanguage { get; init; }

    /// <summary>„Subbed“: Die genannte Sprache gibt es nur als Untertitel, sie steht dann nicht in <see cref="Languages"/>.</summary>
    public IReadOnlyList<string> SubtitleLanguages { get; init; } = [];

    /// <summary>Fassung, z. B. „Director's Cut“.</summary>
    public string? Edition { get; init; }

    /// <summary>„Proper“, „Repack“ oder „v2“: ersetzt eine fehlerhafte frühere Veröffentlichung.</summary>
    public bool IsRevised { get; init; }
    public string? Group { get; init; }
    public bool IsSample { get; init; }

    /// <summary>Trailer, Making-of und Ähnliches.</summary>
    public bool IsExtra { get; init; }

    public int? TmdbId { get; init; }
    public int? TvdbId { get; init; }
    public string? ImdbId { get; init; }

    /// <summary>Sieht nach einer Serienfolge aus.</summary>
    public bool IsEpisode => Season != null || Episodes.Count > 0 || AbsoluteEpisodes.Count > 0 || AirDate != null;
    public bool HasId => TmdbId != null || TvdbId != null || ImdbId != null;
}
