namespace MediaTaqqer.Core.FileSystem;

public enum TransferMode
{
    Move,

    /// <summary>Die Quelle bleibt liegen, z. B. weil sie noch verteilt wird.</summary>
    Copy,

    /// <summary>Beide Namen zeigen auf dieselben Daten. Braucht keinen Platz, geht aber nur innerhalb eines Laufwerks.</summary>
    Hardlink
}

/// <summary>
/// Bringt Dateien in die Bibliothek. Über Laufwerksgrenzen wird unter einem Zwischennamen kopiert, geprüft und erst dann
/// umbenannt: Unter dem Zielnamen liegt nie eine halbe Datei, und die Quelle verschwindet erst danach.
/// </summary>
public sealed class FileTransfer(IFileAccessPolicy policy, FileOperations fileOperations, DiskSpace diskSpace)
{
    /// <summary>Endung während des Kopierens. Jellyfin beachtet sie nicht.</summary>
    public const string PartSuffix = ".mediataqqer-teil";

    private const int BufferSize = 1024 * 1024;

    /// <summary>Überträgt eine Datei. Ein vorhandenes Ziel wird nie überschrieben, der Zielordner muss da sein.</summary>
    /// <param name="progress">Bisher übertragene Bytes dieser Datei.</param>
    /// <returns>Nummer der Änderung im Journal, 0 ohne Journal.</returns>
    /// <exception cref="IOException">Übertragung gescheitert, Quelle und Ziel sind unverändert.</exception>
    /// <exception cref="OperationCanceledException">Mitten im Kopieren abgebrochen, Quelle und Ziel sind unverändert.</exception>
    public async Task<long> TransferAsync(
        string source, string target, TransferMode mode, IChangeJournal? journal = null, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        policy.EnsureAllowed(source, mode == TransferMode.Move ? FileAccessKind.Write : FileAccessKind.Read);
        policy.EnsureAllowed(target, FileAccessKind.Write);
        ct.ThrowIfCancellationRequested();
        var isCaseChange = mode == TransferMode.Move && FileOperations.IsCaseOnlyChange(source, target);
        if (Path.Exists(target) && !isCaseChange) throw new IOException($"Am Ziel liegt schon „{Path.GetFileName(target)}“.");

        if (mode == TransferMode.Move && diskSpace.IsSameVolume(source, target)) return fileOperations.MoveFile(source, target, journal);

        var change = new FileChange(mode == TransferMode.Move ? ChangeKind.MoveFile : ChangeKind.CopyFile, source, target);
        var changeId = journal?.Begin(change) ?? 0;
        try
        {
            if (mode == TransferMode.Hardlink) File.CreateHardLink(target, source);
            else await CopyAsync(source, target, progress, ct);
        }
        catch
        {
            journal?.Discard(changeId);
            throw;
        }

        if (mode == TransferMode.Move) DeleteSource(source, target, changeId, journal);
        journal?.Complete(changeId);
        return changeId;
    }

    /// <summary>Nimmt eine eben erst erfolgte Übertragung zurück, ohne Eintrag im Journal.</summary>
    public async Task RevertAsync(string source, string target, TransferMode mode)
    {
        // Die Quelle ist unversehrt, die Kopie stammt von uns
        if (mode != TransferMode.Move && File.Exists(source)) File.Delete(target);
        else await TransferAsync(target, source, TransferMode.Move);
    }

    /// <summary>Ein noch freier Zwischenname neben <paramref name="path"/>.</summary>
    /// <remarks>
    /// Unter einem belegten kann nach einem Absturz die einzige Kopie einer Datei liegen: Beim Ersetzen heißt auch die fertige
    /// neue Datei so, bis die alte im Papierkorb ist.
    /// </remarks>
    public static string GetFreePartPath(string path)
    {
        var part = path + PartSuffix;
        for (var i = 2; Path.Exists(part); i++) part = $"{path}{PartSuffix}{i}";
        return part;
    }

    /// <summary>
    /// Entfernt, was eine abgebrochene Kopie von <paramref name="source"/> nach <paramref name="target"/> hinterlassen hat, aber
    /// nur, solange die Quelle noch da ist. Ob der Rest wirklich zu dieser Kopie gehört, muss der Aufrufer wissen.
    /// </summary>
    /// <returns><c>false</c>, wenn es nichts zu entfernen gab.</returns>
    /// <exception cref="IOException">Es wird gerade noch daran geschrieben.</exception>
    public bool RemovePartialCopy(string source, string target)
    {
        var part = target + PartSuffix;
        if (string.Equals(source, part, PathText.Comparison) || !File.Exists(part) || !File.Exists(source)) return false;

        policy.EnsureAllowed(part, FileAccessKind.Write);
        using var exclusive = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.None, 1, FileOptions.DeleteOnClose);
        return true;
    }

    private static async Task CopyAsync(string source, string target, IProgress<long>? progress, CancellationToken ct)
    {
        var partPath = GetFreePartPath(target);
        long copied = 0;
        await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            // Ab hier gehört der Zwischenname uns und wird bei einem Fehler wieder entfernt
            var output = new FileStream(partPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);
            try
            {
                await using (output)
                {
                    var buffer = new byte[BufferSize];
                    int read;
                    while ((read = await input.ReadAsync(buffer, ct)) > 0)
                    {
                        await output.WriteAsync(buffer.AsMemory(0, read), ct);
                        copied += read;
                        progress?.Report(copied);
                    }

                    // Erst wenn alles auf der Platte steht, darf die Quelle verschwinden
                    await Task.Run(() => output.Flush(flushToDisk: true), CancellationToken.None);
                }

                var expected = GetContent(new FileInfo(source)).Length;
                if (copied != expected || new FileInfo(partPath).Length != expected)
                {
                    throw new IOException($"Die Kopie von „{Path.GetFileName(source)}“ ist unvollständig.");
                }

                KeepAttributes(new FileInfo(source), partPath);
                File.Move(partPath, target);
            }
            catch
            {
                File.Delete(partPath);
                throw;
            }
        }
    }

    /// <summary>
    /// Übernimmt Änderungszeit und Unix-Rechte. Die Datei ist inhaltlich dieselbe: Medienserver sollen sie weiter lesen dürfen
    /// und nicht für neu halten. Besitzer und Gruppe bestimmt das Ziel.
    /// </summary>
    public static void KeepAttributes(FileInfo source, string copy)
    {
        var content = source;
        TryKeep(() => content = GetContent(source));
        TryKeep(() =>
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(copy, content.UnixFileMode);
        });
        TryKeep(() => File.SetLastWriteTimeUtc(copy, content.LastWriteTimeUtc));

        static void TryKeep(Action keep)
        {
            try
            {
                keep();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Manche Netzlaufwerke erlauben das nicht, der Inhalt ist trotzdem vollständig
            }
        }
    }

    /// <summary>Bei einer Verknüpfung zählt die Datei dahinter: Sie selbst hat immer alle Rechte und die Länge ihres Ziels als Text.</summary>
    private static FileInfo GetContent(FileInfo file) => file.ResolveLinkTarget(returnFinalTarget: true) as FileInfo ?? file;

    private static void DeleteSource(string source, string target, long changeId, IChangeJournal? journal)
    {
        try
        {
            File.Delete(source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sonst läge die Datei doppelt da, ohne dass der Verlauf davon weiß
            File.Delete(target);
            journal?.Discard(changeId);
            throw new IOException($"„{Path.GetFileName(source)}“ lässt sich an der Quelle nicht entfernen: {ex.Message}", ex);
        }
    }
}
