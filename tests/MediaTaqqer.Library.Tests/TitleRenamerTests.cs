using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Catalog;

namespace MediaTaqqer.Library.Tests;

public sealed class TitleRenamerTests : IDisposable
{
    private readonly ImportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private void Add(params string[] paths)
    {
        foreach (var path in paths) _fixture.Temp.CreateFile(path, path);
    }

    private async Task<TitleRenamePlan> PlanSingleAsync()
    {
        await _fixture.Scanner.ScanAsync();
        return await _fixture.Renamer.PlanAsync(Assert.Single(_fixture.Catalog.GetEntries()));
    }

    private async Task<TitleRenameResult> RenameAsync() => await _fixture.Renamer.ExecuteAsync([await PlanSingleAsync()]);

    [Fact]
    public async Task Show_GetsTheTemplateNames_AndCanBeUndone()
    {
        Add("serien/dark/Staffel 1/dark.s01e01.mkv", "serien/dark/Staffel 1/dark.s01e01.de.srt", "serien/dark/Staffel 1/poster.jpg",
            "serien/dark/dark.s02e01.mkv", "serien/dark/tvshow.nfo");
        var before = _fixture.FilesIn("serien");

        var result = await RenameAsync();

        Assert.Empty(result.Errors);
        var after = _fixture.FilesIn("serien");
        var folder = after[0].Split('/')[0];
        Assert.StartsWith("Dark (2017)", folder);
        Assert.Equal(5, after.Count);
        Assert.Contains(after, f => f.StartsWith($"{folder}/Season 01/Dark") && f.EndsWith("S01E01 Titel 1.mkv"));
        Assert.Contains(after, f => f.StartsWith($"{folder}/Season 01/Dark") && f.EndsWith("S01E01 Titel 1.de.srt"));
        Assert.Contains($"{folder}/Season 01/poster.jpg", after);
        Assert.Contains(after, f => f.StartsWith($"{folder}/Season 02/Dark"));
        Assert.Equal(2, Assert.Single(_fixture.Catalog.GetEntries()).Files.Count);

        Assert.False((await PlanSingleAsync()).HasChanges);

        var undo = await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id);
        Assert.Empty(undo.Errors);
        Assert.Equal(before, _fixture.FilesIn("serien"));
    }

    /// <summary>Auch wenn beide danach gleich heißen, bleibt jeder Titel unter dem Ordner seiner Kategorie.</summary>
    [Fact]
    public async Task Rename_KeepsEachTitleInItsCategory()
    {
        await _fixture.ConfigureAsync(s => s.Categories =
        [
            new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show, IsDefault = true, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("serien") }] },
            new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("anime") }] }
        ]);
        Add("serien/dark.2017/Staffel 1/S01E01.mkv", "anime/dark.2017/Staffel 1/S01E02.mkv");
        await _fixture.Scanner.ScanAsync();
        var plans = new List<TitleRenamePlan>();
        foreach (var entry in _fixture.Catalog.GetEntries()) plans.Add(await _fixture.Renamer.PlanAsync(entry));

        Assert.Empty((await _fixture.Renamer.ExecuteAsync(plans)).Errors);

        Assert.Equal(["Dark (2017) [tmdbid-1]/Season 01/Dark S01E01 Titel 1.mkv"], _fixture.FilesIn("serien"));
        Assert.Equal(["Dark (2017) [tmdbid-1]/Season 01/Dark S01E02 Titel 2.mkv"], _fixture.FilesIn("anime"));
    }

    [Fact]
    public async Task Rename_UsesTheTemplatesOfTheCategory()
    {
        await _fixture.ConfigureAsync(s => s.Categories =
        [
            new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show, IsDefault = true, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("serien") }] },
            new LibraryCategory
            {
                Id = "anime", Name = "Anime", Kind = MediaKind.Show, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("anime") }],
                Naming = new LibraryNamingSettings { ShowFolder = "{Serie} [{TmdbId}]", SeasonFolder = "Staffel {Staffel}", Episode = "{Staffel}x{Folge:00} {Titel}" }
            }
        ]);
        Add("serien/dark.2017/Staffel 1/S01E01.mkv", "anime/dark.2017/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        var plans = new List<TitleRenamePlan>();
        foreach (var entry in _fixture.Catalog.GetEntries()) plans.Add(await _fixture.Renamer.PlanAsync(entry));

        Assert.Empty((await _fixture.Renamer.ExecuteAsync(plans)).Errors);

        Assert.Equal(["Dark (2017) [tmdbid-1]/Season 01/Dark S01E01 Titel 1.mkv"], _fixture.FilesIn("serien"));
        Assert.Equal(["Dark [1]/Staffel 1/1x01 Titel 1.mkv"], _fixture.FilesIn("anime"));
    }

    [Fact]
    public async Task Rename_ReadsNoFileAndKeepsTheManualMatch()
    {
        Add("serien/Büroserie/Staffel 1/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        await _fixture.Scanner.AssignAsync(Assert.Single(_fixture.Catalog.GetTitles()), 4);
        _fixture.TakeReads();

        await RenameAsync();

        Assert.Empty(_fixture.TakeReads());
        var title = Assert.Single(_fixture.Catalog.GetTitles());
        Assert.Equal((4, TitleMatchState.Manual), (title.TmdbId, title.MatchState));
        Assert.StartsWith("The Office (2001)", Path.GetFileName(title.Path));
        Assert.Equal(4, _fixture.Catalog.FindManualMatch(title.Path, title.Kind));
    }

    [Fact]
    public async Task Movie_FilesStartWithTheFolderName()
    {
        Add("filme/inception.2010/inception.1080p.mkv", "filme/inception.2010/inception.2160p.mkv", "filme/inception.2010/inception.2160p.de.srt");

        Assert.Empty((await RenameAsync()).Errors);

        var files = _fixture.FilesIn("filme");
        var folder = files[0].Split('/')[0];
        Assert.StartsWith("Inception (2010)", folder);
        Assert.Equal([$"{folder}/{folder} - 1080p.mkv", $"{folder}/{folder} - 2160p.de.srt", $"{folder}/{folder} - 2160p.mkv"], files);
    }

    [Fact]
    public async Task LooseMovie_GetsItsOwnFolder()
    {
        Add("filme/Dune.2021.German.1080p.WEB.x264-GRP.mkv");

        Assert.Empty((await RenameAsync()).Errors);

        var file = Assert.Single(_fixture.FilesIn("filme"));
        Assert.StartsWith("Dune (2021)", file);
        Assert.Equal(Path.GetFileNameWithoutExtension(file), file.Split('/')[0]);
        Assert.False(Assert.Single(_fixture.Catalog.GetTitles()).IsLooseFile);
    }

    [Fact]
    public async Task DuplicatesAndUnknownEpisodes_AreLeftAlone()
    {
        Add("serien/Dark (2017)/Staffel 1/a.s01e01.mkv", "serien/Dark (2017)/Staffel 1/b.s01e01.mp4",
            "serien/Dark (2017)/Staffel 1/c.s01e55.mkv", "serien/Dark (2017)/Staffel 1/d.s01e02.mkv");

        var plan = await PlanSingleAsync();
        await _fixture.Renamer.ExecuteAsync([plan]);

        Assert.Equal(3, plan.Problems.Count);
        var names = _fixture.FilesIn("serien").Select(f => f.Split('/')[^1]).ToList();
        Assert.Contains("a.s01e01.mkv", names);
        Assert.Contains("b.s01e01.mp4", names);
        Assert.Contains("c.s01e55.mkv", names);
        Assert.DoesNotContain("d.s01e02.mkv", names);
    }

    [Fact]
    public async Task OccupiedFolder_IsNeverMerged()
    {
        Add("filme/inception.2010/inception.mkv");
        await _fixture.Scanner.ScanAsync();
        var entry = Assert.Single(_fixture.Catalog.GetEntries());
        var wanted = (await _fixture.Renamer.PlanAsync(entry)).TitleFolder!.To;
        Directory.CreateDirectory(wanted);

        var plan = await _fixture.Renamer.PlanAsync(entry);

        Assert.Null(plan.TitleFolder);
        Assert.Single(plan.Problems);
    }

    [Fact]
    public async Task EarlierOperation_WaitsForTheFolderToMoveBack()
    {
        Add("serien/dark/Staffel 1/dark.s01e01.mkv");
        var path = Path.GetFullPath(_fixture.Temp.Combine("serien/dark/Staffel 1/dark.s01e01.mkv"));
        using (var recording = _fixture.History.Begin("Vorher")) TestAccess.Operations.MoveFile(path, path.Replace("dark.s", "Dark - S"), recording);
        var earlier = _fixture.History.LatestUndoable!.Id;
        await RenameAsync();

        var blocked = await _fixture.History.UndoAsync(earlier);
        Assert.Contains("danach", blocked.Message);

        Assert.Empty((await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id)).Errors);
        Assert.Empty((await _fixture.History.UndoAsync(earlier)).Errors);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task UnmatchedTitle_IsNotRenamed()
    {
        Add("serien/Völlig Unbekannt/S01E01.mkv");

        Assert.False((await PlanSingleAsync()).HasChanges);
    }
}
