using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Import;

namespace MediaTaqqer.Library.Tests;

/// <summary>Der Eingang mit zwei Zielordnern für Serien auf verschiedenen Laufwerken, von denen eines auch fehlen kann.</summary>
public sealed class SeveralDisksTests : IDisposable
{
    private readonly ImportFixture _fixture = new();
    private readonly string _first;
    private readonly string _second;

    public SeveralDisksTests()
    {
        // Auf der ersten ist am meisten frei, dorthin kommen also neue Serien
        _first = _fixture.AddDisk("platte1/serien", 2 * FakeDisks.Plenty);
        _second = _fixture.AddDisk("platte2/serien");
        _fixture.ConfigureAsync(s =>
        {
            s.Libraries.RemoveAll(l => l.Kind == MediaKind.Show);
            s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = _first });
            s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = _second });
        }).GetAwaiter().GetResult();
    }

    public void Dispose() => _fixture.Dispose();

    /// <param name="path">Ab „platte1/serien“ bzw. „platte2/serien“.</param>
    private void AddTo(int disk, string path, string content = "alt") => _fixture.Temp.CreateFile($"platte{disk}/serien/{path}", content);

    private List<string> FilesOn(int disk) => _fixture.FilesIn($"platte{disk}/serien");

    /// <summary>Das Laufwerk ist weg. Übrig bleibt der leere Einhängepunkt auf der Systemplatte, oder nicht einmal der.</summary>
    private void Unmount(string library, bool leavesFolder = true)
    {
        Directory.Move(library, library + ".ausgehängt");
        if (leavesFolder) Directory.CreateDirectory(library);
    }

    private async Task<ImportPlanItem> PlanSingleAsync(string fileName = "Dark.S01E02.mkv")
    {
        _fixture.Add(fileName);
        return Assert.Single(await _fixture.PlanAsync());
    }

    private static string Reasons(ImportPlanItem plan) => string.Join(" ", plan.Issues.Select(i => i.Message));

    [Fact]
    public async Task NewEpisode_FollowsItsShowToTheSecondDisk()
    {
        AddTo(1, "Haus des Geldes (2017)/Season 01/S01E01.mkv");
        AddTo(2, "Dark (2017)/Season 01/Dark S01E01.mkv");

        var plan = await PlanSingleAsync();

        Assert.True(plan is { IsPreselected: true, IsNewTitleFolder: false }, Reasons(plan));
        Assert.StartsWith(_second, plan.TargetPath);
    }

    /// <summary>Die Abnahme: Ein nicht eingehängtes Laufwerk führt nie zu einem neuen Titelordner.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task KnownShowOnAMissingDisk_IsBlocked(bool leavesFolder)
    {
        AddTo(1, "Haus des Geldes (2017)/Season 01/S01E01.mkv");
        AddTo(2, "Dark (2017)/Season 01/Dark S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        Unmount(_second, leavesFolder);

        var plan = await PlanSingleAsync();

        Assert.Equal(ImportLevel.Blocked, plan.Level);
        Assert.Contains(leavesFolder ? "plötzlich leer" : "nicht erreichbar", Reasons(plan));
        Assert.Contains("„Dark (2017)“ liegt dort", Reasons(plan));
        Assert.Empty(await _fixture.ExecuteAsync([plan]));
        Assert.Single(FilesOn(1));
    }

    [Fact]
    public async Task ShowOnBothDisks_IsBlockedWhileOneIsMissing()
    {
        AddTo(1, "Dark (2017)/Season 01/Dark S01E01.mkv");
        AddTo(2, "Dark (2017)/Season 02/Dark S02E01.mkv");
        await _fixture.Scanner.ScanAsync();
        Unmount(_second);

        var plan = await PlanSingleAsync();

        Assert.Equal(ImportLevel.Blocked, plan.Level);
        Assert.Contains("liegt auch dort", Reasons(plan));
    }

    [Fact]
    public async Task MissingDiskWithoutTheTitle_NeedsConfirmationOnlyForNewShows()
    {
        AddTo(1, "Dark (2017)/Season 01/Dark S01E01.mkv");
        AddTo(2, "Haus des Geldes (2017)/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        Unmount(_second);

        Assert.True((await PlanSingleAsync()).IsPreselected);

        File.Delete(_fixture.Temp.Combine("eingang", "Dark.S01E02.mkv"));
        var plan = await PlanSingleAsync("The.Office.2001.S01E01.mkv");
        Assert.Equal(ImportLevel.Check, plan.Level);
        Assert.Contains("kein Titel dieses Namens", Reasons(plan));
        Assert.StartsWith(_first, plan.TargetPath);
    }

    [Fact]
    public async Task MissingFirstDisk_IsNotTheTargetForNewShows()
    {
        AddTo(1, "Haus des Geldes (2017)/Season 01/S01E01.mkv");
        AddTo(2, "Das Büro (2005)/Season 01/S01E01.mkv");
        await _fixture.Scanner.ScanAsync();
        Unmount(_first);

        var plan = await PlanSingleAsync();
        Assert.Equal(ImportLevel.Check, plan.Level);
        Assert.StartsWith(_second, plan.TargetPath);

        // Wer das fehlende Laufwerk ausdrücklich gewählt hat, bekommt nicht unbemerkt ein anderes
        plan = Assert.Single(await _fixture.PlanAsync([plan.Selection with { LibraryPath = _first }]));
        Assert.Equal((ImportLevel.Blocked, null), (plan.Level, plan.TargetPath));
    }

    [Fact]
    public async Task MissingDiskNeverRead_BlocksUnknownShowsOnly()
    {
        AddTo(1, "Dark (2017)/Season 01/Dark S01E01.mkv");
        Unmount(_second, leavesFolder: false);

        Assert.True((await PlanSingleAsync()).IsPreselected);

        File.Delete(_fixture.Temp.Combine("eingang", "Dark.S01E02.mkv"));
        Assert.Equal(ImportLevel.Blocked, (await PlanSingleAsync("The.Office.2001.S01E01.mkv")).Level);
    }

    /// <summary>Der Titel ist zwar unter diesem Namen bekannt, aber noch keinem Eintrag bei TMDb sicher zugeordnet.</summary>
    [Theory]
    [InlineData("Dark", null, TitleMatchState.Open, true)]
    [InlineData("Dark", 2017, TitleMatchState.Check, true)]
    [InlineData("Dark", 1999, TitleMatchState.Open, false)]
    [InlineData("Dark", 2017, TitleMatchState.Sure, false)] // sicher ein anderer Titel desselben Namens
    public async Task DoubtfulEntryOnAMissingDisk_CountsAsTheSameShow(string name, int? year, TitleMatchState state, bool isSame)
    {
        AddTo(1, "Haus des Geldes (2017)/Season 01/S01E01.mkv");
        _fixture.Catalog.Save(
            new CatalogTitle { Kind = MediaKind.Show, Path = Path.Combine(_second, "x"), Title = name, Year = year, MatchState = state, TmdbId = state == TitleMatchState.Open ? null : 99 }, [], []);

        Assert.Equal(isSame ? ImportLevel.Blocked : ImportLevel.Check, (await PlanSingleAsync()).Level);
    }

    [Fact]
    public async Task EmptyDiskNeverUsed_AsksWhetherItIsMounted()
    {
        AddTo(1, "Haus des Geldes (2017)/Season 01/S01E01.mkv");
        Directory.CreateDirectory(Path.Combine(_second, "lost+found"));

        var plan = await PlanSingleAsync();
        Assert.Equal(ImportLevel.Check, plan.Level);
        Assert.Contains("noch leer", Reasons(plan));

        // Mit dem ersten Titel ist die Frage erledigt
        AddTo(2, "Das Büro (2005)/Season 01/S01E01.mkv");
        Assert.True(Assert.Single(await _fixture.PlanAsync()).IsPreselected);
    }

    [Fact]
    public async Task HangingDisk_IsTreatedAsMissing()
    {
        using var release = new ManualResetEventSlim();
        using var fixture = new ImportFixture(folderTimeout: TimeSpan.FromMilliseconds(200));
        var hanging = fixture.Temp.Combine("netz");
        await fixture.ConfigureAsync(s => s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = hanging }));
        fixture.Access.OnCheck = path =>
        {
            if (path == hanging) release.Wait();
        };
        fixture.Temp.CreateFile("serien/Dark (2017)/Season 01/Dark S01E01.mkv");
        fixture.Add("Dark.S01E02.mkv");
        fixture.Add("The.Office.2001.S01E01.mkv");

        var plan = await fixture.PlanAsync();
        release.Set();

        Assert.Equal([ImportLevel.Sure, ImportLevel.Blocked], plan.Select(p => p.Level));
        Assert.Contains("antwortet nicht", Reasons(plan[1]));
    }

    /// <summary>Die Abnahme: Eine Folge auf Platte 2 wird erkannt, und „Ersetzen“ bleibt dort, obwohl auf Platte 1 mehr frei ist.</summary>
    [Fact]
    public async Task EpisodeOnTheOtherDisk_IsFoundAndReplacedThere()
    {
        AddTo(1, "Dark (2017)/Season 01/Dark S01E01.mkv");
        AddTo(2, "Dark (2017)/Staffel 1/Dark S01E02.mkv");

        var plan = await PlanSingleAsync();
        Assert.StartsWith(_second, plan.TargetPath);
        Assert.True(plan is { NeedsChoice: true, CanReplace: true, CanExecute: false });
        Assert.Contains("„Dark S01E02.mkv“ (", Reasons(plan));
        Assert.Equal($"Die Folge liegt schon auf {_second}", plan.PlacementReason);

        var result = Assert.Single(await _fixture.ExecuteAsync(await _fixture.PlanAsync(ExistingFileChoice.Replace)));
        Assert.True(result.Outcome == ImportOutcome.Success, result.Error);
        Assert.Equal(["Dark (2017)/Season 01/Dark S01E01.mkv"], FilesOn(1));
        Assert.Equal(["Dark (2017)/Staffel 1/Dark S01E02 Titel 2.mkv"], FilesOn(2));
        Assert.Equal(["Dark S01E02.mkv"], _fixture.Discarded);

        Assert.True((await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id)).Success);
        Assert.Equal(["Dark (2017)/Staffel 1/Dark S01E02.mkv"], FilesOn(2));
        Assert.Equal(["Dark.S01E02.mkv"], _fixture.FilesIn("eingang"));
    }

    [Fact]
    public async Task CopiedEpisodeOnTheOtherDisk_IsNotOfferedAgain()
    {
        AddTo(1, "Dark (2017)/Season 01/Dark S01E01.mkv");
        AddTo(2, "Dark (2017)/Season 01/Dark S01E02.mkv", content: "Dark.S01E02.mkv");

        Assert.True((await PlanSingleAsync()).IsAlreadyImported);
    }

    /// <summary>Den Ordner auf Platte 2 kennt nur das Verzeichnis, weil ihn jemand von Hand zugeordnet hat.</summary>
    [Fact]
    public async Task ManuallyAssignedFolderOnTheOtherDisk_IsSearchedToo()
    {
        AddTo(1, "Dark (2017)/Season 01/Dark S01E01.mkv");
        AddTo(2, "Zeitreisen/Season 01/S01E02.mkv");
        _fixture.Catalog.RememberManualMatch(Path.Combine(_second, "Zeitreisen"), MediaKind.Show, 1);
        await _fixture.Scanner.ScanAsync();

        var plan = await PlanSingleAsync();

        Assert.StartsWith(Path.Combine(_second, "Zeitreisen"), plan.TargetPath);
        Assert.True(plan.NeedsChoice);
        Assert.Equal(2, plan.FolderAlternatives.Count);
    }

    [Fact]
    public async Task SimilarFoldersOnOneDisk_AreNotASplitShow()
    {
        AddTo(1, "Dark/Season 01/Dark S01E02.mkv");
        AddTo(1, "Dark [tmdbid-1]/Season 01/Dark S01E01.mkv");
        AddTo(1, "Dark (2017) [tmdbid-1]/Season 01/Dark S01E02.mkv");
        AddTo(2, "Das Büro (2005)/Season 01/S01E01.mkv");
        var plan = await PlanSingleAsync();

        plan = Assert.Single(await _fixture.PlanAsync([plan.Selection with { FolderPath = Path.Combine(_first, "Dark [tmdbid-1]") }]));

        Assert.Empty(plan.Existing);
        Assert.True(plan.IsPreselected, Reasons(plan));
    }

    /// <summary>Zwischen Einlesen und Einsortieren können Stunden liegen.</summary>
    [Theory]
    [InlineData("Dark.S01E02.mkv", true)]
    [InlineData("Dark.S01E02.mkv", false)]
    [InlineData("The.Office.2001.S01E01.mkv", true)]
    [InlineData("The.Office.2001.S01E01.mkv", false)]
    public async Task DiskUnmountedAfterReading_IsNotWrittenTo(string fileName, bool leavesFolder)
    {
        AddTo(1, "Dark (2017)/Season 01/Dark S01E01.mkv");
        AddTo(2, "Haus des Geldes (2017)/Season 01/S01E01.mkv");
        var plan = await PlanSingleAsync(fileName);
        Assert.True(plan.IsPreselected, Reasons(plan));
        Unmount(_first, leavesFolder);

        var result = Assert.Single(await _fixture.ExecuteAsync([plan]));

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        Assert.Equal(leavesFolder, Directory.Exists(_first));
        Assert.True(!leavesFolder || !Directory.EnumerateFileSystemEntries(_first).Any());
        Assert.Equal([fileName], _fixture.FilesIn("eingang"));
        Assert.Empty(_fixture.History.GetOperations());
    }
}
