using System.Globalization;
using System.Text;
using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Core.Import;

/// <summary>
/// Ändert die Liste der Kategorien so, dass sie gültig bleibt: Jede hat eine eigene Kennung, und je Art gibt es genau eine
/// Auffangkategorie. Dateien rührt nichts davon an.
/// </summary>
public static class CategoryEditing
{
    /// <summary>Nimmt eine Kategorie ohne Kennung neu auf oder ersetzt die mit derselben Kennung an ihrem Platz.</summary>
    public static void Save(List<LibraryCategory> categories, LibraryCategory category)
    {
        category.Name = category.Name.Trim();
        var index = category.Id.Length == 0 ? -1 : categories.FindIndex(c => c.Id == category.Id);
        if (index >= 0)
        {
            categories[index] = category;
        }
        else
        {
            category.Id = CreateId(category.Name, categories.Select(c => c.Id));
            categories.Add(category);
        }

        if (category.IsDefault)
        {
            foreach (var other in categories.Where(c => c != category && c.Kind == category.Kind)) other.IsDefault = false;
        }

        EnsureDefaults(categories);
    }

    /// <summary>Warum sich die Kategorie nicht löschen lässt, oder <c>null</c>.</summary>
    public static string? GetRemoveProblem(IReadOnlyCollection<LibraryCategory> categories, LibraryCategory category)
    {
        // Ganz ohne Kategorien sähe die Datei aus wie eine aus v2.5.0, und beim Laden entstünden sie neu
        if (categories.Count <= 1) return "Die letzte Kategorie muss bleiben.";
        return category.IsDefault && categories.Any(c => c != category && c.Kind == category.Kind)
            ? $"„{category.Name}“ ist die Auffangkategorie. Bestimme zuerst eine andere dafür."
            : null;
    }

    /// <summary>Verschiebt die Kategorie in der Anzeige, z. B. mit -1 um einen Platz nach vorn.</summary>
    public static void Move(List<LibraryCategory> categories, LibraryCategory category, int offset)
    {
        var index = categories.IndexOf(category);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= categories.Count) return;

        categories.RemoveAt(index);
        categories.Insert(target, category);
    }

    /// <summary>Genau eine Auffangkategorie je Art. Sind mehrere oder keine festgelegt, gilt die erste.</summary>
    public static void EnsureDefaults(IReadOnlyCollection<LibraryCategory> categories)
    {
        foreach (var sameKind in categories.GroupBy(c => c.Kind))
        {
            var first = sameKind.FirstOrDefault(c => c.IsDefault) ?? sameKind.First();
            foreach (var category in sameKind) category.IsDefault = category == first;
        }
    }

    /// <summary>Fände das Einlesen dasselbe vor? Zu welcher Kategorie ein Ordner gehört, ist dafür egal, solange die Art gleich bleibt.</summary>
    public static bool HaveSameFolders(IEnumerable<LibraryCategory> first, IEnumerable<LibraryCategory> second) => GetRoots(first).SetEquals(GetRoots(second));

    private static HashSet<(MediaKind, string)> GetRoots(IEnumerable<LibraryCategory> categories) =>
        new CategorySet(categories).GetFolders().Select(f => (f.Category.Kind, f.Root)).ToHashSet();

    /// <summary>Kennung wie „kinder-filme“, die in Adressen ohne Umschreibung auskommt.</summary>
    public static string CreateId(string name, IEnumerable<string> taken)
    {
        var text = new StringBuilder();
        foreach (var c in ReplaceUmlauts(name.ToLowerInvariant()).Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c)) text.Append(c);
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && text.Length > 0 && text[^1] != '-') text.Append('-');
        }

        var id = text.ToString().Trim('-');
        if (id.Length == 0) id = "kategorie";

        var used = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = id;
        for (var i = 2; used.Contains(result); i++) result = $"{id}-{i}";
        return result;
    }

    private static string ReplaceUmlauts(string text) => text.Normalize(NormalizationForm.FormC)
        .Replace("ä", "ae", StringComparison.Ordinal)
        .Replace("ö", "oe", StringComparison.Ordinal)
        .Replace("ü", "ue", StringComparison.Ordinal)
        .Replace("ß", "ss", StringComparison.Ordinal);
}
