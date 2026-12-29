using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace MediaTaqqer.Library.Tests;

/// <summary>Kleiner TMDb-Bestand für Tests des Eingangs. Sucht wie TMDb in deutschen, Original- und weiteren Titeln.</summary>
public sealed partial class TmdbCatalog
{
    private sealed record Show(int Id, string Title, string Original, string Language, int Year, double Popularity, string[] Others, Dictionary<int, string[]> Seasons, int Runtime, int[] Genres);

    private sealed record Movie(int Id, string Title, string Original, string Language, int Year, double Popularity, int Runtime, int[] Genres);

    private readonly List<Show> _shows = [];
    private readonly List<Movie> _movies = [];
    private readonly Dictionary<(bool IsShow, int Id, string Language), (string Title, Dictionary<int, string[]> Seasons)> _translations = [];

    /// <summary>Staffel n startet im Jahr <paramref name="year"/> + n, je Tag erscheint eine Folge.</summary>
    /// <param name="seasons">Folgentitel je Staffel. Fehlt ein Titel, steht dort „Folge n“.</param>
    public TmdbCatalog AddShow(
        int id, string title, int year, Dictionary<int, string[]> seasons, string? original = null, string language = "en", double popularity = 10, string[]? others = null, int runtime = 0,
        int[]? genres = null)
    {
        _shows.Add(new Show(id, title, original ?? title, language, year, popularity, others ?? [], seasons, runtime, genres ?? []));
        return this;
    }

    public TmdbCatalog AddMovie(int id, string title, int year, string? original = null, string language = "en", double popularity = 10, int runtime = 0, int[]? genres = null)
    {
        _movies.Add(new Movie(id, title, original ?? title, language, year, popularity, runtime, genres ?? []));
        return this;
    }

    /// <summary>Titel und Folgentitel in einer weiteren Sprache, z. B. „en“. Ohne Angabe liefert der Bestand in jeder Sprache dasselbe.</summary>
    /// <param name="seasons">Ein leerer Folgentitel heißt: nicht übersetzt.</param>
    public TmdbCatalog TranslateShow(int id, string language, string title, Dictionary<int, string[]>? seasons = null)
    {
        _translations[(true, id, language)] = (title, seasons ?? []);
        return this;
    }

    public TmdbCatalog TranslateMovie(int id, string language, string title)
    {
        _translations[(false, id, language)] = (title, []);
        return this;
    }

    private string LocalTitle(bool isShow, int id, string language, string title) =>
        _translations.TryGetValue((isShow, id, language), out var translation) ? translation.Title : title;

    private IEnumerable<string> TranslatedTitles(bool isShow, int id) =>
        _translations.Where(t => t.Key.IsShow == isShow && t.Key.Id == id).Select(t => t.Value.Title);

    public static string[] Episodes(int count) => Enumerable.Range(1, count).Select(n => $"Titel {n}").ToArray();

    private readonly Dictionary<string, (int ShowId, int Type, (int Order, (int Season, int Number)[] Episodes)[] Groups)> _orders = [];

    /// <param name="type">Art nach TMDb, 2 ist durchlaufend, 3 die DVD-Reihenfolge.</param>
    public TmdbCatalog AddOrder(string id, int showId, int type, params (int Order, (int Season, int Number)[] Episodes)[] groups)
    {
        _orders[id] = (showId, type, groups);
        return this;
    }

    private string DescribeOrders(int showId) => JsonSerializer.Serialize(new
    {
        results = _orders.Where(o => o.Value.ShowId == showId)
            .Select(o => new { id = o.Key, name = o.Key, type = o.Value.Type, episode_count = o.Value.Groups.Sum(g => g.Episodes.Length) })
    });

    private string DescribeOrder(string id) => JsonSerializer.Serialize(new
    {
        id, name = id, type = _orders[id].Type,
        groups = _orders[id].Groups.Select(g => new
        {
            order = g.Order,
            episodes = g.Episodes.Select((e, i) => new { order = i, season_number = e.Season, episode_number = e.Number })
        })
    });

    [GeneratedRegex(@"^/3/tv/(\d+)/season/(\d+)")]
    private static partial Regex SeasonAddress();

    [GeneratedRegex(@"^/3/(tv|movie)/(\d+)")]
    private static partial Regex DetailsAddress();

    /// <summary>Für <see cref="StubTmdbServer.BodyFor"/>.</summary>
    public string? Answer(string address)
    {
        var query = HttpUtility.ParseQueryString(address[(address.IndexOf('?') + 1)..]);
        var language = query["language"]?.Split('-')[0] ?? string.Empty;
        if (address.StartsWith("/3/search/tv")) return SearchShows(query["query"]!, query["first_air_date_year"], language);
        if (address.StartsWith("/3/search/movie")) return SearchMovies(query["query"]!, query["year"], language);
        if (address.StartsWith("/3/find/")) return FindByTvdb(address);

        if (address.StartsWith("/3/tv/episode_group/")) return DescribeOrder(address["/3/tv/episode_group/".Length..].Split('?')[0]);
        if (address.Contains("/episode_groups")) return DescribeOrders(int.Parse(address.Split('/')[3]));

        if (SeasonAddress().Match(address) is { Success: true } season)
        {
            var show = _shows.Single(s => s.Id == int.Parse(season.Groups[1].Value));
            var number = int.Parse(season.Groups[2].Value);
            var titles = _translations.GetValueOrDefault((true, show.Id, language)).Seasons?.GetValueOrDefault(number) ?? show.Seasons[number];
            return JsonSerializer.Serialize(new
            {
                episodes = titles.Select((title, i) => new { episode_number = i + 1, name = title, runtime = show.Runtime, air_date = $"{show.Year + number}-01-{i + 1:00}" })
            });
        }

        var details = DetailsAddress().Match(address);
        if (!details.Success) return null;

        var id = int.Parse(details.Groups[2].Value);
        return details.Groups[1].Value == "tv"
            ? Describe(_shows.SingleOrDefault(s => s.Id == id), language)
            : Describe(_movies.SingleOrDefault(m => m.Id == id), language);
    }

    // TVDB-ID = TMDb-ID + 1000
    private string FindByTvdb(string address)
    {
        var id = int.Parse(address["/3/find/".Length..address.IndexOf('?')]) - 1000;
        return JsonSerializer.Serialize(new { tv_results = _shows.Where(s => s.Id == id).Select(s => new { id = s.Id }), movie_results = Array.Empty<object>() });
    }

    private string SearchShows(string query, string? year, string language) => JsonSerializer.Serialize(new
    {
        results = _shows
            .Where(s => (year == null || year == $"{s.Year}")
                        && s.Others.Append(s.Title).Append(s.Original).Concat(TranslatedTitles(true, s.Id)).Any(t => Contains(t, query)))
            .Select(s => new { id = s.Id, name = LocalTitle(true, s.Id, language, s.Title), original_name = s.Original, original_language = s.Language, popularity = s.Popularity, first_air_date = $"{s.Year}-01-01" })
    });

    private string SearchMovies(string query, string? year, string language) => JsonSerializer.Serialize(new
    {
        results = _movies
            .Where(m => (year == null || year == $"{m.Year}") && TranslatedTitles(false, m.Id).Append(m.Title).Append(m.Original).Any(t => Contains(t, query)))
            .Select(m => new { id = m.Id, title = LocalTitle(false, m.Id, language, m.Title), original_title = m.Original, original_language = m.Language, popularity = m.Popularity, release_date = $"{m.Year}-01-01" })
    });

    /// <summary>Großzügig wie die echte Suche: Der Anfang des ersten Wortes genügt.</summary>
    private static bool Contains(string title, string query) => title.Contains(query.Split(' ')[0][..Math.Min(4, query.Split(' ')[0].Length)], StringComparison.OrdinalIgnoreCase);

    private object Translations(bool isShow, int id, string title, string field) => new
    {
        translations = _translations.Where(t => t.Key.IsShow == isShow && t.Key.Id == id)
            .Select(t => (t.Key.Language, t.Value.Title))
            .Prepend(("de", title))
            .Select(t => new { iso_639_1 = t.Item1, iso_3166_1 = t.Item1.ToUpperInvariant(), data = new Dictionary<string, string> { [field] = t.Item2 } })
    };

    private string Describe(Show? s, string language) => s == null ? string.Empty : JsonSerializer.Serialize(new
    {
        id = s.Id, name = LocalTitle(true, s.Id, language, s.Title), original_name = s.Original, original_language = s.Language, first_air_date = $"{s.Year}-01-01",
        seasons = s.Seasons.Select(x => new { season_number = x.Key, name = $"Staffel {x.Key}", episode_count = x.Value.Length }),
        genres = s.Genres.Select(g => new { id = g }),
        external_ids = new { tvdb_id = s.Id + 1000 },
        alternative_titles = new { results = s.Others.Select(t => new { title = t }) },
        translations = Translations(true, s.Id, s.Title, "name")
    });

    private string Describe(Movie? m, string language) => m == null ? string.Empty : JsonSerializer.Serialize(new
    {
        id = m.Id, title = LocalTitle(false, m.Id, language, m.Title), original_title = m.Original, original_language = m.Language, release_date = $"{m.Year}-01-01", runtime = m.Runtime,
        genres = m.Genres.Select(g => new { id = g }),
        translations = Translations(false, m.Id, m.Title, "title")
    });
}
