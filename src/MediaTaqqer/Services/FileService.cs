using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public class FileService
{
    private static readonly string[] DefaultVideoExtensions = [".mkv", ".mp4", ".avi", ".mov", ".m4v", ".wmv"];

    public async Task<List<MediaFile>> ScanDirectoryAsync(
        string directoryPath,
        bool recursive = false,
        IEnumerable<string>? extensions = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var result = new List<MediaFile>();
            if (!Directory.Exists(directoryPath))
                return result;

            var allowedExts = (extensions != null && extensions.Any())
                ? new HashSet<string>(extensions, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(DefaultVideoExtensions, StringComparer.OrdinalIgnoreCase);

            var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

            try
            {
                var directoryInfo = new DirectoryInfo(directoryPath);
                var files = directoryInfo.EnumerateFiles("*.*", searchOption);

                foreach (var file in files)
                {
                    if (ct.IsCancellationRequested) break;

                    if (!allowedExts.Contains(file.Extension))
                        continue;

                    var mediaFile = new MediaFile
                    {
                        FullPath = file.FullName,
                        FileName = file.Name,
                        DirectoryPath = file.DirectoryName ?? directoryPath,
                        Extension = file.Extension,
                        FileSizeBytes = file.Length,
                        CreationTime = file.CreationTime,
                        LastWriteTime = file.LastWriteTime
                    };

                    result.Add(mediaFile);
                }
            }
            catch (Exception)
            {
                // Verzeichnislesefehler abfangen
            }

            AssignSidecars(result, ct);

            return result.OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase).ToList();
        }, ct);
    }

    /// <summary>
    /// Ordnet Begleitdateien (Untertitel, .nfo, Thumbnails) den gescannten Videos zu.
    /// Pro Verzeichnis wird nur einmal aufgelistet; eine Begleitdatei gehört dem Video mit dem
    /// längsten passenden Basisnamen (Trennzeichen-Regel siehe <see cref="SidecarMatcher"/>).
    /// </summary>
    private static void AssignSidecars(List<MediaFile> mediaFiles, CancellationToken ct)
    {
        var videoPaths = new HashSet<string>(mediaFiles.Select(f => f.FullPath), StringComparer.OrdinalIgnoreCase);

        foreach (var group in mediaFiles.GroupBy(f => f.DirectoryPath, StringComparer.OrdinalIgnoreCase))
        {
            if (ct.IsCancellationRequested) return;

            var videos = group
                .Select(f => (File: f, BaseName: Path.GetFileNameWithoutExtension(f.FileName)))
                .ToList();

            List<FileInfo> candidates;
            try
            {
                candidates = new DirectoryInfo(group.Key)
                    .EnumerateFiles()
                    .Where(c => SidecarMatcher.HasSidecarExtension(c.Name) && !videoPaths.Contains(c.FullName))
                    .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Begleitdateien sind optional: ein nicht lesbares Verzeichnis führt nur zu fehlenden Sidecars,
                // die Videos selbst bleiben nutzbar.
                continue;
            }

            foreach (var candidate in candidates)
            {
                MediaFile? owner = null;
                var ownerBaseNameLength = -1;

                foreach (var (video, baseName) in videos)
                {
                    if (baseName.Length > ownerBaseNameLength && SidecarMatcher.BelongsTo(baseName, candidate.Name))
                    {
                        owner = video;
                        ownerBaseNameLength = baseName.Length;
                    }
                }

                owner?.CompanionFiles.Add(candidate.FullName);
            }
        }
    }

    public List<DriveInfo> GetLocalDrives()
    {
        try
        {
            return DriveInfo.GetDrives()
                .Where(d => d.IsReady)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public List<string> GetSubdirectories(string currentPath)
    {
        try
        {
            if (!Directory.Exists(currentPath))
                return [];

            return Directory.GetDirectories(currentPath)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return [];
        }
    }
}

