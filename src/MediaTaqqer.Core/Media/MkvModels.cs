namespace MediaTaqqer.Core.Media;

public enum TrackType
{
    Video,
    Audio,
    Subtitles
}

public class MkvTrack
{
    public int Id { get; set; }
    public TrackType Type { get; set; }
    public string Codec { get; set; } = string.Empty;
    public string CodecFriendly { get; set; } = string.Empty;
    public string Language { get; set; } = "und";

    /// <summary>Genauere Sprachangabe nach BCP 47 (z. B. <c>de-AT</c>), sofern die Datei eine enthält.</summary>
    public string? LanguageIetf { get; set; }
    public string? Name { get; set; }
    public bool IsDefault { get; set; }
    public bool IsForced { get; set; }
    public bool IsHearingImpaired { get; set; }
    public bool IsCommentary { get; set; }
    public string? Properties { get; set; }

    /// <summary>Bildgröße in Pixeln, nur bei Videospuren.</summary>
    public int? Width { get; set; }
    public int? Height { get; set; }

    /// <summary>Kennung der Helligkeitskurve nach ITU-T H.273: 16 steht für HDR10, 18 für HLG.</summary>
    public int? TransferCharacteristics { get; set; }

    /// <summary>Anzahl der Tonkanäle, nur bei Tonspuren.</summary>
    public int? Channels { get; set; }
    public ulong? Uid { get; set; }
}

public class MkvFileInfo
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(FilePath);
    public string? Title { get; set; }
    public TimeSpan Duration { get; set; }
    public List<MkvTrack> Tracks { get; set; } = [];

    public MkvTrack? GetDefaultAudio() => Tracks.FirstOrDefault(t => t.Type == TrackType.Audio && t.IsDefault);
    public MkvTrack? GetDefaultSubtitle() => Tracks.FirstOrDefault(t => t.Type == TrackType.Subtitles && t.IsDefault);
    public IEnumerable<MkvTrack> GetAudioTracks() => Tracks.Where(t => t.Type == TrackType.Audio);
    public IEnumerable<MkvTrack> GetSubtitleTracks() => Tracks.Where(t => t.Type == TrackType.Subtitles);
}

public class TrackEdit
{
    public int TrackId { get; set; }
    public ulong? TrackUid { get; set; }
    public string Property { get; set; } = string.Empty; // e.g. "language", "name", "flag-default", "flag-forced", "flag-hearing-impaired", "flag-commentary"

    /// <summary><c>null</c> entfernt die Eigenschaft (z. B. einen Spurnamen, den es vorher nicht gab).</summary>
    public string? Value { get; set; } = string.Empty;
}

