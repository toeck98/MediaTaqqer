using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace MediaTaqqer.Library.Tests;

/// <summary>Kleiner TMDb-Bestand für Tests des Eingangs. Sucht wie TMDb in deutschen, Original- und weiteren Titeln.</summary>
public sealed partial class TmdbCatalog
{
    private sealed record Show(int Id, string Title, string Original, string Language, int Year, double Popularity, string[] Others, Dictionary<int, string[]> Seasons, int Runtime);

    private sealed record Movie(int Id, string Title, string Original, string Language, int Year, double Popularity, int Runtime);

    private readonly List<Show> _shows = [];
    private readonly List<Movie> _movies = [];

    /// <summary>Staffel n startet im Jahr <paramref name="year"/> + n, je Tag erscheint eine Folge.</summary>
    /// <param name="seasons">Folgentitel je Staffel. Fehlt ein Titel, steht dort „Folge n“.</param>
    public TmdbCatalog AddShow(
        int id, string title, int year, Dictionary<int, string[]> seasons, string? original = null, string language = "en", double popularity = 10, string[]? others = null, int runtime = 0)
    {
        _shows.Add(new Show(id, title, original ?? title, language, year, popularity, others ?? [], seasons, runtime));
        return this;
    }

    public TmdbCatalog AddMovie(int id, string title, int year, string? original = null, string language = "en", double popularity = 10, int runtime = 0)
    {
        _movies.Add(new Movie(id, title, original ?? title, language, year, popularity, runtime));
        return this;
    }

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
        if (address.StartsWith("/3/search/tv")) return SearchShows(query["query"]!, query["first_air_date_year"]);
        if (address.StartsWith("/3/search/movie")) return SearchMovies(query["query"]!, query["year"]);
        if (address.StartsWith("/3/find/")) return FindByTvdb(address);

        if (address.StartsWith("/3/tv/episode_group/")) return DescribeOrder(address["/3/tv/episode_group/".Length..].Split('?')[0]);
        if (address.Contains("/episode_groups")) return DescribeOrders(int.Parse(address.Split('/')[3]));

        if (SeasonAddress().Match(address) is { Success: true } season)
        {
            var show = _shows.Single(s => s.Id == int.Parse(season.Groups[1].Value));
            var number = int.Parse(season.Groups[2].Value);
            return JsonSerializer.Serialize(new
            {
                episodes = show.Seasons[number].Select((title, i) => new { episode_number = i + 1, name = title, runtime = show.Runtime, air_date = $"{show.Year + number}-01-{i + 1:00}" })
            });
        }

        var details = DetailsAddress().Match(address);
        if (!details.Success) return null;

        var id = int.Parse(details.Groups[2].Value);
        return details.Groups[1].Value == "tv" ? Describe(_shows.SingleOrDefault(s => s.Id == id)) : Describe(_movies.SingleOrDefault(m => m.Id == id));
    }

    // TVDB-ID = TMDb-ID + 1000
    private string FindByTvdb(string address)
    {
        var id = int.Parse(address["/3/find/".Length..address.IndexOf('?')]) - 1000;
        return JsonSerializer.Serialize(new { tv_results = _shows.Where(s => s.Id == id).Select(s => new { id = s.Id }), movie_results = Array.Empty<object>() });
    }

    private string SearchShows(string query, string? year) => JsonSerializer.Serialize(new
    {
        results = _shows
            .Where(s => (year == null || year == $"{s.Year}") && s.Others.Append(s.Title).Append(s.Original).Any(t => Contains(t, query)))
            .Select(s => new { id = s.Id, name = s.Title, original_name = s.Original, original_language = s.Language, popularity = s.Popularity, first_air_date = $"{s.Year}-01-01" })
    });

    private string SearchMovies(string query, string? year) => JsonSerializer.Serialize(new
    {
        results = _movies
            .Where(m => (year == null || year == $"{m.Year}") && (Contains(m.Title, query) || Contains(m.Original, query)))
            .Select(m => new { id = m.Id, title = m.Title, original_title = m.Original, original_language = m.Language, popularity = m.Popularity, release_date = $"{m.Year}-01-01" })
    });

    /// <summary>Großzügig wie die echte Suche: Der Anfang des ersten Wortes genügt.</summary>
    private static bool Contains(string title, string query) => title.Contains(query.Split(' ')[0][..Math.Min(4, query.Split(' ')[0].Length)], StringComparison.OrdinalIgnoreCase);

    private static object Translations(string title, string field) =>
        new { translations = new[] { new { iso_639_1 = "de", iso_3166_1 = "DE", data = new Dictionary<string, string> { [field] = title } } } };

    private static string Describe(Show? s) => s == null ? string.Empty : JsonSerializer.Serialize(new
    {
        id = s.Id, name = s.Title, original_name = s.Original, original_language = s.Language, first_air_date = $"{s.Year}-01-01",
        seasons = s.Seasons.Select(x => new { season_number = x.Key, name = $"Staffel {x.Key}", episode_count = x.Value.Length }),
        external_ids = new { tvdb_id = s.Id + 1000 },
        alternative_titles = new { results = s.Others.Select(t => new { title = t }) },
        translations = Translations(s.Title, "name")
    });

    private static string Describe(Movie? m) => m == null ? string.Empty : JsonSerializer.Serialize(new
    {
        id = m.Id, title = m.Title, original_title = m.Original, original_language = m.Language, release_date = $"{m.Year}-01-01", runtime = m.Runtime,
        translations = Translations(m.Title, "title")
    });
}
