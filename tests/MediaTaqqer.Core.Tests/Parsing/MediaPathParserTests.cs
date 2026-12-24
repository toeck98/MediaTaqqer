using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Tests.Parsing;

public class MediaPathParserTests
{
    /// <summary>Pfad ab dem Eingangsordner, mit „/“ getrennt.</summary>
    private static ParsedMediaPath Parse(string path)
    {
        var parts = path.Split('/');
        return MediaPathParser.Parse(parts[^1], parts[..^1].Reverse());
    }

    [Theory]
    [InlineData("Dark/Staffel 1/03 - Gestern und Heute.mkv", "Dark", 1, "3", "Gestern und Heute")]
    [InlineData("Dark/Season 01/03.mkv", "Dark", 1, "3", null)]
    [InlineData("Dark (2017)/Season 01/03. Gestern und Heute.mkv", "Dark", 1, "3", "Gestern und Heute")]
    [InlineData("Dark/Staffel 2/Folge 5.mkv", "Dark", 2, "5", null)]
    [InlineData("Dark/Staffel 2/Dark - 05.mkv", "Dark", 2, "5", null)]
    [InlineData("Dark/Staffel 2/01-02 - Doppelfolge.mkv", "Dark", 2, "1,2", "Doppelfolge")]
    [InlineData("Dark/Specials/01 - Making of.mkv", "Dark", 0, "1", "Making of")]
    [InlineData("Dark - Staffel 1/S01E03.mkv", "Dark", 1, "3", null)]
    [InlineData("Dark.S01.German.DL.1080p.WEB.x264-GRP/Dark.S01E03.German.DL.1080p.WEB.x264-GRP.mkv", "Dark", 1, "3", null)]
    [InlineData("Dark.S01E03.German.DL.1080p.WEB.x264-GRP/grp-drk.s01e03.1080p.mkv", "Dark", 1, "3", null)]
    [InlineData("Dark.S01E03.German.DL.1080p.WEB.x264-GRP/a8f3c2.mkv", "Dark", 1, "3", null)]
    public void Folders_FillInTitleAndSeason(string path, string title, int season, string episodes, string? episodeTitle)
    {
        var (name, conflicts) = Parse(path);

        // Ein nichtssagender Dateiname bleibt als Titel stehen, der Ordner ist dann eine weitere Lesart
        Assert.Contains(title, name.TitleVariants.Append(name.Title));
        Assert.Equal(season, name.Season);
        Assert.Equal(episodes, string.Join(',', name.Episodes));
        Assert.Equal(episodeTitle, name.EpisodeTitle);
        Assert.Empty(name.AbsoluteEpisodes);
        Assert.Empty(conflicts);
    }

    [Fact]
    public void ReleaseFolder_ProvidesTitleAndDetails()
    {
        var name = Parse("Inception.2010.German.DL.2160p.UHD.BluRay.HDR.x265-GRP/grp-incept.mkv").Name;

        Assert.Equal("Inception", name.Title);
        Assert.Equal(2010, name.Year);
        Assert.Equal(2160, name.Resolution);
        Assert.Equal(VideoSource.BluRay, name.Source);
        Assert.Equal(HdrFormats.Hdr10, name.Hdr);
        Assert.Equal(["de"], name.Languages);
        Assert.True(name.IncludesOriginalLanguage);
        Assert.Equal("GRP", name.Group);
    }

    [Theory]
    [InlineData("Staffel 2/Dark S01E03.mkv", "Staffel")]
    [InlineData("Dark.S01E04.German.1080p.WEB.x264-GRP/Dark.S01E03.mkv", "Folge")]
    [InlineData("Dune (1984)/Dune (2021).mkv", "Jahr")]
    public void Contradictions_AreReportedAndTheFileWins(string path, string expected)
    {
        var (name, conflicts) = Parse(path);

        Assert.Contains(expected, Assert.Single(conflicts));
        Assert.True(name.Year is null or 2021);
        Assert.True(name.Season is null or 1);
    }

    [Theory]
    [InlineData("Inception (2010)/Sample/inception.mkv", true, false)]
    [InlineData("Inception (2010)/Extras/Interview.mkv", false, true)]
    [InlineData("Inception (2010)/Inception (2010).mkv", false, false)]
    public void SamplesAndExtras_AreRecognizedByFolder(string path, bool isSample, bool isExtra)
    {
        var name = Parse(path).Name;

        Assert.Equal(isSample, name.IsSample);
        Assert.Equal(isExtra, name.IsExtra);
    }

    [Fact]
    public void LeadingNumberWithoutSeasonFolder_IsNotAnEpisode()
    {
        var name = Parse("Filme/300 - Der Film.mkv").Name;

        Assert.Empty(name.Episodes);
        Assert.Null(name.Season);
    }

    [Fact]
    public void Id_IsTakenFromTheFolder() => Assert.Equal(70523, Parse("Dark (2017) [tmdbid-70523]/Season 01/Dark S01E01.mkv").Name.TmdbId);
}
