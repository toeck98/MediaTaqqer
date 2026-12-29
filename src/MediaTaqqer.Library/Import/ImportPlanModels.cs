using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Library.Import;

/// <summary>Was mit einer Datei geschieht, wenn Film oder Folge schon vorhanden ist.</summary>
public enum ExistingFileChoice
{
    /// <summary>Noch nicht entschieden, die Datei bleibt so lange liegen.</summary>
    Ask,
    Skip,

    /// <summary>Als weitere Fassung danebenlegen. Nur bei Filmen, Jellyfin fasst Folgen nicht zusammen.</summary>
    AddVersion,

    /// <summary>Die vorhandene Datei kommt in den Papierkorb.</summary>
    Replace
}

/// <summary>Eine Datei und was von Hand dazu entschieden wurde.</summary>
/// <param name="FolderPath">Titelordner, falls mehrere passen.</param>
/// <param name="LibraryPath">Zielordner für einen neuen Titel, sonst der erste erreichbare der Kategorie.</param>
/// <param name="CategoryId">Kategorie, in die der Titel soll, auch wenn er schon in einer anderen liegt.</param>
public sealed record ImportSelection(
    ImportItem Item, ExistingFileChoice Choice = ExistingFileChoice.Ask, string? FolderPath = null, string? LibraryPath = null, string? CategoryId = null)
{
    /// <summary>Jemand hat eingegriffen. Dann entscheidet nichts Automatisches mehr über die Datei.</summary>
    public bool IsDecided => Item.Candidate.IsManual || Choice != ExistingFileChoice.Ask || FolderPath != null || LibraryPath != null || CategoryId != null;
}

/// <summary>Eine Datei der Bibliothek, die denselben Film oder dieselbe Folge enthält.</summary>
public sealed record ExistingFile(string Path, long SizeBytes, MediaDetails? Details, IReadOnlyList<int> Episodes);

public sealed record CompanionTransfer(string Source, string Target);

/// <summary>Was mit einer Datei geschehen wird. Wird genau so ausgeführt, wie es angezeigt wurde.</summary>
public sealed record ImportPlanItem
{
    public required ImportSelection Selection { get; init; }
    public required IReadOnlyList<ImportIssue> Issues { get; init; }

    /// <summary><c>null</c>, solange Titel, Folge oder Bibliothek fehlen.</summary>
    public string? TargetPath { get; init; }

    /// <summary>Ordner des Films oder der Serie.</summary>
    public string? TitleFolder { get; init; }
    public bool IsNewTitleFolder { get; init; }

    /// <summary>Zielordner aus den Einstellungen, in dem der Titel liegt oder entsteht.</summary>
    public string? TargetLibrary { get; init; }

    /// <summary>Kategorie, zu der <see cref="TargetLibrary"/> gehört.</summary>
    public string? CategoryId { get; init; }

    /// <summary>Warum ein neuer Titel in diese Kategorie kommt, falls das nicht offensichtlich ist.</summary>
    public string? CategoryReason { get; init; }

    /// <summary>Dort lag beim Einlesen noch nichts. War es anders und ist er beim Ausführen leer, fehlt das Laufwerk.</summary>
    public bool IsTargetLibraryEmpty { get; init; }

    /// <summary>Warum der Titel in diesen Zielordner kommt, <c>null</c>, wenn es nichts zu wählen gab.</summary>
    public string? PlacementReason { get; init; }

    /// <summary>So viele Bytes werden übertragen, Video und Untertitel zusammen.</summary>
    public long RequiredBytes { get; init; }

    /// <summary>Die übrigen Zielordner der Kategorie. Ein neuer Titelordner darf dort nicht schon entstanden sein.</summary>
    public IReadOnlyList<string> SiblingLibraries { get; init; } = [];

    /// <summary>Der Titel mit allen Namen, unter denen sein Ordner gefunden wird.</summary>
    public TitleInfo? SearchTitle { get; init; }
    public IReadOnlyList<string> FolderAlternatives { get; init; } = [];
    public IReadOnlyList<CompanionTransfer> Companions { get; init; } = [];
    public IReadOnlyList<ExistingFile> Existing { get; init; } = [];

    /// <summary>Liegt schon genau so in der Bibliothek, z. B. nach dem Kopieren oder Verlinken.</summary>
    public bool IsAlreadyImported { get; init; }

    /// <summary>Dieselbe Folge oder derselbe Film liegt mehrfach im Eingang.</summary>
    public bool IsDuplicate { get; init; }

    /// <summary>Film oder Folge ist schon da, und es ist offen, was geschehen soll.</summary>
    public bool NeedsChoice { get; init; }
    public bool CanAddVersion { get; init; }
    public bool CanReplace { get; init; }

    public ImportItem Item => Selection.Item;
    public ImportLevel Level => Issues.Count == 0 ? ImportLevel.Sure : Issues.Max(i => i.Level);

    /// <summary>Kann ausgeführt werden, sobald jemand die Hinweise bestätigt.</summary>
    public bool CanExecute => TargetPath != null && Level <= ImportLevel.Check && !NeedsChoice && !IsAlreadyImported && Selection.Choice != ExistingFileChoice.Skip;

    /// <summary>Darf ohne Bestätigung vorausgewählt sein.</summary>
    public bool IsPreselected => CanExecute && Level == ImportLevel.Sure;
}
