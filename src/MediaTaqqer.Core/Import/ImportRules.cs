using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Import;

/// <summary>Eine einzelne Prüfung. Alle laufen immer durch, damit alle Gründe auf einmal sichtbar sind.</summary>
public interface IImportRule
{
    IEnumerable<ImportIssue> Check(ImportCandidate candidate);
}

public static class ImportRules
{
    /// <summary>Regeln, die nur die Datei und ihre Zuordnung betrachten. Was das Ziel betrifft, prüft der Zielplan.</summary>
    public static IReadOnlyList<IImportRule> Default(TimeProvider? timeProvider = null) =>
    [
        new UnmatchedRule(), new NameConflictRule(), new SplitFileRule(), new RuntimeRule(), new EpisodeTitleRule(), new AudioRule(),
        new UnfinishedFileRule(timeProvider ?? TimeProvider.System)
    ];

    /// <summary>Wendet alle Regeln an. Eine Regel, die selbst scheitert, macht die Datei nie „sicher“.</summary>
    public static List<ImportIssue> CheckAll(this IEnumerable<IImportRule> rules, ImportCandidate candidate)
    {
        var issues = new List<ImportIssue>();
        foreach (var rule in rules)
        {
            try
            {
                issues.AddRange(rule.Check(candidate));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or OverflowException)
            {
                issues.Add(new ImportIssue(ImportLevel.Check, $"Eine Prüfung ist fehlgeschlagen: {ex.Message}"));
            }
        }

        return issues;
    }
}

/// <summary>Titel oder Folge unbekannt, oder die Datei steht für eine ganze Staffel.</summary>
public sealed class UnmatchedRule : IImportRule
{
    public IEnumerable<ImportIssue> Check(ImportCandidate candidate)
    {
        // Warum kein Titel gefunden wurde, weiß nur die Suche. Sie nennt den Grund selbst
        if (candidate.Title is not { Kind: MediaKind.Show } || candidate.Episodes.Count > 0) yield break;

        if (candidate.Name.IsSeasonPack) yield return new ImportIssue(ImportLevel.Open, "Die Datei steht für eine ganze Staffel, nicht für eine Folge.");
        else if (candidate.Name.AirDate is { } date) yield return new ImportIssue(ImportLevel.Open, $"Nur das Sendedatum {date:dd.MM.yyyy} ist bekannt, die Folge bitte wählen.");
        else if (candidate.Name.Episodes.Count == 0 && candidate.Name.AbsoluteEpisodes.Count == 0) yield return new ImportIssue(ImportLevel.Open, "Keine Folgennummer erkannt.");
    }
}

/// <summary>Datei- und Ordnername widersprechen sich.</summary>
public sealed class NameConflictRule : IImportRule
{
    public IEnumerable<ImportIssue> Check(ImportCandidate candidate) =>
        candidate.IsManual ? [] : candidate.NameConflicts.Select(conflict => new ImportIssue(ImportLevel.Check, conflict));
}

/// <summary>Eine Folge oder ein Film verteilt sich auf mehrere Dateien. Jellyfin braucht dafür besondere Namen.</summary>
public sealed class SplitFileRule : IImportRule
{
    public IEnumerable<ImportIssue> Check(ImportCandidate candidate)
    {
        if (candidate.Name.EpisodePart is { } part) yield return new ImportIssue(ImportLevel.Check, $"Die Datei enthält nur Teil {part} der Folge.");
        if (candidate.Name.DiscNumber is { } disc) yield return new ImportIssue(ImportLevel.Check, $"Die Datei ist Teil {disc} eines aufgeteilten Films.");
    }
}

/// <summary>Vergleicht die Laufzeit mit der erwarteten: Beispielvideos, falsch benannte Doppelfolgen, falscher Film.</summary>
public sealed class RuntimeRule : IImportRule
{
    private const double SampleRatio = 0.3;
    private const double DoubleRatio = 1.7;
    private const double MovieTolerance = 0.2;

    public IEnumerable<ImportIssue> Check(ImportCandidate candidate)
    {
        if (candidate.Details?.Duration is not { } actual || candidate.ExpectedRuntime is not { } expected || expected <= TimeSpan.Zero) yield break;

        var ratio = actual / expected;
        var times = $"{Format(actual)} statt {Format(expected)}";
        if (ratio < SampleRatio) yield return new ImportIssue(ImportLevel.Check, $"Vermutlich nur ein Beispielvideo: {times}.");
        else if (candidate.Title?.Kind == MediaKind.Show && candidate.Episodes.Count == 1 && ratio > DoubleRatio)
        {
            yield return new ImportIssue(ImportLevel.Check, $"Könnte eine Doppelfolge sein: {times}.");
        }
        else if (candidate.Title?.Kind == MediaKind.Movie && candidate.Name.Edition == null && Math.Abs(ratio - 1) > MovieTolerance)
        {
            yield return new ImportIssue(ImportLevel.Check, $"Die Laufzeit passt nicht zum Film: {times}.");
        }
        else if (candidate.Episodes.Count > 1 && ratio < 0.7)
        {
            yield return new ImportIssue(ImportLevel.Check, $"Für {candidate.Episodes.Count} Folgen ist die Datei zu kurz: {times}.");
        }
    }

    private static string Format(TimeSpan time) => time.TotalMinutes < 1 ? $"{time.Seconds} s" : $"{Math.Round(time.TotalMinutes)} min";
}

/// <summary>TMDb kennt den Folgentitel noch nicht. Später müsste die Datei noch einmal umbenannt werden.</summary>
public sealed class EpisodeTitleRule : IImportRule
{
    public IEnumerable<ImportIssue> Check(ImportCandidate candidate)
    {
        if (candidate.Episodes.FirstOrDefault(e => !e.HasTitle) is { } episode)
        {
            yield return new ImportIssue(ImportLevel.Check, $"Folge {episode.Number} hat bei TMDb noch keinen Titel.");
        }
    }
}

public sealed class AudioRule : IImportRule
{
    public IEnumerable<ImportIssue> Check(ImportCandidate candidate)
    {
        if (candidate.Details == null) yield return new ImportIssue(ImportLevel.Check, "Die Datei ließ sich nicht prüfen, sie könnte beschädigt sein.");
        else if (candidate.Details.AudioTrackCount == 0) yield return new ImportIssue(ImportLevel.Blocked, "Die Datei hat keine Tonspur.");
    }
}

/// <summary>Die Datei wird noch geschrieben, kopiert oder entpackt.</summary>
public sealed class UnfinishedFileRule(TimeProvider timeProvider) : IImportRule
{
    private static readonly TimeSpan QuietTime = TimeSpan.FromMinutes(1);
    private static readonly string[] UnfinishedSuffixes = [".part", ".partial", ".crdownload", ".!qb", ".!ut", ".bc!", ".aria2", ".download", ".filepart", ".tmp", ".temp"];

    /// <summary>Der Rest eines laufenden Downloads.</summary>
    public static bool IsUnfinished(string path) => UnfinishedSuffixes.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static readonly string[] UnpackPrefixes = ["_unpack_", "_failed_"];

    public IEnumerable<ImportIssue> Check(ImportCandidate candidate)
    {
        var file = candidate.File;
        var isUnpacking = UnpackPrefixes.Any(p => Path.GetFileName(file.DirectoryPath).StartsWith(p, StringComparison.OrdinalIgnoreCase));
        if (isUnpacking || UnfinishedSuffixes.Any(suffix => File.Exists(file.FullPath + suffix)))
        {
            yield return new ImportIssue(ImportLevel.Blocked, "Die Datei wird noch heruntergeladen oder entpackt.");
            yield break;
        }

        if (candidate.IsComplete) yield break;

        // Verschobene Dateien behalten ihre Zeit, nur frisch geschriebene fallen hier auf. Zeiten in der Zukunft zählen nicht
        var age = timeProvider.GetUtcNow() - (file.LastWriteTime?.ToUniversalTime() ?? DateTime.MinValue);
        if (age >= TimeSpan.Zero && age < QuietTime)
        {
            yield return new ImportIssue(ImportLevel.Blocked, "Die Datei wurde gerade erst geändert. Bitte gleich noch einmal prüfen.");
        }
    }
}
