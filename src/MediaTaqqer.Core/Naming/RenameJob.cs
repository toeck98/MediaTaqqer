using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.Naming;

public class SeriesProfile
{
    public string SeriesName { get; set; } = string.Empty;
    public int SeasonNumber { get; set; } = 1;
    public MediaType Type { get; set; } = MediaType.Series;
    public int EpisodeNumberPadding { get; set; } = 2; // z.B. 2 -> E01, 3 -> E001
    public bool CreateSeasonFolders { get; set; } = true;
    public bool SyncCompanionFiles { get; set; } = true;
    public bool ReplaceUmlauts { get; set; } = false;
    public int? Year { get; set; }

    /// <summary>
    /// Jellyfin-Konvention: Serienname, Staffel 2-stellig, Episode mit <see cref="EpisodeNumberPadding"/> Stellen, Titel.
    /// Ohne explizites Zahlenformat entspricht das bei Standard-Padding <c>S{Season:D2}E{Episode:D2}</c>.
    /// </summary>
    public const string DefaultNamingPattern = "{SeriesName} S{Season}E{Episode} {Title}";

    /// <summary>
    /// Namensmuster für Serien/Dokus (Platzhalter siehe <c>NamingPatternFormatter</c>).
    /// <c>null</c> oder leer = <see cref="DefaultNamingPattern"/>. Filme sind davon nicht betroffen.
    /// </summary>
    public string? NamingPattern { get; set; }
}

public class RenameJob
{
    public MediaFile SourceFile { get; set; } = new();
    public Episode? TargetEpisode { get; set; }

    /// <summary>Film-Jobs brauchen keine Folge, ihr Name entsteht aus Titel und Jahr.</summary>
    public bool IsFilm { get; init; }
    public string OriginalFileName => SourceFile.FileName;
    public string NewFileName { get; set; } = string.Empty;
    public string OriginalDirectory => SourceFile.DirectoryPath;
    public string TargetDirectory { get; set; } = string.Empty;
    public RenameStatus Status { get; set; } = RenameStatus.Pending;
    public string? Message { get; set; }
    public List<CompanionRenameItem> CompanionRenames { get; set; } = [];

    public string OriginalFullPath => SourceFile.FullPath;
    public string NewFullPath => Path.Combine(TargetDirectory, NewFileName);
}

public class CompanionRenameItem
{
    public string OriginalPath { get; set; } = string.Empty;
    public string NewPath { get; set; } = string.Empty;
    public string Extension => Path.GetExtension(OriginalPath);
}
