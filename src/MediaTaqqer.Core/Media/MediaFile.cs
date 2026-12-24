using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Media;

public enum MediaType
{
    Series,
    Film,
    Documentary
}

public enum RenameStatus
{
    Pending,
    Ok,
    Warning,
    Conflict,
    Done,
    Error
}

public class MediaFile
{
    public string FullPath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string DirectoryPath { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public DateTime? CreationTime { get; set; }
    public DateTime? LastWriteTime { get; set; }
    public string? MetadataTitle { get; set; }
    public List<string> CompanionFiles { get; set; } = [];

    public string FormattedSize => FileSizeText.Format(FileSizeBytes);
}

