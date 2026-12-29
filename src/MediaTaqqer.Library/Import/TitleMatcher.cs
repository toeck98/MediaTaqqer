using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Parsing;
using MediaTaqqer.Library.Online;

namespace MediaTaqqer.Library.Import;

/// <param name="Issue"><c>null</c>, wenn der Titel sicher ist.</param>
public sealed record TitleMatch(TitleInfo? Title, ImportIssue? Issue);

/// <summary>Findet zu einem gelesenen Namen die Serie oder den Film bei TMDb und sagt, wie sicher das ist.</summary>
public sealed class TitleMatcher(TMDbService tmdb, ImportDecisions decisions)
{
    /// <summary>So viele Suchtreffer werden mit allen ihren Titeln geladen, wenn der angezeigte nicht passt.</summary>
    private const int MaxDetailedCandidates = 3;

    private sealed record Candidate(int Id, string Title, string OriginalTitle, int? Year, double Popularity);

    /// <exception cref="TmdbException">TMDb ist nicht erreichbar oder lehnt den API-Key ab.</exception>
    public Task<TitleMatch> MatchAsync(ReleaseName name, CancellationToken ct = default) =>
        MatchAsync(name, name.IsEpisode ? MediaKind.Show : MediaKind.Movie, ct);

    /// <inheritdoc cref="MatchAsync(ReleaseName, CancellationToken)"/>
    /// <param name="language">Sprache der Titel, <c>null</c> heißt die eingestellte.</param>
    public async Task<TitleMatch> MatchAsync(ReleaseName name, MediaKind kind, CancellationToken ct = default, string? language = null)
    {
        ImportIssue? unknownId = null;
        try
        {
            if (await FindByIdAsync(name, kind, language, ct) is { } byId) return new TitleMatch(byId, null);
            if (decisions.Find(kind, name) is { } remembered) return new TitleMatch(await GetTitleAsync(kind, remembered, ct, language), null);
        }
        catch (TmdbException ex) when (ex.IsNotFound)
        {
            // Tippfehler in der ID oder bei TMDb gelöscht: Der Titel hilft noch weiter
            unknownId = new ImportIssue(ImportLevel.Check, "Die ID zu diesem Namen gibt es bei TMDb nicht, gesucht wurde nach dem Titel.");
        }

        if (name.Title.Length == 0) return new TitleMatch(null, new ImportIssue(ImportLevel.Open, "Im Namen steht kein Titel."));

        var match = await SearchAsync(name, kind, language, ct);
        return match with { Issue = match.Issue ?? unknownId };
    }

    /// <inheritdoc cref="MatchAsync(ReleaseName, MediaKind, CancellationToken, string?)"/>
    public async Task<TitleInfo> GetTitleAsync(MediaKind kind, int tmdbId, CancellationToken ct = default, string? language = null)
    {
        TmdbTitleDetails details = kind == MediaKind.Show ? await tmdb.GetTvShowAsync(tmdbId, language, ct) : await tmdb.GetMovieAsync(tmdbId, language, ct);
        return new TitleInfo
        {
            Kind = kind,
            TmdbId = tmdbId,
            Title = details.Title,
            Language = details.Language,
            OriginalTitle = details.OriginalTitle,
            OtherTitles = details.AlternativeTitles,
            OriginalLanguage = details.OriginalLanguage,
            Genres = details.Genres,
            Year = details.Year,
            ImdbId = details.ImdbId,
            TvdbId = (details as TmdbShowDetails)?.TvdbId,
            Runtime = (details as TmdbMovieDetails)?.Runtime,
            PosterUrl = details.PosterUrl
        };
    }

    private async Task<TitleInfo?> FindByIdAsync(ReleaseName name, MediaKind kind, string? language, CancellationToken ct)
    {
        if (name.TmdbId is { } tmdbId) return await GetTitleAsync(kind, tmdbId, ct, language);

        var found = name switch
        {
            { ImdbId: { } imdb } => await tmdb.FindAsync(ExternalIdSource.Imdb, imdb, ct),
            { TvdbId: { } tvdb } => await tmdb.FindAsync(ExternalIdSource.Tvdb, tvdb.ToString(), ct),
            _ => null
        };
        var id = kind == MediaKind.Show ? found?.ShowId : found?.MovieId;
        return id == null ? null : await GetTitleAsync(kind, id.Value, ct, language);
    }

    private async Task<TitleMatch> SearchAsync(ReleaseName name, MediaKind kind, string? language, CancellationToken ct)
    {
        TitleMatch? best = null;
        foreach (var reading in name.TitleVariants.Prepend(name.Title).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var match = await SearchAsync(reading, name.Year, kind, language, ct);
            if (match.Issue == null) return match;
            if (best == null || match.Issue.Level < best.Issue!.Level) best = match;
        }

        return best!;
    }

    private async Task<TitleMatch> SearchAsync(string title, int? year, MediaKind kind, string? language, CancellationToken ct)
    {
        var match = await JudgeAsync(await QueryAsync(title, year, kind, language, ct), title, year, kind, language, ct);
        if (match.Title != null || year == null) return match;

        // Das Jahr im Namen kann um eins danebenliegen oder zu einer anderen Fassung gehören
        return await JudgeAsync(await QueryAsync(title, null, kind, language, ct), title, year, kind, language, ct);
    }

    private async Task<TitleMatch> JudgeAsync(List<Candidate> candidates, string title, int? year, MediaKind kind, string? language, CancellationToken ct)
    {
        if (candidates.Count == 0) return new TitleMatch(null, new ImportIssue(ImportLevel.Open, $"TMDb findet nichts zu „{title}“."));

        var exact = candidates.Where(c => TitleComparer.AreEqual(title, c.Title) || TitleComparer.AreEqual(title, c.OriginalTitle)).ToList();
        if (exact.Count == 0) exact = await FindByOtherTitlesAsync(title, candidates, kind, language, ct);

        if (exact.Count > 0) return await JudgeExactAsync(exact, year, kind, language, ct);

        var similar = candidates
            .Select(c => (Candidate: c, Similarity: Math.Max(TitleComparer.GetSimilarity(title, c.Title), TitleComparer.GetSimilarity(title, c.OriginalTitle))))
            .OrderByDescending(c => c.Similarity).ThenByDescending(c => c.Candidate.Popularity)
            .First();
        return similar.Similarity >= TitleComparer.SimilarityThreshold
            ? new TitleMatch(await GetTitleAsync(kind, similar.Candidate.Id, ct, language), new ImportIssue(ImportLevel.Check, $"Der Titel ist nur ähnlich: „{title}“."))
            : new TitleMatch(null, new ImportIssue(ImportLevel.Open, $"TMDb findet keinen passenden Titel zu „{title}“."));
    }

    private async Task<TitleMatch> JudgeExactAsync(List<Candidate> exact, int? year, MediaKind kind, string? language, CancellationToken ct)
    {
        var sameYear = year == null ? exact : exact.Where(c => c.Year == year).ToList();
        if (sameYear.Count == 0)
        {
            var nearest = exact.OrderBy(c => c.Year is { } y ? Math.Abs(y - year!.Value) : int.MaxValue).ThenByDescending(c => c.Popularity).First();
            return new TitleMatch(await GetTitleAsync(kind, nearest.Id, ct, language),
                new ImportIssue(ImportLevel.Check, $"Das Jahr weicht ab: {year} im Namen, {nearest.Year?.ToString() ?? "unbekannt"} bei TMDb."));
        }

        var chosen = sameYear.MaxBy(c => c.Popularity)!;
        var title = await GetTitleAsync(kind, chosen.Id, ct, language);
        if (sameYear.Count > 1)
        {
            return new TitleMatch(title, new ImportIssue(ImportLevel.Check, $"{sameYear.Count} Titel heißen so, vorgeschlagen ist der bekannteste."));
        }

        // Filme ohne Jahr sind zu oft Neuverfilmungen, Serien heißen selten gleich
        return new TitleMatch(title, year == null && kind == MediaKind.Movie ? new ImportIssue(ImportLevel.Check, "Im Namen fehlt das Jahr.") : null);
    }

    private async Task<List<Candidate>> FindByOtherTitlesAsync(string title, List<Candidate> candidates, MediaKind kind, string? language, CancellationToken ct)
    {
        var matches = new List<Candidate>();
        foreach (var candidate in candidates.Take(MaxDetailedCandidates))
        {
            var details = await GetTitleAsync(kind, candidate.Id, ct, language);
            if (details.AllTitles.Any(t => TitleComparer.AreEqual(title, t))) matches.Add(candidate);
        }

        return matches;
    }

    private async Task<List<Candidate>> QueryAsync(string title, int? year, MediaKind kind, string? language, CancellationToken ct) => kind == MediaKind.Show
        ? (await tmdb.SearchTvShowsAsync(title, language, year, ct)).Select(s => new Candidate(s.Id, s.Name, s.OriginalName, s.FirstAirDate?.Year, s.Popularity)).ToList()
        : (await tmdb.SearchMoviesAsync(title, language, year, ct)).Select(m => new Candidate(m.Id, m.Title, m.OriginalTitle, m.ReleaseDate?.Year, m.Popularity)).ToList();
}
