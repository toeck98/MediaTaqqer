using MediaTaqqer.Core.Import;
using MudBlazor;

namespace MediaTaqqer.Services;

/// <param name="Key">Steht so in den Einstellungen und darf sich nicht ändern.</param>
/// <param name="Value">Symbol als SVG oder Farbe als CSS-Wert.</param>
public sealed record CategoryStyle(string Key, string Label, string Value);

/// <summary>Symbole und Farben, die eine Kategorie haben kann.</summary>
public static class CategoryStyles
{
    private const string ShowIcon = "tv";
    private const string MovieIcon = "movie";

    public static IReadOnlyList<CategoryStyle> Icons { get; } =
    [
        new(ShowIcon, "Fernseher", MudBlazor.Icons.Material.Filled.Tv),
        new(MovieIcon, "Film", MudBlazor.Icons.Material.Filled.Movie),
        new("anime", "Animation", MudBlazor.Icons.Material.Filled.Animation),
        new("nature", "Natur", MudBlazor.Icons.Material.Filled.Forest),
        new("child", "Kinder", MudBlazor.Icons.Material.Filled.ChildCare),
        new("family", "Familie", MudBlazor.Icons.Material.Filled.FamilyRestroom),
        new("documentary", "Wissen", MudBlazor.Icons.Material.Filled.School),
        new("science", "Forschung", MudBlazor.Icons.Material.Filled.Science),
        new("world", "Welt", MudBlazor.Icons.Material.Filled.Public),
        new("history", "Geschichte", MudBlazor.Icons.Material.Filled.AccountBalance),
        new("space", "Weltraum", MudBlazor.Icons.Material.Filled.RocketLaunch),
        new("crime", "Krimi", MudBlazor.Icons.Material.Filled.Fingerprint),
        new("comedy", "Bühne", MudBlazor.Icons.Material.Filled.TheaterComedy),
        new("sport", "Sport", MudBlazor.Icons.Material.Filled.SportsSoccer),
        new("music", "Musik", MudBlazor.Icons.Material.Filled.MusicNote),
        new("star", "Stern", MudBlazor.Icons.Material.Filled.Star)
    ];

    /// <summary>Mittlere Helligkeit, damit sie sich vom hellen wie vom dunklen Grund abheben. Der Name steht immer daneben.</summary>
    public static IReadOnlyList<CategoryStyle> Colors { get; } =
    [
        new("red", "Rot", "#e53935"),
        new("orange", "Orange", "#d9630a"),
        new("yellow", "Gelb", "#a67c00"),
        new("green", "Grün", "#388e3c"),
        new("teal", "Türkis", "#00897b"),
        new("blue", "Blau", "#1e80d8"),
        new("violet", "Violett", "#9558d8"),
        new("pink", "Rosa", "#e0407b")
    ];

    /// <summary>Schlüssel des gezeigten Symbols: Fehlt es oder ist es unbekannt, gilt das der Art.</summary>
    public static string GetIconKey(string? key, MediaKind kind) =>
        Icons.Any(i => i.Key == key) ? key! : kind == MediaKind.Movie ? MovieIcon : ShowIcon;

    public static string GetIcon(string? key, MediaKind kind) => Icons.First(i => i.Key == GetIconKey(key, kind)).Value;

    /// <summary>CSS-Wert oder <c>null</c>, wenn die Kategorie keine Farbe hat.</summary>
    public static string? GetColor(string? key) => Colors.FirstOrDefault(c => c.Key == key)?.Value;

    public static string GetKindName(MediaKind kind) => kind == MediaKind.Movie ? "Filme" : "Serien";
}
