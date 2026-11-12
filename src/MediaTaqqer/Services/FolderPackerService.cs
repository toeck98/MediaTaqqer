using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public class FolderPackerService
{
    private readonly FileService _fileService;

    public FolderPackerService(FileService fileService)
    {
        _fileService = fileService;
    }

    public List<PackerPlanItem> PlanConsolidation(
        IEnumerable<string> sourceFolders,
        string destinationFolder,
        bool moveNonVideosToTrash = true)
    {
        var plan = new List<PackerPlanItem>();
        if (string.IsNullOrWhiteSpace(destinationFolder)) return plan;

        var videoExtensions = new HashSet<string>(
            [".mkv", ".mp4", ".avi", ".mov", ".m4v", ".wmv", ".ts", ".m2ts", ".webm", ".flv"],
            StringComparer.OrdinalIgnoreCase);

        foreach (var folder in sourceFolders.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
        {
            try
            {
                var files = Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories);
                foreach (var file in files)
                {
                    var fileInfo = new FileInfo(file);
                    var isVideo = videoExtensions.Contains(fileInfo.Extension);

                    string targetPath;
                    if (isVideo)
                    {
                        targetPath = Path.Combine(destinationFolder, fileInfo.Name);
                    }
                    else if (moveNonVideosToTrash)
                    {
                        targetPath = Path.Combine(destinationFolder, "trash", fileInfo.Name);
                    }
                    else
                    {
                        // Datei im Ursprungsordner belassen
                        continue;
                    }

                    plan.Add(new PackerPlanItem
                    {
                        SourcePath = file,
                        DestinationPath = targetPath,
                        IsVideo = isVideo,
                        FileSizeBytes = fileInfo.Length,
                        SourceFolder = folder
                    });
                }
            }
            catch
            {
                // Fehler beim Lesen einzelner Ordner abfangen
            }
        }

        return plan;
    }

    public List<PackerPlanItem> PlanMoviePacking(
        string moviesFolder,
        IEnumerable<MediaFile> movieFiles)
    {
        var plan = new List<PackerPlanItem>();
        if (string.IsNullOrWhiteSpace(moviesFolder)) return plan;

        foreach (var movie in movieFiles)
        {
            var baseName = Path.GetFileNameWithoutExtension(movie.FileName);
            var movieSubfolder = Path.Combine(moviesFolder, baseName);

            // Hauptdatei in Unterordner
            plan.Add(new PackerPlanItem
            {
                SourcePath = movie.FullPath,
                DestinationPath = Path.Combine(movieSubfolder, movie.FileName),
                IsVideo = true,
                FileSizeBytes = movie.FileSizeBytes,
                SourceFolder = movie.DirectoryPath
            });

            // Sidecars ebenfalls in den neuen Film-Unterordner
            foreach (var sidecar in movie.CompanionFiles)
            {
                var sidecarName = Path.GetFileName(sidecar.Replace('\\', '/'));
                var sidecarInfo = new FileInfo(sidecar);
                plan.Add(new PackerPlanItem
                {
                    SourcePath = sidecar,
                    DestinationPath = Path.Combine(movieSubfolder, sidecarName),
                    IsVideo = false,
                    FileSizeBytes = sidecarInfo.Exists ? sidecarInfo.Length : 0,
                    SourceFolder = movie.DirectoryPath
                });
            }
        }

        return plan;
    }

    public async Task<PackerExecutionResult> ExecutePackingAsync(
        IEnumerable<PackerPlanItem> planItems,
        bool deleteEmptySourceFolders = true,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var items = planItems.ToList();
            var result = new PackerExecutionResult();
            var affectedSourceFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int total = items.Count;

            for (int i = 0; i < total; i++)
            {
                if (ct.IsCancellationRequested) break;
                var item = items[i];

                try
                {
                    if (File.Exists(item.SourcePath))
                    {
                        var targetDir = Path.GetDirectoryName(item.DestinationPath);
                        if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                        {
                            Directory.CreateDirectory(targetDir);
                        }

                        if (!item.SourcePath.Equals(item.DestinationPath, StringComparison.OrdinalIgnoreCase))
                        {
                            // Falls Zieldatei schon existiert, nicht überschreiben sondern umbenennen
                            var finalDest = GetUniqueFilePath(item.DestinationPath);
                            File.Move(item.SourcePath, finalDest);
                            result.MovedFiles.Add((item.SourcePath, finalDest));
                        }

                        affectedSourceFolders.Add(item.SourceFolder);
                        result.SuccessCount++;
                    }
                }
                catch (Exception ex)
                {
                    result.Errors.Add((item.SourcePath, ex.Message));
                }

                progress?.Report((int)((double)(i + 1) / total * 100));
            }

            // Leere Quellordner löschen falls gewünscht
            if (deleteEmptySourceFolders)
            {
                foreach (var folder in affectedSourceFolders)
                {
                    TryDeleteEmptyDirectories(folder);
                }
            }

            return result;
        }, ct);
    }

    private static void TryDeleteEmptyDirectories(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return;

            foreach (var directory in Directory.GetDirectories(path))
            {
                TryDeleteEmptyDirectories(directory);
            }

            if (!Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path, false);
            }
        }
        catch
        {
            // Berechtigungsfehler beim Löschen ignorieren
        }
    }

    private static string GetUniqueFilePath(string filePath)
    {
        if (!File.Exists(filePath)) return filePath;

        var dir = Path.GetDirectoryName(filePath) ?? "";
        var nameWithoutExt = Path.GetFileNameWithoutExtension(filePath);
        var ext = Path.GetExtension(filePath);

        int counter = 1;
        string newPath;
        do
        {
            newPath = Path.Combine(dir, $"{nameWithoutExt} ({counter++}){ext}");
        } while (File.Exists(newPath));

        return newPath;
    }
}

public class PackerPlanItem
{
    public string SourcePath { get; set; } = string.Empty;
    public string DestinationPath { get; set; } = string.Empty;
    public string SourceFolder { get; set; } = string.Empty;
    public bool IsVideo { get; set; }
    public long FileSizeBytes { get; set; }

    public string SourceFileName => Path.GetFileName(SourcePath);
    public string DestinationFileName => Path.GetFileName(DestinationPath);

    public string FormattedSize => FileSizeBytes >= 1024 * 1024
        ? $"{(double)FileSizeBytes / (1024 * 1024):F1} MB"
        : $"{(double)FileSizeBytes / 1024:F0} KB";
}

public class PackerExecutionResult
{
    public int SuccessCount { get; set; }
    public List<(string Source, string Destination)> MovedFiles { get; set; } = [];
    public List<(string Source, string Error)> Errors { get; set; } = [];
}
