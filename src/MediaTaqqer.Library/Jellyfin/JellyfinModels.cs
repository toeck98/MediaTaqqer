namespace MediaTaqqer.Library.Jellyfin;

public sealed record JellyfinServerInfo(string? ServerName, string? Version);

/// <summary>Eine Bibliothek in Jellyfin mit ihren Ordnern.</summary>
/// <param name="CollectionType">„movies“, „tvshows“ oder <c>null</c> bei gemischten.</param>
public sealed record JellyfinFolder(string Name, string? CollectionType, IReadOnlyList<string> Locations);

public enum JellyfinItemType
{
    Movie,
    Series,
    Episode
}

/// <summary>Ein Film, eine Serie oder eine Folge, wie Jellyfin sie erkannt hat.</summary>
public sealed record JellyfinItem
{
    public required string Id { get; init; }
    public required JellyfinItemType Type { get; init; }
    public string Name { get; init; } = string.Empty;
    public int? TmdbId { get; init; }
    public string? SeriesId { get; init; }
    public string? SeriesName { get; init; }
    public int? Season { get; init; }
    public int? Episode { get; init; }

    /// <summary>Letzte Folge einer Datei mit mehreren Folgen.</summary>
    public int? LastEpisode { get; init; }

    /// <summary>Ordner der Serie oder alle Dateien, denn Jellyfin fasst mehrere Fassungen zu einem Eintrag zusammen.</summary>
    public required IReadOnlyList<string> Paths { get; init; }
}
