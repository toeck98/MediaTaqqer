using System.Text.RegularExpressions;

namespace MediaTaqqer.Core.Import;

/// <summary>IDs aus einer NFO-Datei von Kodi, Jellyfin oder tinyMediaManager.</summary>
public sealed partial record NfoIds(int? TmdbId, string? ImdbId, int? TvdbId)
{
    /// <summary>Größere Dateien sind keine Beschreibung eines Titels.</summary>
    private const long MaxBytes = 2 * 1024 * 1024;

    /// <summary><c>null</c>, wenn die Datei fehlt, nicht lesbar ist oder keine ID enthält.</summary>
    public static NfoIds? Read(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length <= MaxBytes ? Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>IDs aus der NFO eines Serien- oder Filmordners.</summary>
    public static NfoIds? ReadFromFolder(string folder)
    {
        if (Read(Path.Combine(folder, "tvshow.nfo")) is { } show) return show;
        if (Read(Path.Combine(folder, "movie.nfo")) is { } movie) return movie;

        try
        {
            // Bei Filmen heißt die NFO oft wie der Film. Mehrere gehören eher zu Folgen.
            return Directory.EnumerateFiles(folder, "*.nfo").Take(2).ToList() is [var single] ? Read(single) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Liest den Text statt XML: Viele NFO-Dateien hängen eine Adresse an oder bestehen nur aus ihr.</summary>
    public static NfoIds? Parse(string text)
    {
        // Schauspieler tragen eigene IDs
        text = People().Replace(text, string.Empty);
        var tmdb = Tmdb().Match(text);
        var imdb = Imdb().Match(text);
        var tvdb = Tvdb().Match(text);
        return tmdb.Success || imdb.Success || tvdb.Success
            ? new NfoIds(GetNumber(tmdb), imdb.Success ? imdb.Groups["id"].Value : null, GetNumber(tvdb))
            : null;
    }

    private static int? GetNumber(Match match) => match.Success && int.TryParse(match.Groups["id"].Value, out var number) ? number : null;

    [GeneratedRegex(@"<(actor|director|credits|writer)\b.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex People();

    [GeneratedRegex("""(<uniqueid[^>]*type="tmdb"[^>]*>|<tmdbid>|themoviedb\.org/(tv|movie)/)\s*(?<id>\d+)""", RegexOptions.IgnoreCase)]
    private static partial Regex Tmdb();

    [GeneratedRegex("""(<uniqueid[^>]*type="imdb"[^>]*>|<imdb_?id>|<id>|imdb\.com/title/)\s*(?<id>tt\d+)""", RegexOptions.IgnoreCase)]
    private static partial Regex Imdb();

    [GeneratedRegex("""(<uniqueid[^>]*type="tvdb"[^>]*>|<tvdbid>)\s*(?<id>\d+)""", RegexOptions.IgnoreCase)]
    private static partial Regex Tvdb();
}
