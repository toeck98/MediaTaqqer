using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Jellyfin;

namespace MediaTaqqer.Library.Settings;

public class AppSettings
{
    public const string DefaultTmdbLanguage = "de-DE";

    public string TmdbApiKey { get; set; } = string.Empty;
    public string TmdbLanguage { get; set; } = DefaultTmdbLanguage;
    public string ExifToolPath { get; set; } = @"tools\exiftool.exe";
    public string MkvToolNixPath { get; set; } = @"C:\Program Files\MKVToolNix";
    public string DefaultFileExtension { get; set; } = ".mkv";
    public string JellyfinNamingPattern { get; set; } = SeriesProfile.DefaultNamingPattern;
    public bool IsDarkMode { get; set; } = true;
    public bool ReplaceUmlauts { get; set; } = false;
    public bool CreateSeasonFolders { get; set; } = true;
    public List<string> RecentFolders { get; set; } = [];

    /// <summary>Ordner, auf die MediaTaqqer zugreifen darf. <c>null</c> heißt: noch nie eingerichtet.</summary>
    public List<FileRootSettings>? Roots { get; set; }

    /// <summary>Ordner, in denen neue Dateien ankommen.</summary>
    public List<InboxSettings> Inboxes { get; set; } = [];

    /// <summary>Die Bibliotheken mit ihren Ordnern und Profilen. Zum Nachschlagen dient <see cref="GetCategories"/>.</summary>
    public List<LibraryCategory> Categories { get; set; } = [];

    /// <summary>Vorlagen für Ordner und Dateien der Bibliothek.</summary>
    public LibraryNamingSettings LibraryNaming { get; set; } = new();

    /// <summary>
    /// Zielordner und Profile bis v2.5.0. Gelesen werden sie nur, solange es keine <see cref="Categories"/> gibt. Geschrieben
    /// werden sie weiter, damit die Rückkehr zu v2.5.0 möglich bleibt.
    /// </summary>
    public List<LibrarySettings> Libraries { get; set; } = [];

    /// <inheritdoc cref="Libraries"/>
    public string MovieProfile { get; set; } = CompliancePreset.German;

    /// <inheritdoc cref="Libraries"/>
    public string ShowProfile { get; set; } = CompliancePreset.German;

    /// <summary>Wie neue Titel auf mehrere Zielordner verteilt werden.</summary>
    public PlacementSettings Placement { get; set; } = new();

    /// <summary>So viele Tage bleiben Dateien im Papierkorb, 0 heißt für immer.</summary>
    public int RecycleBinRetentionDays { get; set; } = 30;

    public JellyfinSettings Jellyfin { get; set; } = new();

    /// <summary>Dorthin gehen Ereignisse als JSON, zum Beispiel an Home Assistant. Leer heißt aus.</summary>
    public string WebhookUrl { get; set; } = string.Empty;

    /// <summary>Damit melden andere Programme neue Dateien im Eingang an. Leer heißt: Schnittstelle aus.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Einmal am Tag bei GitHub nach einer neuen Version sehen.</summary>
    public bool ChecksForUpdates { get; set; } = true;

    /// <summary>Momentaufnahme der Kategorien. Nie gespeicherte Einstellungen ohne Kategorien liefern die aus den alten Feldern.</summary>
    public CategorySet GetCategories() => new(Categories.Count > 0 ? Categories : CategoryMigration.CreateFromOldFields(this));

    /// <summary>Die Namensbildung einer Kategorie: mit ihren eigenen Vorlagen, sonst mit den globalen.</summary>
    public LibraryNaming CreateNaming(LibraryCategory? category) => new(category?.Naming ?? LibraryNaming, ReplaceUmlauts);

    /// <summary>Sprache der Titel und Folgen: die der Kategorie, sonst die globale.</summary>
    public string GetTitleLanguage(LibraryCategory? category = null) =>
        !string.IsNullOrWhiteSpace(category?.TitleLanguage) ? category.TitleLanguage
        : !string.IsNullOrWhiteSpace(TmdbLanguage) ? TmdbLanguage
        : DefaultTmdbLanguage;

    /// <summary>Die Sprache der Kategorie, wenn sie von der globalen abweicht, sonst <c>null</c>.</summary>
    public string? GetOwnTitleLanguage(LibraryCategory? category)
    {
        var language = GetTitleLanguage(category);
        return language.Equals(GetTitleLanguage(), StringComparison.OrdinalIgnoreCase) ? null : language;
    }

    /// <summary>Gilt in jedem Ordner, den beide Stände kennen, dieselbe Titelsprache?</summary>
    public bool HasSameTitleLanguages(AppSettings other)
    {
        var theirs = other.GetCategories();
        return GetCategories().GetFolders().All(folder => theirs.FindByPath(folder.Path, folder.Category.Kind) is not { } category
            || GetTitleLanguage(folder.Category).Equals(other.GetTitleLanguage(category), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Erzeugt eine unabhängige Kopie (inkl. eigener Listen), damit Änderungen an der
    /// Kopie - z. B. in einem noch nicht gespeicherten Einstellungsformular - die globalen Einstellungen nicht berühren.
    /// </summary>
    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.RecentFolders = [.. RecentFolders];
        copy.Roots = Roots?.Select(r => r.Clone()).ToList();
        copy.Inboxes = Inboxes.Select(i => i.Clone()).ToList();
        copy.Categories = Categories.Select(c => c.Clone()).ToList();
        copy.Libraries = Libraries.Select(l => l.Clone()).ToList();
        copy.Jellyfin = Jellyfin.Clone();
        copy.Placement = Placement.Clone();
        copy.LibraryNaming = LibraryNaming with { };
        return copy;
    }
}

