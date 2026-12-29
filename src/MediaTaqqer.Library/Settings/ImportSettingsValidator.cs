using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;

namespace MediaTaqqer.Library.Settings;

/// <summary>Prüft Eingangsordner, Bibliotheken und Vorlagen, bevor sie gespeichert werden.</summary>
public static class ImportSettingsValidator
{
    /// <summary>Zwei Zielordner, die sich überschneiden. Der Schlüssel erkennt dasselbe Paar in den gespeicherten Einstellungen wieder.</summary>
    private sealed record FolderConflict((string, string) Key, string Message);

    /// <summary>Das erste Problem, das ein Speichern verhindert, oder <c>null</c>.</summary>
    /// <param name="saved">
    /// Zuletzt gespeicherter Stand. Was sich dort schon überschneidet, ist kein Hindernis, sonst ließe sich nach einem Update
    /// keine Einstellung mehr speichern, bis der Bestand umgeräumt ist. <c>null</c> heißt: alles ist neu.
    /// </param>
    public static string? GetProblem(AppSettings settings, AppSettings? saved = null)
    {
        if (settings.Inboxes.Any(i => string.IsNullOrWhiteSpace(i.Path))) return "Ein Eingangsordner ist noch leer.";
        if (HasDuplicates(settings.Inboxes.Select(i => i.Path))) return "Ein Eingangsordner ist doppelt eingetragen.";
        if (settings.Inboxes.Find(i => i.CategoryId != null && settings.Categories.TrueForAll(c => c.Id != i.CategoryId)) is { } orphan)
        {
            return $"Der Eingang „{GetName(orphan.Path)}“ verweist auf eine gelöschte Kategorie. Wähle „Automatisch“ oder eine andere.";
        }

        return GetCategoryProblem(settings, saved) ?? settings.Placement.GetProblem() ?? LibraryNaming.GetProblem(settings.LibraryNaming);
    }

    /// <summary>Wie <see cref="GetProblem"/>, aber nur für die Kategorien und ihre Ordner. Noch leere Eingangsordner stören hier nicht.</summary>
    /// <param name="saved">Siehe <see cref="GetProblem"/>.</param>
    public static string? GetCategoryProblem(AppSettings settings, AppSettings? saved = null)
    {
        if (settings.Categories.Any(c => string.IsNullOrWhiteSpace(c.Name))) return "Eine Kategorie hat noch keinen Namen.";
        var sameName = settings.Categories.GroupBy(c => c.Name.Trim(), StringComparer.CurrentCultureIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (sameName != null) return $"Eine Kategorie namens „{sameName.Key}“ gibt es schon.";
        if (settings.Categories.Any(c => c.Folders.Any(f => string.IsNullOrWhiteSpace(f.Path)))) return "Ein Zielordner ist noch leer.";

        foreach (var category in settings.Categories)
        {
            if (category.Naming is { } naming && LibraryNaming.GetProblem(naming, category.Kind) is { } problem) return $"„{category.Name}“: {problem}";
        }

        var libraries = settings.GetCategories().GetFolders();
        foreach (var inbox in settings.Inboxes.Where(i => !string.IsNullOrWhiteSpace(i.Path)))
        {
            // Sonst würde Einsortiertes gleich wieder als neu gelten, oder Bibliothek und Eingang kämen sich beim Aufräumen in die Quere
            if (libraries.FirstOrDefault(l => Overlaps(l.Path, inbox.Path)) is { } library)
            {
                return $"Eingang „{GetName(inbox.Path)}“ und Zielordner „{GetName(library.Path)}“ dürfen nicht ineinander liegen.";
            }
        }

        return FindConflicts(settings, saved, isKnown: false).FirstOrDefault();
    }

    /// <summary>Überschneidungen, die schon gespeichert sind. Sie verhindern das Speichern nicht.</summary>
    public static List<string> GetWarnings(AppSettings settings, AppSettings saved) => FindConflicts(settings, saved, isKnown: true).Distinct().ToList();

    private static IEnumerable<string> FindConflicts(AppSettings settings, AppSettings? saved, bool isKnown)
    {
        var known = saved == null ? [] : FindConflicts(saved).Select(c => c.Key).ToHashSet();
        return FindConflicts(settings).Where(c => known.Contains(c.Key) == isKnown).Select(c => c.Message);
    }

    /// <summary>
    /// Zielordner dürfen sich auch bei verschiedener Art nicht überschneiden: Welche Kategorie gilt, sagt allein der Ordner, und
    /// das Verzeichnis kennt jeden Pfad nur einmal.
    /// </summary>
    private static IEnumerable<FolderConflict> FindConflicts(AppSettings settings)
    {
        var folders = settings.GetCategories().GetFolders();
        for (var i = 0; i < folders.Count; i++)
        {
            for (var j = i + 1; j < folders.Count; j++)
            {
                var (first, second) = (folders[i], folders[j]);
                string message;
                if (first.Root.Equals(second.Root, StringComparison.OrdinalIgnoreCase)) message = $"Der Zielordner „{GetName(first.Path)}“ ist doppelt eingetragen.";
                else if (PathText.IsEqualOrBelow(second.Root, first.Root)) message = DescribeNested(second, first);
                else if (PathText.IsEqualOrBelow(first.Root, second.Root)) message = DescribeNested(first, second);
                else continue;

                var (a, b) = (GetKey(first), GetKey(second));
                yield return new FolderConflict(string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a), message);
            }
        }
    }

    private static string DescribeNested(LibraryFolder inner, LibraryFolder outer) =>
        $"Der Zielordner „{GetName(inner.Path)}“ liegt im Zielordner „{GetName(outer.Path)}“. Sie dürfen nicht ineinander liegen.";

    private static string GetKey(LibraryFolder folder) => $"{folder.Category.Kind}|{folder.Root}";

    private static string GetName(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path;

    private static bool HasDuplicates(IEnumerable<string> values)
    {
        var list = values.Select(v => Path.TrimEndingDirectorySeparator(v)).ToList();
        return list.Distinct(StringComparer.OrdinalIgnoreCase).Count() < list.Count;
    }

    private static bool Overlaps(string first, string second) => PathText.IsEqualOrBelow(first, second) || PathText.IsEqualOrBelow(second, first);
}
