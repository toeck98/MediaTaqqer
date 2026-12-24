using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace MediaTaqqer.Core.Naming;

public class FolderPackerService
{
    /// <summary>Hier landete bis Version 1.4 der Beifang. Vorhandene Ordner werden nicht erneut eingeplant.</summary>
    private const string LegacyTrashFolderName = "trash";

    private static readonly HashSet<string> VideoExtensions = new(
        [".mkv", ".mp4", ".avi", ".mov", ".m4v", ".wmv", ".ts", ".m2ts", ".webm", ".flv"],
        StringComparer.OrdinalIgnoreCase);

    private readonly FileOperations _fileOperations;
    private readonly RecycleBin _recycleBin;
    private readonly DiskSpace _diskSpace;
    private readonly IFileAccessPolicy _policy;
    private readonly ILogger<FolderPackerService> _logger;

    public FolderPackerService(
        FileOperations fileOperations,
        RecycleBin recycleBin,
        DiskSpace diskSpace,
        IFileAccessPolicy policy,
        ILogger<FolderPackerService>? logger = null)
    {
        _fileOperations = fileOperations;
        _recycleBin = recycleBin;
        _diskSpace = diskSpace;
        _policy = policy;
        _logger = logger ?? NullLogger<FolderPackerService>.Instance;
    }

    /// <summary>
    /// Plant das flache Zusammenführen aller Videos der Quellordner in den Zielordner.
    /// <list type="bullet">
    /// <item>Begleitdateien (Untertitel, .nfo, Thumbnails), deren Name zu einem Video gehört, werden mit dem Video verschoben.</item>
    /// <item>Untertitel (.srt, .ass, .ssa, .sub, .idx, .sup, .vtt) und .nfo werden NIE weggeworfen;
    /// gehören sie zu keinem Video, bleiben sie unangetastet im Quellordner.</item>
    /// <item>Ein alter trash-Ordner des Ziels und bereits im Zielordner liegende Dateien werden nicht erneut eingeplant.</item>
    /// </list>
    /// Nicht lesbare Quellordner werden in <paramref name="errors"/> gemeldet (sofern angegeben).
    /// </summary>
    public List<PackerPlanItem> PlanConsolidation(
        IEnumerable<string> sourceFolders,
        string destinationFolder,
        bool discardOtherFiles = true,
        ICollection<string>? errors = null)
    {
        var plan = new List<PackerPlanItem>();
        if (string.IsNullOrWhiteSpace(destinationFolder)) return plan;

        var destinationFull = NormalizeDirectory(destinationFolder);
        var trashFull = NormalizeDirectory(Path.Combine(destinationFolder, LegacyTrashFolderName));

        foreach (var folder in sourceFolders.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
        {
            if (_policy.GetDenialReason(folder, FileAccessKind.Read) is { } denied)
            {
                errors?.Add($"{_policy.ToDisplayPath(folder)}: {denied}");
                continue;
            }

            try
            {
                var files = EnumerateFilesRecursive(folder)
                    .Where(f => !IsInsideDirectory(f, trashFull) && !IsDirectlyInDirectory(f, destinationFull))
                    .ToList();

                // Basisnamen aller Videos dieses Quellordners: Begleitdateien werden daran erkannt.
                var videoBaseNames = files
                    .Where(f => VideoExtensions.Contains(Path.GetExtension(f)))
                    .Select(f => Path.GetFileNameWithoutExtension(f))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var file in files)
                {
                    var fileInfo = new FileInfo(file);
                    var isVideo = VideoExtensions.Contains(fileInfo.Extension);

                    string? targetPath;
                    if (isVideo)
                    {
                        targetPath = Path.Combine(destinationFolder, fileInfo.Name);
                    }
                    else if (SidecarMatcher.HasSidecarExtension(fileInfo.Name)
                             && videoBaseNames.Any(b => SidecarMatcher.BelongsTo(b, fileInfo.Name)))
                    {
                        // Begleitdatei eines Videos: wandert mit dem Video in den Zielordner
                        targetPath = Path.Combine(destinationFolder, fileInfo.Name);
                    }
                    else if (SidecarMatcher.IsProtectedFile(fileInfo.Name))
                    {
                        // Untertitel und .nfo niemals in den Müll: im Ursprungsordner belassen
                        continue;
                    }
                    else if (discardOtherFiles)
                    {
                        targetPath = null; // Papierkorb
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
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Quellordner {Folder} konnte nicht vollständig gelesen werden", folder);
                errors?.Add($"{_policy.ToDisplayPath(folder)}: {ex.Message}");
            }
        }

        return plan;
    }

    private static IEnumerable<string> EnumerateFilesRecursive(string folder)
    {
        // AttributesToSkip = 0: wie bisher auch versteckte Dateien erfassen;
        // IgnoreInaccessible: ein gesperrter Unterordner bricht nicht den gesamten Scan ab.
        return Directory.EnumerateFiles(folder, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = 0
        }).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}{RecycleBin.FolderName}{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeDirectory(string path)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static bool IsInsideDirectory(string filePath, string normalizedDirectory)
    {
        var fullPath = Path.GetFullPath(filePath);
        return fullPath.StartsWith(normalizedDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDirectlyInDirectory(string filePath, string normalizedDirectory)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        return string.Equals(directory, normalizedDirectory, StringComparison.OrdinalIgnoreCase);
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
        CancellationToken ct = default,
        IChangeJournal? journal = null)
    {
        return await Task.Run(() =>
        {
            var items = planItems.ToList();
            var transfers = items.Where(i => i.DestinationPath != null).Select(i => new PlannedTransfer(i.SourcePath, i.DestinationPath!, i.FileSizeBytes));
            if (_diskSpace.GetProblem(transfers) is { } problem) throw new IOException(problem);

            var result = new PackerExecutionResult();
            var affectedSourceFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int total = items.Count;

            for (int i = 0; i < total; i++)
            {
                if (ct.IsCancellationRequested)
                {
                    // Kooperativer Abbruch zwischen zwei Dateien: Teilergebnis statt Exception,
                    // damit die UI weiß, was bereits verschoben wurde.
                    result.WasCancelled = true;
                    break;
                }

                var item = items[i];

                try
                {
                    if (!File.Exists(item.SourcePath))
                    {
                        result.Errors.Add((item.SourcePath, "Quelldatei existiert nicht mehr."));
                    }
                    else if (item.DestinationPath == null)
                    {
                        result.MovedFiles.Add((item.SourcePath, _recycleBin.Discard(item.SourcePath, journal)));
                        affectedSourceFolders.Add(item.SourceFolder);
                        result.SuccessCount++;
                    }
                    else
                    {
                        var targetDir = Path.GetDirectoryName(item.DestinationPath);
                        if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                        {
                            // Neu angelegte Ordner (z. B. Film-Unterordner) merken: Undo räumt genau diese wieder auf
                            _fileOperations.CreateDirectoryTracked(targetDir, result.CreatedDirectories, journal);
                        }

                        if (!item.SourcePath.Equals(item.DestinationPath, StringComparison.OrdinalIgnoreCase))
                        {
                            // Falls Zieldatei schon existiert, nicht überschreiben sondern umbenennen
                            var finalDest = GetUniqueFilePath(item.DestinationPath);
                            _fileOperations.MoveFile(item.SourcePath, finalDest, journal);
                            result.MovedFiles.Add((item.SourcePath, finalDest));
                        }

                        affectedSourceFolders.Add(item.SourceFolder);
                        result.SuccessCount++;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Datei {File} konnte nicht verschoben werden", item.SourcePath);
                    result.Errors.Add((item.SourcePath, ex.Message));
                }

                progress?.Report((int)((double)(i + 1) / total * 100));
            }

            // Leere Quellordner löschen falls gewünscht
            if (deleteEmptySourceFolders)
            {
                foreach (var folder in affectedSourceFolders)
                {
                    TryDeleteEmptyDirectories(folder, journal);
                }
            }

            return result;
        }, CancellationToken.None); // Abbruch wird in der Schleife ausgewertet (Teilergebnis statt Exception)
    }

    private void TryDeleteEmptyDirectories(string path, IChangeJournal? journal)
    {
        try
        {
            // Verknüpfungen nicht folgen: Was dahinter liegt, gehört nicht zum Quellordner
            if (!Directory.Exists(path) || new DirectoryInfo(path).LinkTarget != null) return;

            foreach (var directory in Directory.GetDirectories(path))
            {
                TryDeleteEmptyDirectories(directory, journal);
            }

            _fileOperations.DeleteDirectoryIfEmpty(path, journal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Aufräumen ist optional: ein nicht löschbarer Ordner (gesperrt, keine Rechte) bricht nichts ab,
            // wird aber protokolliert.
            _logger.LogInformation(ex, "Leerer Ordner {Folder} konnte nicht entfernt werden", path);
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

    /// <summary><c>null</c>: Die Datei kommt in den Papierkorb.</summary>
    public string? DestinationPath { get; set; } = string.Empty;
    public string SourceFolder { get; set; } = string.Empty;
    public bool IsVideo { get; set; }
    public long FileSizeBytes { get; set; }

    public string SourceFileName => Path.GetFileName(SourcePath);

    public string FormattedSize => FileSizeText.Format(FileSizeBytes);
}

public class PackerExecutionResult
{
    public int SuccessCount { get; set; }

    /// <summary>True, wenn der Vorgang über das CancellationToken vorzeitig beendet wurde (Teilergebnis).</summary>
    public bool WasCancelled { get; set; }
    public List<(string Source, string Destination)> MovedFiles { get; set; } = [];

    /// <summary>Verzeichnisse, die der Vorgang neu angelegt hat - für das Undo.</summary>
    public List<string> CreatedDirectories { get; set; } = [];
    public List<(string Source, string Error)> Errors { get; set; } = [];
}
