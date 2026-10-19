using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public class FileService
{
    private static readonly string[] DefaultVideoExtensions = [".mkv", ".mp4", ".avi", ".mov", ".m4v", ".wmv"];
    private static readonly string[] SidecarExtensions = [".srt", ".sub", ".idx", ".nfo", "-thumb.jpg", ".jpg", ".png"];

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

                    // Finde zugehörige Sidecar-Dateien (.srt, .nfo etc.)
                    var baseNameWithoutExt = Path.GetFileNameWithoutExtension(file.Name);
                    try
                    {
                        var dir = file.Directory;
                        if (dir != null)
                        {
                            var sidecars = dir.EnumerateFiles($"{baseNameWithoutExt}*.*")
                                .Where(s => !s.FullName.Equals(file.FullName, StringComparison.OrdinalIgnoreCase))
                                .Where(s => SidecarExtensions.Any(ext => s.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                                .Select(s => s.FullName)
                                .ToList();

                            mediaFile.CompanionFiles = sidecars;
                        }
                    }
                    catch
                    {
                        // Berechtigungs- oder Lesefehler bei Sidecars ignorieren
                    }

                    result.Add(mediaFile);
                }
            }
            catch (Exception)
            {
                // Verzeichnislesefehler abfangen
            }

            return result.OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase).ToList();
        }, ct);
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

