using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.Import;

/// <param name="Issue">Grund zur Nachfrage, wenn auch eine andere Kategorie gemeint sein könnte.</param>
/// <param name="Reason">Warum diese Kategorie, falls das nicht offensichtlich ist.</param>
public sealed record CategoryChoice(LibraryCategory Category, ImportIssue? Issue = null, string? Reason = null);

/// <summary>Entscheidet, in welche Kategorie ein Titel ohne eigenen Ordner kommt. Die erste zutreffende Angabe gilt.</summary>
public static class CategorySelector
{
    /// <param name="chosen">Von Hand gewählt, geht allem anderen vor.</param>
    /// <param name="existing">Dort liegt schon etwas von diesem Titel, z. B. ein Film ohne eigenen Ordner.</param>
    /// <param name="inbox">Feste Kategorie des Eingangs, sie geht den Regeln vor.</param>
    /// <returns><c>null</c>, wenn keine Kategorie dieser Art einen Zielordner hat.</returns>
    public static CategoryChoice? Select(
        CategorySet categories, TitleInfo title, LibraryCategory? chosen = null, LibraryCategory? existing = null, LibraryCategory? inbox = null)
    {
        if (chosen != null) return new CategoryChoice(chosen);
        if (existing != null) return new CategoryChoice(existing, CheckInbox(title, existing, inbox));

        var candidates = categories.GetUsable(title.Kind);
        if (candidates.Count == 0) return null;
        if (inbox != null && candidates.Contains(inbox)) return new CategoryChoice(inbox, Reason: "Feste Kategorie des Eingangs");

        var choice = SelectByRules(categories, candidates, title);
        if (inbox == null) return choice;

        // Die feste Kategorie passt hier nicht. Dann gilt der übliche Vorschlag, aber nie ohne Nachfrage
        var why = inbox.Kind != title.Kind
            ? $"Der Eingang ist für „{inbox.Name}“, „{title.DisplayName}“ ist aber {(title.Kind == MediaKind.Movie ? "ein Film" : "eine Serie")}."
            : $"Der Eingang ist für „{inbox.Name}“, dort ist noch kein Zielordner eingestellt.";
        return choice with { Issue = new ImportIssue(ImportLevel.Check, $"{why} {choice.Issue?.Message ?? $"Vorgeschlagen ist „{choice.Category.Name}“."}") };
    }

    /// <summary>Nachfrage, wenn ein Titel woanders hinkommt, als die feste Kategorie seines Eingangs verlangt.</summary>
    public static ImportIssue? CheckInbox(TitleInfo title, LibraryCategory target, LibraryCategory? inbox) => inbox == null || inbox.Id == target.Id
        ? null
        : new ImportIssue(ImportLevel.Check, $"„{title.DisplayName}“ liegt schon in „{target.Name}“, der Eingang ist aber für „{inbox.Name}“.");

    private static CategoryChoice SelectByRules(CategorySet categories, List<LibraryCategory> candidates, TitleInfo title)
    {
        var fallback = categories.GetDefault(title.Kind)!;
        var hasFallback = candidates.Contains(fallback);
        if (hasFallback && candidates.Count == 1) return new CategoryChoice(fallback);

        var matching = candidates.Where(c => c.Rules.Matches(title) == true).ToList();
        if (matching.Count == 1) return new CategoryChoice(matching[0], Reason: $"Laut Regel: {matching[0].Rules.DescribeMatch(title)}");

        if (matching.Count > 1)
        {
            var proposal = hasFallback ? fallback : matching[0];
            return new CategoryChoice(proposal, Ask(
                $"„{title.DisplayName}“ ist neu und passt zu {Join(matching, "und")}. Vorgeschlagen ist „{proposal.Name}“."));
        }

        if (!hasFallback)
        {
            // Lieber keine Kategorie vorschlagen, deren Regel klar nicht passt
            var proposal = candidates.Find(c => c.Rules.IsEmpty || c.Rules.Matches(title) == null) ?? candidates[0];
            return new CategoryChoice(proposal, Ask(
                $"„{title.DisplayName}“ ist neu, und „{fallback.Name}“ hat noch keinen Zielordner. Vorgeschlagen ist „{proposal.Name}“."));
        }

        // Was in eine Kategorie ohne Regel gehört, kann MediaTaqqer nicht wissen. Weitere Folgen finden später über den Ordner ihren Platz
        var undecided = candidates.Where(c => c != fallback && c.Rules.Matches(title) == null).ToList();
        var possible = candidates.Where(c => c == fallback || c.Rules.IsEmpty || undecided.Contains(c)).ToList();
        if (possible.Count == 1)
        {
            return new CategoryChoice(fallback, Reason: "Keine Regel trifft zu");
        }

        var missing = undecided.Count == 0 ? string.Empty : $" TMDb fehlen Angaben für die Regel von {Join(undecided, "und")}.";
        return new CategoryChoice(fallback, Ask(
            $"„{title.DisplayName}“ ist neu.{missing} Gehört der Titel zu {Join(possible, "oder")}? Vorgeschlagen ist „{fallback.Name}“."));
    }

    private static ImportIssue Ask(string message) => new(ImportLevel.Check, message);

    /// <summary>Zum Beispiel „„Anime“, „Serien“ oder „Dokus““.</summary>
    private static string Join(List<LibraryCategory> categories, string word)
    {
        var names = categories.Select(c => $"„{c.Name}“").ToList();
        return names.Count == 1 ? names[0] : $"{string.Join(", ", names.SkipLast(1))} {word} {names[^1]}";
    }
}
