using MediaTaqqer.Core.FileSystem;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace MediaTaqqer.Library.History;

public class UndoStep
{
    public Guid Id { get; } = Guid.NewGuid();
    public DateTime Timestamp { get; } = DateTime.Now;
    public string Description { get; init; } = string.Empty;
    public List<(string SourcePath, string TargetPath)> Items { get; init; } = [];

    /// <summary>
    /// Verzeichnisse, die die ursprüngliche Operation neu angelegt hat (z. B. 'Season 01', 'trash').
    /// Undo entfernt sie wieder, sofern sie leer sind - bereits vorher vorhandene Ordner bleiben unangetastet.
    /// </summary>
    public List<string> CreatedDirectories { get; init; } = [];

    /// <summary>
    /// Verzeichnisse, die Undo selbst neu anlegen musste (z. B. beim Packen gelöschte Quellordner).
    /// Redo entfernt sie wieder, sofern sie leer sind.
    /// </summary>
    public List<string> RecreatedDirectories { get; } = [];
}

public class UndoResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int RestoredCount { get; set; }
    public List<(string File, string Error)> Errors { get; set; } = [];

    /// <summary>Leere Verzeichnisse, die bei der Bereinigung entfernt wurden.</summary>
    public List<string> RemovedDirectories { get; set; } = [];
}

public class UndoService
{
    private readonly Stack<UndoStep> _undoStack = new();
    private readonly Stack<UndoStep> _redoStack = new();
    private readonly FileOperations _fileOperations;
    private readonly ILogger<UndoService> _logger;

    public UndoService(FileOperations fileOperations, ILogger<UndoService>? logger = null)
    {
        _fileOperations = fileOperations;
        _logger = logger ?? NullLogger<UndoService>.Instance;
    }

    public event Action? OnHistoryChanged;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public string? NextUndoDescription => _undoStack.Count > 0 ? _undoStack.Peek().Description : null;
    public string? NextRedoDescription => _redoStack.Count > 0 ? _redoStack.Peek().Description : null;

    public IReadOnlyList<UndoStep> UndoHistory => _undoStack.ToList();

    /// <summary>
    /// Zeichnet eine Operation auf. <paramref name="items"/> sind (ursprünglicher Pfad, neuer Pfad)-Paare.
    /// <paramref name="createdDirectories"/> sind die von der Operation neu angelegten Verzeichnisse;
    /// Undo entfernt sie, sofern sie danach leer sind.
    /// </summary>
    public void RecordOperation(
        string description,
        IEnumerable<(string SourcePath, string TargetPath)> items,
        IEnumerable<string>? createdDirectories = null)
    {
        var itemList = items.Where(i => !string.IsNullOrWhiteSpace(i.SourcePath) && !string.IsNullOrWhiteSpace(i.TargetPath)).ToList();
        if (itemList.Count == 0) return;

        var step = new UndoStep
        {
            Description = description,
            Items = itemList,
            CreatedDirectories = createdDirectories?
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? []
        };

        _undoStack.Push(step);
        _redoStack.Clear(); // Neuer Zweig löscht Redo
        OnHistoryChanged?.Invoke();
    }

    /// <summary>
    /// Macht die letzte Operation rückgängig.
    /// </summary>
    /// <param name="cleanupEmptyDirectories">
    /// True (Standard): Verzeichnisse, die die Operation selbst angelegt hat, werden entfernt, sobald sie leer sind.
    /// </param>
    public async Task<UndoResult> UndoAsync(CancellationToken ct = default, bool cleanupEmptyDirectories = true)
    {
        if (!CanUndo)
        {
            return new UndoResult { Success = false, Message = "Keine Aktionen zum Rückgängigmachen vorhanden." };
        }

        var step = _undoStack.Pop();
        var result = new UndoResult { Success = true };

        // In umgekehrter Reihenfolge zurückrollen
        var reversedItems = step.Items.AsEnumerable().Reverse().ToList();

        await Task.Run(() =>
        {
            foreach (var (originalSource, originalTarget) in reversedItems)
            {
                if (ct.IsCancellationRequested) break;

                try
                {
                    // Beim Undo ist das aktuelle File am originalTarget und muss zurück zu originalSource
                    if (File.Exists(originalTarget))
                    {
                        var targetDir = Path.GetDirectoryName(originalSource);
                        if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                        {
                            _fileOperations.CreateDirectoryTracked(targetDir, step.RecreatedDirectories);
                        }

                        _fileOperations.MoveFile(originalTarget, originalSource);
                        result.RestoredCount++;
                    }
                    else if (Directory.Exists(originalTarget))
                    {
                        _fileOperations.MoveDirectory(originalTarget, originalSource);
                        result.RestoredCount++;
                    }
                    else
                    {
                        result.Errors.Add((originalTarget, "Datei existiert nicht mehr am Zielort."));
                    }
                }
                catch (Exception ex)
                {
                    result.Errors.Add((originalTarget, ex.Message));
                }
            }

            if (cleanupEmptyDirectories)
            {
                result.RemovedDirectories.AddRange(RemoveEmptyDirectories(step.CreatedDirectories));
            }
        }, ct);

        if (result.Errors.Count > 0)
        {
            result.Success = false;
            result.Message = $"{result.RestoredCount} Datei(en) wiederhergestellt, aber {result.Errors.Count} Fehler aufgetreten.";
        }
        else
        {
            result.Message = $"{result.RestoredCount} Datei(en) erfolgreich wiederhergestellt.";
        }

        if (result.RemovedDirectories.Count > 0)
        {
            result.Message += $" {result.RemovedDirectories.Count} leere(r) Ordner entfernt.";
        }

        _redoStack.Push(step);
        OnHistoryChanged?.Invoke();

        return result;
    }

    /// <summary>
    /// Wiederholt die zuletzt rückgängig gemachte Operation.
    /// </summary>
    /// <param name="cleanupEmptyDirectories">
    /// True (Standard): Verzeichnisse, die das vorherige Undo neu anlegen musste, werden entfernt, sobald sie leer sind.
    /// </param>
    public async Task<UndoResult> RedoAsync(CancellationToken ct = default, bool cleanupEmptyDirectories = true)
    {
        if (!CanRedo)
        {
            return new UndoResult { Success = false, Message = "Keine Aktionen zum Wiederholen vorhanden." };
        }

        var step = _redoStack.Pop();
        var result = new UndoResult { Success = true };

        await Task.Run(() =>
        {
            var newlyCreated = new List<string>();

            foreach (var (originalSource, originalTarget) in step.Items)
            {
                if (ct.IsCancellationRequested) break;

                try
                {
                    // Beim Redo wird originalSource wieder zu originalTarget
                    if (File.Exists(originalSource))
                    {
                        var targetDir = Path.GetDirectoryName(originalTarget);
                        if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                        {
                            _fileOperations.CreateDirectoryTracked(targetDir, newlyCreated);
                        }

                        _fileOperations.MoveFile(originalSource, originalTarget);
                        result.RestoredCount++;
                    }
                    else if (Directory.Exists(originalSource))
                    {
                        _fileOperations.MoveDirectory(originalSource, originalTarget);
                        result.RestoredCount++;
                    }
                    else
                    {
                        result.Errors.Add((originalSource, "Quelldatei für Redo nicht gefunden."));
                    }
                }
                catch (Exception ex)
                {
                    result.Errors.Add((originalSource, ex.Message));
                }
            }

            // Vom Redo neu angelegte Ordner merken, damit ein erneutes Undo sie wieder aufräumen kann
            foreach (var directory in newlyCreated)
            {
                if (!step.CreatedDirectories.Contains(directory, StringComparer.OrdinalIgnoreCase))
                {
                    step.CreatedDirectories.Add(directory);
                }
            }

            if (cleanupEmptyDirectories)
            {
                result.RemovedDirectories.AddRange(RemoveEmptyDirectories(step.RecreatedDirectories));
                step.RecreatedDirectories.Clear();
            }
        }, ct);

        if (result.Errors.Count > 0)
        {
            result.Success = false;
            result.Message = $"{result.RestoredCount} Datei(en) erneut umbenannt, aber {result.Errors.Count} Fehler aufgetreten.";
        }
        else
        {
            result.Message = $"{result.RestoredCount} Datei(en) erfolgreich wiederholt.";
        }

        if (result.RemovedDirectories.Count > 0)
        {
            result.Message += $" {result.RemovedDirectories.Count} leere(r) Ordner entfernt.";
        }

        _undoStack.Push(step);
        OnHistoryChanged?.Invoke();

        return result;
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        OnHistoryChanged?.Invoke();
    }

    /// <summary>
    /// Entfernt die übergebenen Verzeichnisse, wenn sie existieren UND leer sind (nie rekursiv, nie Laufwerks-Wurzeln).
    /// Verschachtelte Ordner werden von innen nach außen abgearbeitet.
    /// </summary>
    private List<string> RemoveEmptyDirectories(IEnumerable<string> directories)
    {
        var removed = new List<string>();

        foreach (var directory in directories
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(d => d.Length))
        {
            try
            {
                if (!Directory.Exists(directory)) continue;
                if (string.Equals(Path.GetPathRoot(directory), directory, StringComparison.OrdinalIgnoreCase)) continue;

                if (_fileOperations.DeleteDirectoryIfEmpty(directory))
                {
                    removed.Add(directory);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Aufräumen ist optional: ein nicht löschbarer Ordner (gesperrt, keine Rechte) wird nur protokolliert.
                _logger.LogInformation(ex, "Leerer Ordner {Folder} konnte nicht entfernt werden", directory);
            }
        }

        return removed;
    }
}
