namespace MediaTaqqer.Core.Naming;

/// <summary>
/// Vorlagen für die Bibliothek nach den Regeln von Jellyfin. Der Dateiname eines Films beginnt mit dem Namen seines
/// Ordners, sonst erkennt Jellyfin mehrere Versionen nicht als denselben Film.
/// </summary>
public sealed record LibraryNamingSettings
{
    public const string DefaultMovie = "{Titel} ({Jahr}) [tmdbid-{TmdbId}]";
    public const string DefaultShowFolder = "{Serie} ({Jahr}) [tmdbid-{TmdbId}]";
    public const string DefaultSeasonFolder = "Season {Staffel:00}";
    public const string DefaultEpisode = "{Serie} S{Staffel:00}E{Folge:00} {Titel}";

    /// <summary>Gilt für den Ordner und den Anfang des Dateinamens.</summary>
    public string Movie { get; set; } = DefaultMovie;
    public string ShowFolder { get; set; } = DefaultShowFolder;
    public string SeasonFolder { get; set; } = DefaultSeasonFolder;
    public string Episode { get; set; } = DefaultEpisode;
}
