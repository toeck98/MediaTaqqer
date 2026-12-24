namespace MediaTaqqer.Core.Media;

public enum EpisodeSource
{
    Manual,
    Wunschliste,
    Tmdb
}

public class Episode
{
    public int EpisodeNumber { get; set; }
    public int? SecondEpisodeNumber { get; set; }
    public int? SeasonNumber { get; set; }
    public string Title { get; set; } = string.Empty;
    public EpisodeSource Source { get; set; } = EpisodeSource.Manual;

    public bool IsDoubleEpisode => SecondEpisodeNumber.HasValue && SecondEpisodeNumber.Value > EpisodeNumber;

    public string FormattedEpisodeNumber(int padding = 2)
    {
        var padFormat = new string('0', padding);
        if (IsDoubleEpisode)
        {
            return $"{EpisodeNumber.ToString(padFormat)}-{SecondEpisodeNumber!.Value.ToString(padFormat)}";
        }
        return EpisodeNumber.ToString(padFormat);
    }

    public string DisplayName => $"{FormattedEpisodeNumber()}. {Title}";
}
