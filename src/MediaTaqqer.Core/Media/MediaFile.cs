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

    public string FormattedSize
    {
        get
        {
            if (FileSizeBytes >= 1024L * 1024L * 1024L)
                return $"{(double)FileSizeBytes / (1024L * 1024L * 1024L):F2} GB";
            if (FileSizeBytes >= 1024L * 1024L)
                return $"{(double)FileSizeBytes / (1024L * 1024L):F1} MB";
            if (FileSizeBytes >= 1024L)
                return $"{(double)FileSizeBytes / 1024L:F0} KB";
            return $"{FileSizeBytes} B";
        }
    }
}

