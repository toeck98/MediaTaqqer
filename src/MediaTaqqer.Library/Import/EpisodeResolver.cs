using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.Online;

namespace MediaTaqqer.Library.Import;

public sealed record EpisodeMatch(IReadOnlyList<EpisodeInfo> Episodes, ImportIssue? Issue = null);

/// <summary>Findet zu den Nummern im Namen die Folgen bei TMDb.</summary>
public sealed class EpisodeResolver(TMDbService tmdb, ImportDecisions decisions)
{
    /// <param name="language">Sprache der Folgentitel, <c>null</c> heißt die eingestellte.</param>
    public async Task<EpisodeMatch> ResolveAsync(int showId, ReleaseName name, CancellationToken ct = default, bool useRememberedOrder = true, string? language = null)
    {
        if (name.Episodes.Count == 0 && name.AbsoluteEpisodes.Count == 0) return new EpisodeMatch([]);

        if (useRememberedOrder && decisions.FindOrder(showId) is { } orderId) return await FindInOrderAsync(showId, orderId, name, language, ct);

        var seasons = (await tmdb.GetTvShowAsync(showId, language, ct)).Seasons.Where(s => s.EpisodeCount > 0).ToList();
        if (name is { Season: { } season, Episodes.Count: > 0 }) return await FindAsync(showId, seasons, season, name.Episodes, name.EpisodeTitle, language, ct);

        // Ohne Staffel: Bei nur einer Staffel ist die Sache klar, sonst könnte durchgezählt sein
        var numbers = name.Episodes.Count > 0 ? name.Episodes : name.AbsoluteEpisodes;
        var regular = seasons.Where(s => s.SeasonNumber > 0).ToList();
        return regular.Count == 1
            ? await FindAsync(showId, seasons, regular[0].SeasonNumber, numbers, name.EpisodeTitle, language, ct)
            : await FindAbsoluteAsync(showId, regular, numbers, language, ct);
    }

    /// <inheritdoc cref="ResolveAsync"/>
    public async Task<IReadOnlyList<EpisodeInfo>> GetSeasonAsync(int showId, int season, CancellationToken ct = default, string? language = null) =>
        (await tmdb.GetSeasonEpisodesAsync(showId, season, language, ct))
        .Select(e => new EpisodeInfo(season, e.EpisodeNumber, e.Title, e.HasRealTitle, e.Runtime, e.AirDate))
        .ToList();

    private async Task<EpisodeMatch> FindAsync(
        int showId, List<TmdbSeasonItem> seasons, int season, IReadOnlyList<int> numbers, string? titleInName, string? language, CancellationToken ct)
    {
        if (seasons.All(s => s.SeasonNumber != season)) return Open($"Staffel {season} gibt es bei TMDb nicht.");

        var available = await GetSeasonAsync(showId, season, ct, language);
        var found = numbers.Select(n => available.FirstOrDefault(e => e.Number == n)).OfType<EpisodeInfo>().ToList();
        return found.Count == numbers.Count
            ? new EpisodeMatch(found, CheckTitle(titleInName, found, available))
            : Open($"Folge {numbers.First(n => available.All(e => e.Number != n))} gibt es bei TMDb in Staffel {season} nicht ({available.Count} Folgen).");
    }

    /// <summary>
    /// Steht im Namen der Titel einer anderen Folge, ist die Datei falsch nummeriert oder anders gezählt. Nur gleiche Titel
    /// zählen, denn „Teil 1“ und „Teil 2“ sind einander schon sehr ähnlich.
    /// </summary>
    private static ImportIssue? CheckTitle(string? titleInName, List<EpisodeInfo> found, IReadOnlyList<EpisodeInfo> available)
    {
        if (titleInName == null || found.Any(e => TitleComparer.AreEqual(titleInName, e.Title))) return null;

        return available.FirstOrDefault(e => e.HasTitle && TitleComparer.AreEqual(titleInName, e.Title)) is { } other
            ? new ImportIssue(ImportLevel.Check, $"Der Titel „{titleInName}“ im Namen gehört bei TMDb zu Folge {other.Number}.")
            : null;
    }

    /// <summary>Übersetzt die Nummern aus einer anderen Zählweise in die von TMDb, nach der auch Jellyfin zählt.</summary>
    private async Task<EpisodeMatch> FindInOrderAsync(int showId, string orderId, ReleaseName name, string? language, CancellationToken ct)
    {
        var order = await tmdb.GetOrderedEpisodesAsync(orderId, ct);
        var numbers = name.Episodes.Count > 0 ? name.Episodes : name.AbsoluteEpisodes;
        var hasSeason = name.Season != null && name.Episodes.Count > 0;
        var regular = order.Where(e => e.Season > 0).ToList();

        var episodes = new List<EpisodeInfo>();
        foreach (var number in numbers)
        {
            var entry = hasSeason ? order.Find(e => e.Season == name.Season && e.Number == number) : regular.ElementAtOrDefault(number - 1);
            if (entry == null) return Open($"{(hasSeason ? $"S{name.Season:00}E{number:00}" : $"Nummer {number}")} gibt es in der gewählten Zählweise nicht.");

            var episode = (await GetSeasonAsync(showId, entry.StandardSeason, ct, language)).FirstOrDefault(e => e.Number == entry.StandardNumber);
            if (episode == null) return Open($"Folge {entry.StandardNumber} gibt es bei TMDb in Staffel {entry.StandardSeason} nicht.");
            episodes.Add(episode);
        }

        return new EpisodeMatch(episodes);
    }

    private async Task<EpisodeMatch> FindAbsoluteAsync(int showId, List<TmdbSeasonItem> seasons, IReadOnlyList<int> numbers, string? language, CancellationToken ct)
    {
        var episodes = new List<EpisodeInfo>();
        foreach (var number in numbers)
        {
            // Manche Serien zählen bei TMDb selbst durch: Dann trägt die Folge ihre durchlaufende Nummer
            var offset = 0;
            foreach (var season in seasons.OrderBy(s => s.SeasonNumber))
            {
                if (number <= offset + season.EpisodeCount)
                {
                    var available = await GetSeasonAsync(showId, season.SeasonNumber, ct, language);
                    var episode = available.FirstOrDefault(e => e.Number == number) is { } sameNumber && available[0].Number > 1
                        ? sameNumber
                        : available.ElementAtOrDefault(number - offset - 1);
                    if (episode != null) episodes.Add(episode);
                    break;
                }

                offset += season.EpisodeCount;
            }
        }

        if (episodes.Count != numbers.Count) return Open($"Die durchlaufende Nummer {numbers[^1]} liegt hinter der letzten Folge.");

        var target = string.Join(", ", episodes.Select(e => $"S{e.Season:00}E{e.Number:00}"));
        return new EpisodeMatch(episodes, new ImportIssue(ImportLevel.Check, $"Ohne Staffel im Namen: Nummer {string.Join(", ", numbers)} durchgezählt ergibt {target}."));
    }

    private static EpisodeMatch Open(string message) => new([], new ImportIssue(ImportLevel.Open, message));
}
