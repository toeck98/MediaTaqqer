using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.Online;

namespace MediaTaqqer.Library.Import;

public sealed record EpisodeMatch(IReadOnlyList<EpisodeInfo> Episodes, ImportIssue? Issue = null);

/// <summary>Findet zu den Nummern im Namen die Folgen bei TMDb.</summary>
public sealed class EpisodeResolver(TMDbService tmdb)
{
    public async Task<EpisodeMatch> ResolveAsync(int showId, ReleaseName name, CancellationToken ct = default)
    {
        if (name.Episodes.Count == 0 && name.AbsoluteEpisodes.Count == 0) return new EpisodeMatch([]);

        var seasons = (await tmdb.GetTvShowAsync(showId, ct: ct)).Seasons.Where(s => s.EpisodeCount > 0).ToList();
        if (name is { Season: { } season, Episodes.Count: > 0 }) return await FindAsync(showId, seasons, season, name.Episodes, ct);

        // Ohne Staffel: Bei nur einer Staffel ist die Sache klar, sonst könnte durchgezählt sein
        var numbers = name.Episodes.Count > 0 ? name.Episodes : name.AbsoluteEpisodes;
        var regular = seasons.Where(s => s.SeasonNumber > 0).ToList();
        return regular.Count == 1
            ? await FindAsync(showId, seasons, regular[0].SeasonNumber, numbers, ct)
            : await FindAbsoluteAsync(showId, regular, numbers, ct);
    }

    public async Task<IReadOnlyList<EpisodeInfo>> GetSeasonAsync(int showId, int season, CancellationToken ct = default) =>
        (await tmdb.GetSeasonEpisodesAsync(showId, season, ct: ct))
        .Select(e => new EpisodeInfo(season, e.EpisodeNumber, e.Title, e.HasRealTitle, e.Runtime, e.AirDate))
        .ToList();

    private async Task<EpisodeMatch> FindAsync(int showId, List<TmdbSeasonItem> seasons, int season, IReadOnlyList<int> numbers, CancellationToken ct)
    {
        if (seasons.All(s => s.SeasonNumber != season)) return Open($"Staffel {season} gibt es bei TMDb nicht.");

        var available = await GetSeasonAsync(showId, season, ct);
        var found = numbers.Select(n => available.FirstOrDefault(e => e.Number == n)).OfType<EpisodeInfo>().ToList();
        return found.Count == numbers.Count
            ? new EpisodeMatch(found)
            : Open($"Folge {numbers.First(n => available.All(e => e.Number != n))} gibt es bei TMDb in Staffel {season} nicht ({available.Count} Folgen).");
    }

    private async Task<EpisodeMatch> FindAbsoluteAsync(int showId, List<TmdbSeasonItem> seasons, IReadOnlyList<int> numbers, CancellationToken ct)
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
                    var available = await GetSeasonAsync(showId, season.SeasonNumber, ct);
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
