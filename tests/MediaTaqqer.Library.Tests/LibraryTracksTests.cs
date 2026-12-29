using System.Text.Json;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.MediaTools;

namespace MediaTaqqer.Library.Tests;

public sealed class LibraryTracksTests : IDisposable
{
    private readonly ImportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private async Task<CatalogEntry> AddShowAsync(params (string File, string[] Tracks)[] files)
    {
        foreach (var (file, tracks) in files)
        {
            _fixture.Temp.CreateFile($"serien/Haus des Geldes (2017)/Season 01/{file}", file);
            _fixture.SetTracks(file, tracks);
        }

        await _fixture.Scanner.ScanAsync();
        return Assert.Single(_fixture.Catalog.GetEntries());
    }

    private async Task<List<string>> CheckAsync(CatalogEntry entry) =>
        _fixture.Tracks.Check(entry, await _fixture.Tracks.GetProfilesAsync()).SelectMany(r => r.Violations).Select(v => v.Description).ToList();

    [Fact]
    public async Task GermanProfile_AcceptsGermanAndOriginalOnly()
    {
        var entry = await AddShowAsync(("S01E01.mkv", ["audio:ger*", "audio:spa", "sub:ger"]), ("S01E02.mkv", ["audio:ger*", "audio:fre", "sub:ita", "audio:und"]));

        var violations = await CheckAsync(entry);

        Assert.Equal(2, violations.Count);
        Assert.Contains(violations, v => v.Contains("Französisch, Italienisch"));
        Assert.Contains(violations, v => v.Contains("keine Sprache"));
    }

    [Fact]
    public async Task ProfilePerTitle_SurvivesARebuild()
    {
        var entry = await AddShowAsync(("S01E01.mkv", ["audio:ger*", "audio:spa", "sub:ger*"]));
        _fixture.Catalog.SetTitleProfile(MediaKind.Show, 2, CompliancePreset.Anime);

        Assert.Contains("Deutsch statt Spanisch", Assert.Single(await CheckAsync(entry)));

        _fixture.Catalog.Clear();
        await _fixture.Scanner.ScanAsync();
        Assert.Single(await CheckAsync(Assert.Single(_fixture.Catalog.GetEntries())));

        _fixture.Catalog.SetTitleProfile(MediaKind.Show, 2, null);
        Assert.DoesNotContain(await CheckAsync(entry), v => v.Contains("statt"));
    }

    [Fact]
    public async Task SavedPresets_AreProfiles()
    {
        await _fixture.Compliance.SavePresetToDirectoryAsync(new CompliancePreset { Name = "Englisch", Rules = [new ComplianceRule { Type = ComplianceRuleType.DefaultAudio, Language = "eng" }] });
        await _fixture.ConfigureAsync(s => s.ShowProfile = "Englisch");
        var entry = await AddShowAsync(("S01E01.mkv", ["audio:ger*", "audio:eng"]));

        Assert.Contains("Deutsch statt Englisch", Assert.Single(await CheckAsync(entry)));

        // Gibt es das eingestellte Profil nicht mehr, gilt das mitgelieferte
        await _fixture.ConfigureAsync(s => s.ShowProfile = "gelöscht");
        Assert.Contains("Englisch", Assert.Single(await CheckAsync(entry)));
    }

    [Fact]
    public async Task ProfileOfTheCategory_FollowsTheFolderOfTheTitle()
    {
        await _fixture.ConfigureAsync(s => s.Categories =
        [
            new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("anime") }], Profile = CompliancePreset.Anime },
            new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("serien") }], IsDefault = true }
        ]);
        var profiles = await _fixture.Tracks.GetProfilesAsync();
        CatalogTitle Title(string path, MediaKind kind = MediaKind.Show) => new() { Kind = kind, Path = _fixture.Temp.Combine(path.Split('/')), Title = "x" };

        Assert.Equal(CompliancePreset.Anime, profiles.GetDefaultName(Title("anime/Dark")));
        Assert.Equal(CompliancePreset.Anime, profiles.Get(Title("anime/Dark")).Name);
        Assert.Equal(CompliancePreset.German, profiles.GetDefaultName(Title("serien/Dark"))); // ohne Angabe das mitgelieferte

        // Seit dem Einlesen geändert: Der Ordner gehört zu keiner Kategorie oder zu einer der anderen Art
        Assert.Equal(CompliancePreset.German, profiles.GetDefaultName(Title("weg/Dark")));
        Assert.Equal(CompliancePreset.German, profiles.GetDefaultName(Title("anime/Dune", MediaKind.Movie)));
    }

    /// <summary>Dieselbe Datei in zwei Kategorien derselben Art: Was falsch ist und was die Korrektur ändert, sagt das Profil der Kategorie.</summary>
    [Fact]
    public async Task Fix_FollowsTheProfileOfEachCategory()
    {
        await _fixture.ConfigureAsync(s => s.Categories =
        [
            new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("serien") }], IsDefault = true },
            new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("anime") }], Profile = CompliancePreset.Anime }
        ]);
        _fixture.SetTracks("S01E01.mkv", "audio:spa*", "audio:ger", "sub:ger");
        foreach (var folder in new[] { "serien", "anime" }) _fixture.Temp.CreateFile($"{folder}/Haus des Geldes (2017)/Season 01/S01E01.mkv", folder);
        await _fixture.Scanner.ScanAsync();
        var entries = _fixture.Catalog.GetEntries();
        var tracks = entries[0].Files[0].Details!.Tracks;
        _fixture.Processes.Handler = (_, args) => new ProcessResult(0, args[0] == "-J" ? Describe(tracks) : string.Empty, string.Empty);

        var result = await _fixture.Tracks.FixAsync(entries.Select(e => e.Title.Id).ToList());

        Assert.Equal(2, result.SuccessCount);
        var edits = _fixture.Processes.Calls.Where(c => c.FileName.Contains("mkvpropedit"))
            .ToDictionary(c => Path.GetRelativePath(_fixture.Temp.Path, c.Arguments[0]).Split(Path.DirectorySeparatorChar)[0], c => string.Join(' ', c.Arguments.Skip(1)));
        Assert.Contains("track:=101 --set flag-default=1", edits["serien"]); // deutscher Ton
        Assert.DoesNotContain("track:=102", edits["serien"]);
        Assert.Contains("track:=102 --set flag-default=1", edits["anime"]); // deutsche Untertitel, der Ton bleibt
        Assert.DoesNotContain("track:=101", edits["anime"]);
    }

    [Fact]
    public async Task Fix_ChangesOnlyMatroska()
    {
        var entry = await AddShowAsync(("S01E01.mkv", ["audio:spa*", "audio:ger"]), ("S01E02.mp4", ["audio:spa*", "audio:ger"]));
        _fixture.Processes.Handler = (_, args) => new ProcessResult(0, args[0] == "-J" ? Describe(entry.Files[0].Details!.Tracks) : string.Empty, string.Empty);

        var result = await _fixture.Tracks.FixAsync([entry.Title.Id]);

        Assert.Equal(1, result.SuccessCount);
        var edit = Assert.Single(_fixture.Processes.Calls, c => c.FileName.Contains("mkvpropedit"));
        Assert.EndsWith("S01E01.mkv", edit.Arguments[0]);
        Assert.Equal("Spuren korrigieren: Haus des Geldes (2017)", _fixture.History.LatestUndoable!.Description);
    }

    private static string Describe(IEnumerable<MkvTrack> tracks) => JsonSerializer.Serialize(new
    {
        tracks = tracks.Select(t => new { id = t.Id, type = t.Type == TrackType.Audio ? "audio" : "subtitles", codec = "AAC", properties = new { language = t.Language, default_track = t.IsDefault, uid = t.Uid } })
    });

    [Fact]
    public async Task UnnamedTracks_AreGroupedBySeasonAndPosition()
    {
        var entry = await AddShowAsync(
            ("S01E01.mkv", ["audio:und", "audio:spa", "sub:und"]), ("S01E02.mkv", ["audio:und", "audio:und"]), ("S01E03.mp4", ["audio:und"]));
        _fixture.Processes.Handler = (_, args) => new ProcessResult(0, args[0] == "-J" ? Describe(entry.Files.First(f => f.Path == args[1]).Details!.Tracks) : string.Empty, string.Empty);

        var groups = LibraryTracks.FindUnnamed(entry.Files);

        Assert.Equal([(TrackType.Audio, 1, 2), (TrackType.Audio, 2, 1), (TrackType.Subtitles, 1, 1)], groups.Select(g => (g.Type, g.Position, g.Items.Count)));

        var result = await _fixture.Tracks.SetLanguagesAsync(entry, [(groups[0], "de")]);
        Assert.Equal((2, 0), (result.SuccessCount, result.Errors.Count));
        Assert.All(_fixture.Processes.Calls.Where(c => c.FileName.Contains("mkvpropedit")), c => Assert.Equal(["--edit", "track:=100", "--set", "language=de"], c.Arguments.Skip(1)));
    }

    [Fact]
    public async Task Duplicates_BetterFileIsRecommendedAndTheOtherDiscarded()
    {
        var entry = await AddShowAsync(("a.S01E01.2160p.mkv", ["audio:spa*"]), ("b.S01E01.1080p.mkv", ["audio:ger*"]), ("c.S01E02.1080p.mkv", ["audio:ger*"]), ("c.S01E02.2160p.mkv", ["audio:ger*"]));
        _fixture.Temp.CreateFile("serien/Haus des Geldes (2017)/Season 01/c.S01E02.1080p.de.srt", "x");

        var advice = LibraryReports.GetDuplicates(entry).Select(d => DuplicateAdvisor.GetAdvice(d, "de")).ToList();

        // Deutscher Ton schlägt die höhere Auflösung
        Assert.Equal(("b.S01E01.1080p.mkv", "Ton auf Deutsch"), (advice[0].Keep!.FileName, advice[0].Reason));
        Assert.Equal(("c.S01E02.2160p.mkv", "höhere Auflösung"), (advice[1].Keep!.FileName, advice[1].Reason));

        var result = await _fixture.Duplicates.DiscardAsync(entry, advice[1].Discard);

        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(["c.S01E02.1080p.de.srt", "c.S01E02.1080p.mkv"], _fixture.Discarded);
        Assert.Equal(3, Assert.Single(_fixture.Catalog.GetEntries()).Files.Count);
        Assert.Empty((await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id)).Errors);
        Assert.Empty(_fixture.Discarded);
    }

    [Fact]
    public async Task Duplicates_WithoutClearWinner_GetNoRecommendation()
    {
        var entry = await AddShowAsync(
            ("a.S01E01.mkv", ["audio:ger*"]), ("b.S01E01.mkv", ["audio:ger*"]),
            ("a.S01E02-E03.1080p.mkv", ["audio:ger*"]), ("b.S01E02.2160p.mkv", ["audio:ger*"]));

        var advice = LibraryReports.GetDuplicates(entry).Select(d => DuplicateAdvisor.GetAdvice(d, "de")).ToList();

        Assert.All(advice, a => Assert.Null(a.Keep));
        Assert.Contains("gleichwertig", advice[0].Reason);
        Assert.Contains("weitere Folgen", advice[1].Reason);
    }
}
