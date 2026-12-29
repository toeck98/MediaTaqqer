using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.Import;

/// <summary>Die festen Genre-Listen von TMDb. Serien und Filme haben teils verschiedene.</summary>
public static class TmdbGenres
{
    public const int Animation = 16;
    public const int Documentary = 99;

    private static readonly (int Id, string Name)[] Show =
    [
        (10759, "Action & Adventure"), (Animation, "Animation"), (35, "Komödie"), (80, "Krimi"), (Documentary, "Dokumentarfilm"),
        (18, "Drama"), (10751, "Familie"), (10762, "Kinder"), (9648, "Mystery"), (10763, "Nachrichten"), (10764, "Reality"),
        (10765, "Sci-Fi & Fantasy"), (10766, "Seifenoper"), (10767, "Talk"), (10768, "Krieg & Politik"), (37, "Western")
    ];

    private static readonly (int Id, string Name)[] Movie =
    [
        (28, "Action"), (12, "Abenteuer"), (Animation, "Animation"), (35, "Komödie"), (80, "Krimi"), (Documentary, "Dokumentarfilm"),
        (18, "Drama"), (10751, "Familie"), (14, "Fantasy"), (36, "Historie"), (27, "Horror"), (10402, "Musik"), (9648, "Mystery"),
        (10749, "Liebesfilm"), (878, "Science Fiction"), (10770, "TV-Film"), (53, "Thriller"), (10752, "Kriegsfilm"), (37, "Western")
    ];

    /// <summary>Die Genres einer Art in der Reihenfolge von TMDb.</summary>
    public static IReadOnlyList<(int Id, string Name)> For(MediaKind kind) => kind == MediaKind.Movie ? Movie : Show;

    public static string GetName(MediaKind kind, int id) => For(kind).FirstOrDefault(g => g.Id == id).Name ?? $"Nr. {id}";
}

/// <summary>Originalsprachen, die eine Regel zur Auswahl stellt, in den Codes von TMDb.</summary>
public static class TmdbLanguages
{
    private static readonly (string Code, string Name)[] Known =
    [
        ("ja", "Japanisch"), ("ko", "Koreanisch"), ("zh", "Chinesisch"), ("en", "Englisch"), ("de", "Deutsch"), ("fr", "Französisch"),
        ("es", "Spanisch"), ("it", "Italienisch"), ("pt", "Portugiesisch"), ("nl", "Niederländisch"), ("da", "Dänisch"), ("sv", "Schwedisch"),
        ("no", "Norwegisch"), ("fi", "Finnisch"), ("pl", "Polnisch"), ("ru", "Russisch"), ("tr", "Türkisch"), ("hi", "Hindi"), ("th", "Thai")
    ];

    public static IReadOnlyList<string> Codes { get; } = Known.Select(l => l.Code).ToList();

    /// <summary>Deutscher Name, Unbekanntes erscheint als Code.</summary>
    public static string GetName(string code) => Known.FirstOrDefault(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase)).Name ?? code;
}
