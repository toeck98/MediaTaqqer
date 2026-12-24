using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Core.Quality;
using MediaTaqqer.Core.Results;
using MediaTaqqer.Library.History;

namespace MediaTaqqer.Library.Catalog;

/// <summary>Welche von mehreren Dateien bleiben sollte.</summary>
/// <param name="Keep"><c>null</c>, wenn es keine begründete Empfehlung gibt.</param>
/// <param name="Discard">Was dafür in den Papierkorb könnte.</param>
public sealed record DuplicateAdvice(Duplicate Duplicate, CatalogFile? Keep, IReadOnlyList<CatalogFile> Discard, string Reason);

/// <summary>Empfiehlt bei Dubletten die bessere Datei. Entfernt wird nur, was jemand bestätigt hat, und nur in den Papierkorb.</summary>
public sealed class DuplicateAdvisor(LibraryScanner scanner, RecycleBin recycleBin, OperationHistory history)
{
    /// <param name="language">Sprache, die der Ton haben soll.</param>
    public static DuplicateAdvice GetAdvice(Duplicate duplicate, string language)
    {
        var files = duplicate.Files;
        if (files.Any(f => f.Details == null)) return new DuplicateAdvice(duplicate, null, [], "Eine der Dateien ist nicht lesbar.");

        var editions = files.Select(f => ReleaseNameParser.Parse(f.FileName).Edition ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (editions > 1) return new DuplicateAdvice(duplicate, null, [], "Verschiedene Fassungen, zum Beispiel Kinofassung und Langfassung.");

        // Weichen die Laufzeiten stark ab, ist es vielleicht gar nicht derselbe Inhalt
        var minutes = files.Select(f => f.Details!.Duration?.TotalMinutes ?? 0).ToList();
        if (minutes.Min() < minutes.Max() * 0.9 && files.All(f => f.Episodes.Count <= 1)) return new DuplicateAdvice(duplicate, null, [], "Die Laufzeiten weichen stark ab, bitte ansehen.");

        var best = files.Aggregate((a, b) => Compare(a, b, language) is { Sign: < 0 } ? b : a);
        var others = files.Where(f => f != best).ToList();

        // Eine Doppelfolge enthält mehr als die Dublette und darf nicht nebenbei verschwinden
        if (others.Any(o => o.Episodes.Except(best.Episodes).Any())) return new DuplicateAdvice(duplicate, null, [], "Eine der Dateien enthält noch weitere Folgen.");

        var reasons = others.Select(o => Compare(best, o, language)?.Reason).ToList();
        return reasons.Any(r => r == null)
            ? new DuplicateAdvice(duplicate, null, [], "Die Dateien sind gleichwertig.")
            : new DuplicateAdvice(duplicate, best, others, string.Join(", ", reasons.Distinct()));
    }

    private static QualityDifference? Compare(CatalogFile a, CatalogFile b, string language) => QualityRanking.Compare(a.Details!, a.SizeBytes, b.Details!, b.SizeBytes, language);

    /// <summary>Legt Dateien samt Untertiteln in den Papierkorb.</summary>
    public async Task<BatchResult> DiscardAsync(CatalogEntry entry, IReadOnlyCollection<CatalogFile> files, CancellationToken ct = default)
    {
        var result = new BatchResult();
        using (var recording = history.Begin($"Dubletten aufräumen: {entry.Title.DisplayName}"))
        {
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    await Task.Run(() => Discard(file, entry, recording), CancellationToken.None);
                    result.SuccessCount++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    result.Errors.Add((file.Path, ex.Message));
                }
            }
        }

        await scanner.ScanTitlesAsync([(entry.Title.Kind, entry.Title.Path)], CancellationToken.None);
        return result;
    }

    private void Discard(CatalogFile file, CatalogEntry entry, IChangeJournal journal)
    {
        var now = new FileInfo(file.Path);
        if (!now.Exists || now.Length != file.SizeBytes) throw new IOException("Die Datei hat sich seit dem Einlesen geändert. Bitte neu einlesen.");

        var folder = Path.GetDirectoryName(file.Path)!;
        var baseName = Path.GetFileNameWithoutExtension(file.Path);

        // „Film.srt“ passt auch zu „Film - 1080p.mkv“. Was zu einer anderen Datei gehört, bleibt
        var otherNames = entry.Files.Where(f => f.Path != file.Path).Select(f => Path.GetFileNameWithoutExtension(f.Path)).ToList();
        var companions = Directory.EnumerateFiles(folder)
            .Where(f => SidecarMatcher.HasSidecarExtension(f) && SidecarMatcher.BelongsTo(baseName, Path.GetFileName(f)))
            .Where(f => !otherNames.Any(o => SidecarMatcher.BelongsTo(o, Path.GetFileName(f))))
            .ToList();
        recycleBin.Discard(file.Path, journal);
        foreach (var companion in companions) recycleBin.Discard(companion, journal);
    }
}
