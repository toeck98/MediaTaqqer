namespace MediaTaqqer.Core.Import;

/// <param name="Issue">Grund zur Nachfrage, wenn auch eine andere Kategorie gemeint sein könnte.</param>
public sealed record CategoryChoice(LibraryCategory Category, ImportIssue? Issue = null);

/// <summary>Entscheidet, in welche Kategorie ein Titel ohne eigenen Ordner kommt.</summary>
public static class CategorySelector
{
    /// <param name="chosen">Von Hand gewählt, geht allem anderen vor.</param>
    /// <param name="existing">Dort liegt schon etwas von diesem Titel, z. B. ein Film ohne eigenen Ordner.</param>
    /// <returns><c>null</c>, wenn keine Kategorie dieser Art einen Zielordner hat.</returns>
    public static CategoryChoice? Select(CategorySet categories, TitleInfo title, LibraryCategory? chosen = null, LibraryCategory? existing = null)
    {
        if ((chosen ?? existing) is { } known) return new CategoryChoice(known);

        var candidates = categories.GetUsable(title.Kind);
        if (candidates.Count == 0) return null;

        var fallback = categories.GetDefault(title.Kind)!;
        if (!candidates.Contains(fallback))
        {
            return new CategoryChoice(candidates[0], new ImportIssue(
                ImportLevel.Check, $"„{title.DisplayName}“ ist neu, und „{fallback.Name}“ hat noch keinen Zielordner. Vorgeschlagen ist „{candidates[0].Name}“."));
        }

        if (candidates.Count == 1) return new CategoryChoice(fallback);

        // Was in die anderen gehört, kann MediaTaqqer nicht wissen. Weitere Folgen finden später über den Ordner ihren Platz
        var names = candidates.Select(c => $"„{c.Name}“").ToList();
        return new CategoryChoice(fallback, new ImportIssue(
            ImportLevel.Check, $"„{title.DisplayName}“ ist neu. Gehört der Titel zu {string.Join(", ", names.SkipLast(1))} oder {names[^1]}? Vorgeschlagen ist „{fallback.Name}“."));
    }
}
