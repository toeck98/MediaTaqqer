using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

public class TMDbServiceTests
{
    [Fact]
    public void HasApiKey_ReturnsFalse_WhenKeyIsEmpty()
    {
        // Eigene, leere settings.json: unabhängig von den echten Einstellungen des Entwicklers (%APPDATA%)
        using var temp = new TempDirectory();
        var settingsService = new SettingsService(temp.Combine("settings.json"));
        var tmdbService = new TMDbService(settingsService, new StubHttpClientFactory());

        // Standardmäßig ist kein API Key hinterlegt
        Assert.False(tmdbService.HasApiKey);
    }

    [Fact]
    public void TmdbEpisodeItem_ToEpisode_MapsCorrectly()
    {
        var item = new TmdbEpisodeItem
        {
            EpisodeNumber = 5,
            SeasonNumber = 2,
            Title = "Gray Matter",
            VoteAverage = 8.5
        };

        var episode = item.ToEpisode();

        Assert.Equal(5, episode.EpisodeNumber);
        Assert.Equal(2, episode.SeasonNumber);
        Assert.Equal("Gray Matter", episode.Title);
        Assert.Equal(EpisodeSource.Tmdb, episode.Source);
    }

    [Fact]
    public void TmdbShowItem_DisplayTitle_IncludesYearWhenAvailable()
    {
        var show = new TmdbShowItem
        {
            Id = 123,
            Name = "Breaking Bad",
            FirstAirDate = new DateTime(2008, 1, 20)
        };

        Assert.Equal("Breaking Bad (2008)", show.DisplayTitle);
    }
}

