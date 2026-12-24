using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.FileSystem;

public class FileService(IFileAccessPolicy policy)
{
    private static readonly string[] DefaultVideoExtensions = [".mkv", ".mp4", ".avi", ".mov", ".m4v", ".wmv"];

    /// <summary>Alles, was in Eingang und Bibliothek als Video gilt.</summary>
    public static readonly IReadOnlyList<string> AllVideoExtensions =
        [.. DefaultVideoExtensions, ".ts", ".m2ts", ".mpg", ".mpeg", ".webm"];

    public static bool IsVideo(string path) => AllVideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Sucht Videodateien. Nicht lesbare Unterordner oder Dateien brechen den Scan nicht ab, sondern stehen in
    /// <see cref="DirectoryScan.Problems"/>; das gilt auch für den Startordner selbst.
    /// </summary>
    public Task<DirectoryScan> ScanDirectoryAsync(
        string directoryPath,
        bool recursive = false,
        IEnumerable<string>? extensions = null,
        CancellationToken ct = default)
    {
        var requested = extensions?.ToList();
        var allowedExtensions = new HashSet<string>(
            requested is { Count: > 0 } ? requested : DefaultVideoExtensions, StringComparer.OrdinalIgnoreCase);

        return Task.Run(() => Scan(directoryPath, recursive, allowedExtensions, ct), ct);
    }

    private DirectoryScan Scan(string rootPath, bool recursive, HashSet<string> allowedExtensions, CancellationToken ct)
    {
        var files = new List<MediaFile>();
        var problems = new List<ScanProblem>();

        // Ordner einzeln abarbeiten statt mit SearchOption.AllDirectories: dort beendet der erste gesperrte
        // Unterordner die ganze Auflistung.
        var pending = new Stack<DirectoryInfo>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        pending.Push(new DirectoryInfo(rootPath));

        while (pending.TryPop(out var directory))
        {
            ct.ThrowIfCancellationRequested();

            if (policy.GetDenialReason(directory.FullName, FileAccessKind.Read) is { } denied)
            {
                problems.Add(new ScanProblem(policy.ToDisplayPath(directory.FullName), denied));
                continue;
            }

            try
            {
                // Verknüpfte Ordner werden verfolgt, aber jeder echte Ordner nur einmal (Schutz vor Schleifen)
                var realPath = directory.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? directory.FullName;
                if (!visited.Add(realPath)) continue;

                if (recursive)
                {
                    foreach (var subdirectory in directory.EnumerateDirectories().Where(d => !RecycleBin.IsRecycleBin(d.FullName)))
                    {
                        pending.Push(subdirectory);
                    }
                }

                foreach (var file in directory.EnumerateFiles())
                {
                    ct.ThrowIfCancellationRequested();
                    if (allowedExtensions.Contains(file.Extension))
                    {
                        AddFile(file, files, problems);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add(new ScanProblem(policy.ToDisplayPath(directory.FullName), DescribeAccessError(ex)));
            }
        }

        AssignSidecars(files, problems, ct);

        return new DirectoryScan(files.OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase).ToList(), problems);
    }

    private void AddFile(FileInfo file, List<MediaFile> files, List<ScanProblem> problems)
    {
        try
        {
            // Bei Verknüpfungen zählen Größe und Zeiten des Ziels; ein fehlendes Ziel meldet .NET nicht von selbst
            var content = file.ResolveLinkTarget(returnFinalTarget: true) as FileInfo ?? file;
            var reason = content.Exists
                ? policy.GetDenialReason(file.FullName, FileAccessKind.Read)
                : "Ziel der Verknüpfung fehlt";
            if (reason != null)
            {
                problems.Add(new ScanProblem(policy.ToDisplayPath(file.FullName), reason));
                return;
            }

            files.Add(new MediaFile
            {
                FullPath = file.FullName,
                FileName = file.Name,
                DirectoryPath = file.DirectoryName ?? string.Empty,
                Extension = file.Extension,
                FileSizeBytes = content.Length,
                CreationTime = content.CreationTime,
                LastWriteTime = content.LastWriteTime
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // z. B. eine während des Scans gelöschte Datei
            problems.Add(new ScanProblem(policy.ToDisplayPath(file.FullName), DescribeAccessError(ex)));
        }
    }

    private static string DescribeAccessError(Exception exception) => exception switch
    {
        UnauthorizedAccessException => "Zugriff verweigert",
        DirectoryNotFoundException => "Ordner nicht gefunden",
        FileNotFoundException => "Datei nicht gefunden",
        _ => exception.Message
    };

    /// <summary>
    /// Ordnet Begleitdateien (Untertitel, .nfo, Thumbnails) den gescannten Videos zu.
    /// Pro Verzeichnis wird nur einmal aufgelistet; eine Begleitdatei gehört dem Video mit dem
    /// längsten passenden Basisnamen (Trennzeichen-Regel siehe <see cref="SidecarMatcher"/>).
    /// </summary>
    private void AssignSidecars(List<MediaFile> mediaFiles, List<ScanProblem> problems, CancellationToken ct)
    {
        var videoPaths = new HashSet<string>(mediaFiles.Select(f => f.FullPath), StringComparer.OrdinalIgnoreCase);

        foreach (var group in mediaFiles.GroupBy(f => f.DirectoryPath, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();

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
                // Die Videos bleiben nutzbar, fehlende Begleitdateien müssen aber auffallen: sie blieben sonst
                // beim Umbenennen unbemerkt zurück.
                problems.Add(new ScanProblem(policy.ToDisplayPath(group.Key), $"Begleitdateien nicht lesbar ({DescribeAccessError(ex)})"));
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

    /// <summary>Unterordner, alphabetisch sortiert.</summary>
    /// <exception cref="IOException">Der Ordner fehlt oder ist nicht lesbar.</exception>
    /// <exception cref="UnauthorizedAccessException">Der Zugriff wurde verweigert.</exception>
    public List<string> GetSubdirectories(string currentPath)
    {
        policy.EnsureAllowed(currentPath, FileAccessKind.Read);
        return Directory.GetDirectories(currentPath)
            .Where(d => !RecycleBin.IsRecycleBin(d))
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
