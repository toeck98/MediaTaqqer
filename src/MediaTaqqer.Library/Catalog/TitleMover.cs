using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.History;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.Catalog;

/// <summary>Ergebnis eines geplanten oder ausgeführten kompletten Serien-Umzugs.</summary>
public sealed record TitleMoveResult(string SourceFolder, string TargetFolder, int MovedFiles, long MovedBytes, IReadOnlyList<string> Errors)
{
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
/// Zieht einen vorhandenen Titelordner vollständig auf einen anderen Zielordner derselben Kategorie um (Entscheidung S2/S9).
/// Alle Dateien werden über <see cref="FileTransfer"/> und <see cref="OperationHistory"/> gesichert verschoben, damit
/// Abbruch und Rückgängig jederzeit möglich bleiben.
/// </summary>
public sealed class TitleMover(
    FileTransfer transfer,
    FileOperations fileOperations,
    DiskSpace diskSpace,
    OperationHistory history,
    LibraryScanner scanner,
    IFileAccessPolicy policy,
    ILogger<TitleMover>? logger = null)
{
    private readonly ILogger _logger = logger ?? NullLogger<TitleMover>.Instance;

    /// <summary>Gesamtgröße aller regulären Dateien im Titelordner in Bytes.</summary>
    public long GetFolderBytes(string folder)
    {
        if (!Directory.Exists(folder)) return 0;
        policy.EnsureAllowed(folder, FileAccessKind.Read);
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(FileTransfer.PartSuffix, StringComparison.OrdinalIgnoreCase))
            .Sum(f => new FileInfo(f).Length);
    }

    /// <summary>Verschiebt den gesamten Titelordner nach <paramref name="targetLibrary"/> und liest den Titel neu ein.</summary>
    public async Task<TitleMoveResult> MoveAsync(
        MediaKind kind, string sourceFolder, string targetLibrary, long extraBytes = 0, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        policy.EnsureAllowed(sourceFolder, FileAccessKind.Write);
        policy.EnsureAllowed(targetLibrary, FileAccessKind.Write);

        if (!Directory.Exists(sourceFolder))
            return new TitleMoveResult(sourceFolder, targetLibrary, 0, 0, ["Der Quellordner existiert nicht mehr."]);
        if (!Directory.Exists(targetLibrary))
            return new TitleMoveResult(sourceFolder, targetLibrary, 0, 0, ["Der Zielordner ist nicht erreichbar."]);

        var folderName = Path.GetFileName(PathText.Normalize(sourceFolder));
        var targetFolder = Path.Combine(targetLibrary, folderName);
        if (string.Equals(PathText.Normalize(sourceFolder), PathText.Normalize(targetFolder), PathText.Comparison))
            return new TitleMoveResult(sourceFolder, targetFolder, 0, 0, ["Quelle und Ziel sind identisch."]);
        if (Directory.Exists(targetFolder))
            return new TitleMoveResult(sourceFolder, targetFolder, 0, 0, [$"Auf dem Ziel liegt schon ein Ordner „{folderName}“."]);

        var files = Directory.EnumerateFiles(sourceFolder, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(FileTransfer.PartSuffix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => (Path: f, Size: new FileInfo(f).Length, Relative: Path.GetRelativePath(sourceFolder, f)))
            .ToList();

        var totalBytes = files.Sum(f => f.Size);
        var isSameVolume = diskSpace.IsSameVolume(sourceFolder, targetLibrary);
        if (!isSameVolume && diskSpace.GetFreeBytes(targetLibrary) is { } free)
        {
            var needed = totalBytes + extraBytes + DiskSpace.Reserve;
            if (free < needed)
            {
                return new TitleMoveResult(
                    sourceFolder, targetFolder, 0, 0,
                    [$"Auf {policy.ToDisplayPath(targetLibrary)} reicht der Platz nicht ({FileSizeText.Format(free)} frei, {FileSizeText.Format(needed)} benötigt)."]);
            }
        }

        var errors = new List<string>();
        var createdDirectories = new List<string>();
        var movedFiles = 0;
        long movedBytes = 0;
        var reportTotal = Math.Max(1, totalBytes);

        using var recording = history.Begin($"Umzug: {folderName}");
        try
        {
            fileOperations.CreateDirectoryTracked(targetFolder, createdDirectories, recording);
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                var targetFile = Path.Combine(targetFolder, file.Relative);
                var targetDir = Path.GetDirectoryName(targetFile)!;
                fileOperations.CreateDirectoryTracked(targetDir, createdDirectories, recording);

                var before = movedBytes;
                await transfer.TransferAsync(
                    file.Path, targetFile, TransferMode.Move, recording,
                    new ByteProgress(b => progress?.Report((int)((before + b) * 100 / reportTotal))), ct);

                movedFiles++;
                movedBytes += file.Size;
                progress?.Report((int)(movedBytes * 100 / reportTotal));
            }

            if (Directory.Exists(sourceFolder) && !Directory.EnumerateFileSystemEntries(sourceFolder, "*", SearchOption.AllDirectories).Any())
            {
                DeleteEmptyDirectories(sourceFolder, recording);
            }
        }
        catch (OperationCanceledException)
        {
            errors.Add("Der Umzug wurde abgebrochen. Bereits verschobene Dateien lassen sich über den Verlauf zurücknehmen.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Umzug von {Source} nach {Target} fehlgeschlagen", sourceFolder, targetFolder);
            errors.Add(ex.Message);
        }

        try
        {
            var scanTargets = new List<(MediaKind Kind, string Folder)> { (kind, targetFolder) };
            if (Directory.Exists(sourceFolder)) scanTargets.Add((kind, sourceFolder));
            await scanner.ScanTitlesAsync(scanTargets);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or MediaTools.ExternalToolException)
        {
            _logger.LogWarning(ex, "Das Verzeichnis ließ sich nach dem Umzug nicht aktualisieren");
        }

        return new TitleMoveResult(sourceFolder, targetFolder, movedFiles, movedBytes, errors);
    }

    private void DeleteEmptyDirectories(string root, OperationRecording recording)
    {
        foreach (var dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                     .OrderByDescending(d => d.Length))
        {
            fileOperations.DeleteDirectoryIfEmpty(dir, recording);
        }

        fileOperations.DeleteDirectoryIfEmpty(root, recording);
    }

    private sealed class ByteProgress(Action<long> report) : IProgress<long>
    {
        public void Report(long value) => report(value);
    }
}
