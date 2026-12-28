using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;

namespace MediaTaqqer.Library.Settings;

/// <summary>Prüft Eingangsordner, Bibliotheken und Vorlagen, bevor sie gespeichert werden.</summary>
public static class ImportSettingsValidator
{
    /// <summary>Das erste Problem, oder <c>null</c>.</summary>
    public static string? GetProblem(AppSettings settings)
    {
        if (settings.Inboxes.Any(i => string.IsNullOrWhiteSpace(i.Path))) return "Ein Eingangsordner ist noch leer.";
        if (settings.Categories.Any(c => c.Folders.Any(f => string.IsNullOrWhiteSpace(f.Path)))) return "Ein Zielordner ist noch leer.";

        var libraries = settings.GetCategories().GetFolders();
        foreach (var inbox in settings.Inboxes)
        {
            // Sonst würde Einsortiertes gleich wieder als neu gelten, oder Bibliothek und Eingang kämen sich beim Aufräumen in die Quere
            if (libraries.FirstOrDefault(l => Overlaps(l.Path, inbox.Path)) is { } library)
            {
                return $"Eingang „{Path.GetFileName(Path.TrimEndingDirectorySeparator(inbox.Path))}“ und Zielordner „{Path.GetFileName(Path.TrimEndingDirectorySeparator(library.Path))}“ dürfen nicht ineinander liegen.";
            }
        }

        if (HasDuplicates(settings.Inboxes.Select(i => i.Path))) return "Ein Eingangsordner ist doppelt eingetragen.";
        if (HasDuplicates(libraries.Select(l => $"{l.Category.Kind}{l.Path}"))) return "Ein Zielordner ist doppelt eingetragen.";
        return LibraryNaming.GetProblem(settings.LibraryNaming);
    }

    private static bool HasDuplicates(IEnumerable<string> values)
    {
        var list = values.Select(v => Path.TrimEndingDirectorySeparator(v)).ToList();
        return list.Distinct(StringComparer.OrdinalIgnoreCase).Count() < list.Count;
    }

    private static bool Overlaps(string first, string second) => PathText.IsEqualOrBelow(first, second) || PathText.IsEqualOrBelow(second, first);
}
