using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Library.Settings;

/// <summary>Prüfergebnis für eine Freigabe im Formular.</summary>
/// <param name="Message"><c>null</c>, wenn alles passt.</param>
/// <param name="IsBlocking">Verhindert das Speichern. Bereits gespeicherte Freigaben warnen nur.</param>
public sealed record FileRootCheck(string? Message, bool IsBlocking);

/// <summary>Prüft die Freigaben im Einstellungsformular und schlägt neue vor.</summary>
public static class FileRootValidator
{
    /// <summary>
    /// Ein gerade nicht erreichbares Netzlaufwerk soll das Speichern anderer Einstellungen nicht verhindern. Deshalb
    /// sind nur Probleme neuer oder geänderter Einträge ein Hindernis.
    /// </summary>
    public static List<FileRootCheck> Check(IReadOnlyList<FileRootSettings> roots, IReadOnlyList<FileRootSettings> savedRoots, string dataDirectory) =>
        roots.Select(root =>
        {
            var problem = FileRootGuard.GetProblem(root, roots.Where(other => !ReferenceEquals(other, root)), dataDirectory);
            var isUnchanged = savedRoots.Any(saved => saved.Name == root.Name && saved.Path == root.Path);
            return new FileRootCheck(problem, problem != null && !isUnchanged);
        }).ToList();

    /// <summary>Zuletzt benutzte Ordner, die als Freigabe taugen und noch in keiner liegen.</summary>
    public static List<FileRootSettings> Suggest(IEnumerable<string> recentFolders, IReadOnlyList<FileRootSettings> roots, string dataDirectory)
    {
        var suggestions = new List<FileRootSettings>();
        foreach (var folder in recentFolders)
        {
            var candidate = new FileRootSettings { Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)), Path = folder };
            if (FileRootGuard.GetProblem(candidate, roots.Concat(suggestions), dataDirectory) == null) suggestions.Add(candidate);
        }

        return suggestions;
    }
}
