namespace MediaTaqqer.Models;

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
}

public class RenameJob
{
    public MediaFile SourceFile { get; set; } = new();
    public Episode? TargetEpisode { get; set; }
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
