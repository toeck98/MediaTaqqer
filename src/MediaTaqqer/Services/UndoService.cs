namespace MediaTaqqer.Services;

public class UndoStep
{
    public Guid Id { get; } = Guid.NewGuid();
    public DateTime Timestamp { get; } = DateTime.Now;
    public string Description { get; init; } = string.Empty;
    public List<(string SourcePath, string TargetPath)> Items { get; init; } = [];
}

public class UndoResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int RestoredCount { get; set; }
    public List<(string File, string Error)> Errors { get; set; } = [];
}

public class UndoService
{
    private readonly Stack<UndoStep> _undoStack = new();
    private readonly Stack<UndoStep> _redoStack = new();

    public event Action? OnHistoryChanged;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public string? NextUndoDescription => _undoStack.Count > 0 ? _undoStack.Peek().Description : null;
    public string? NextRedoDescription => _redoStack.Count > 0 ? _redoStack.Peek().Description : null;

    public IReadOnlyList<UndoStep> UndoHistory => _undoStack.ToList();

    public void RecordOperation(string description, IEnumerable<(string SourcePath, string TargetPath)> items)
    {
        var itemList = items.Where(i => !string.IsNullOrWhiteSpace(i.SourcePath) && !string.IsNullOrWhiteSpace(i.TargetPath)).ToList();
        if (itemList.Count == 0) return;

        var step = new UndoStep
        {
            Description = description,
            Items = itemList
        };

        _undoStack.Push(step);
        _redoStack.Clear(); // Neuer Zweig löscht Redo
        OnHistoryChanged?.Invoke();
    }

    public async Task<UndoResult> UndoAsync(CancellationToken ct = default)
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
                            Directory.CreateDirectory(targetDir);
                        }

                        FileMoveHelper.MoveFile(originalTarget, originalSource);
                        result.RestoredCount++;
                    }
                    else if (Directory.Exists(originalTarget))
                    {
                        Directory.Move(originalTarget, originalSource);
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

        _redoStack.Push(step);
        OnHistoryChanged?.Invoke();

        return result;
    }

    public async Task<UndoResult> RedoAsync(CancellationToken ct = default)
    {
        if (!CanRedo)
        {
            return new UndoResult { Success = false, Message = "Keine Aktionen zum Wiederholen vorhanden." };
        }

        var step = _redoStack.Pop();
        var result = new UndoResult { Success = true };

        await Task.Run(() =>
        {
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
                            Directory.CreateDirectory(targetDir);
                        }

                        FileMoveHelper.MoveFile(originalSource, originalTarget);
                        result.RestoredCount++;
                    }
                    else if (Directory.Exists(originalSource))
                    {
                        Directory.Move(originalSource, originalTarget);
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
}

