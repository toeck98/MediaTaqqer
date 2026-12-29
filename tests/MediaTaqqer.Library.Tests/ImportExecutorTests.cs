using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Import;

namespace MediaTaqqer.Library.Tests;

/// <summary>Zielplan und Einsortieren, geprüft an den Dateien, die danach auf der Platte liegen.</summary>
public sealed class ImportExecutorTests : IDisposable
{
    private const string DarkRelease = "Dark.S01.German.1080p.WEB.x264-GRP";
    private readonly ImportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private async Task<List<ImportFileResult>> ImportAsync(ExistingFileChoice choice = ExistingFileChoice.Ask)
    {
        var results = await _fixture.ExecuteAsync(await _fixture.PlanAsync(choice));
        Assert.All(results, r => Assert.True(r.Outcome == ImportOutcome.Success, r.Error));
        return results;
    }

    private string AddToLibrary(string path, string content = "alt") => _fixture.Temp.CreateFile(path, content);

    private static string Reasons(ImportPlanItem plan) => string.Join(" ", plan.Issues.Select(i => i.Message));

    /// <summary>Die Abnahme für den Eingang: ein gemischter Ordner landet ohne Eingaben richtig in der Bibliothek.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedFolder_IsImportedWithoutTyping(bool hasSeparateLibrary)
    {
        if (hasSeparateLibrary) _fixture.SeparateLibrary();
        _fixture.Add($"{DarkRelease}/Dark.S01E01.German.1080p.WEB.x264-GRP.mkv");
        _fixture.Add($"{DarkRelease}/Dark.S01E01.German.1080p.WEB.x264-GRP.de.forced.srt");
        _fixture.Add($"{DarkRelease}/Dark.S01E02.German.1080p.WEB.x264-GRP.mkv");
        _fixture.Add("Inception.2010.German.1080p.BluRay.x264-GRP/grp-inception.mkv", 148);
        _fixture.Add("Inception.2010.German.1080p.BluRay.x264-GRP/grp-inception.nfo");
        _fixture.Add("Inception.2010.German.1080p.BluRay.x264-GRP/Sample/grp-inception-sample.mkv", 1);
        _fixture.Add("Inception.2010.German.1080p.BluRay.x264-GRP/Subs/2_German.srt");
        _fixture.Add("Inception.2010.German.1080p.BluRay.x264-GRP/Subs/3_English.srt");
        _fixture.Add("Die Verurteilten (1994).MKV", 142);
        _fixture.Add("Dune.2021.German.1080p.WEB.x264-GRP.mkv", 155);
        var before = _fixture.FilesIn("eingang");

        var plan = await _fixture.PlanAsync();
        Assert.Equal(5, plan.Count(p => p.IsPreselected));
        await ImportAsync();

        Assert.Equal(
        [
            "Dark (2017) [tmdbid-1]/Season 01/Dark S01E01 Titel 1.de.forced.srt",
            "Dark (2017) [tmdbid-1]/Season 01/Dark S01E01 Titel 1.mkv",
            "Dark (2017) [tmdbid-1]/Season 01/Dark S01E02 Titel 2.mkv"
        ], _fixture.FilesIn("serien"));
        Assert.Equal(
        [
            "Die Verurteilten (1994) [tmdbid-11]/Die Verurteilten (1994) [tmdbid-11].mkv",
            "Dune (2021) [tmdbid-13]/Dune (2021) [tmdbid-13].mkv",
            "Inception (2010) [tmdbid-10]/Inception (2010) [tmdbid-10].de.srt",
            "Inception (2010) [tmdbid-10]/Inception (2010) [tmdbid-10].en.srt",
            "Inception (2010) [tmdbid-10]/Inception (2010) [tmdbid-10].mkv"
        ], _fixture.FilesIn("filme"));
        Assert.Empty(_fixture.FilesIn("eingang"));
        Assert.Empty(Directory.GetDirectories(_fixture.Inbox.Path));
        Assert.Equal(["grp-inception-sample.mkv", "grp-inception.nfo"], _fixture.Discarded.Order());

        var undo = await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id);
        Assert.True(undo.Success, undo.Message);
        Assert.Equal(before, _fixture.FilesIn("eingang"));
        Assert.Empty(Directory.GetDirectories(_fixture.Temp.Combine("serien")));
        Assert.Empty(Directory.GetDirectories(_fixture.Temp.Combine("filme")));
    }

    [Theory]
    [InlineData("Dark/Staffel 1/Dark 1x01.mkv", "Dark/Staffel 1/Dark S01E02 Titel 2.mkv")]
    [InlineData("Dark (2017)/Season 02/Dark S02E01.mkv", "Dark (2017)/Season 01/Dark S01E02 Titel 2.mkv")]
    [InlineData("Dark (2017)/Dark S01E01.mkv", "Dark (2017)/Dark S01E02 Titel 2.mkv")]
    public async Task NewEpisode_LandsInTheExistingFolder(string existing, string expected)
    {
        AddToLibrary($"serien/{existing}");
        _fixture.Add("Dark.S01E02.German.1080p.WEB.x264-GRP.mkv");

        await ImportAsync();

        Assert.Equal(new[] { existing, expected }.Order(StringComparer.Ordinal), _fixture.FilesIn("serien"));
    }

    [Theory]
    [InlineData(TransferMode.Copy)]
    [InlineData(TransferMode.Hardlink)]
    public async Task CopiedFiles_StayInTheInboxAndAreNotOfferedAgain(TransferMode mode)
    {
        _fixture.Inbox.Mode = mode;
        _fixture.Add($"{DarkRelease}/Dark.S01E01.mkv");
        _fixture.Add($"{DarkRelease}/info.nfo");

        await ImportAsync();

        Assert.Equal(2, _fixture.FilesIn("eingang").Count);
        var again = Assert.Single(await _fixture.PlanAsync());
        Assert.True(again.IsAlreadyImported);
        Assert.False(again.CanExecute);

        Assert.True((await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id)).Success);
        Assert.Empty(_fixture.FilesIn("serien"));
        Assert.Equal(2, _fixture.FilesIn("eingang").Count);
        Assert.Single(_fixture.Discarded);
    }

    [Fact]
    public async Task ExistingEpisode_NeedsADecision()
    {
        AddToLibrary("serien/Dark (2017)/Season 01/Dark S01E01.mkv");
        AddToLibrary("serien/Dark (2017)/Season 01/Dark S01E01.de.srt");
        _fixture.Add("Dark.S01E01.2160p.mkv");

        var plan = Assert.Single(await _fixture.PlanAsync());
        Assert.True(plan is { NeedsChoice: true, CanExecute: false, CanReplace: true, CanAddVersion: false });
        Assert.Contains("„Dark S01E01.mkv“ (1080p", Reasons(plan));
        Assert.Contains("Neu: 2160p", Reasons(plan));
        Assert.Empty(await _fixture.ExecuteAsync([plan]));

        await ImportAsync(ExistingFileChoice.Replace);
        Assert.Equal(["Dark (2017)/Season 01/Dark S01E01 Titel 1.mkv"], _fixture.FilesIn("serien"));
        Assert.Equal(["Dark S01E01.de.srt", "Dark S01E01.mkv"], _fixture.Discarded.Order());

        Assert.True((await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id)).Success);
        Assert.Equal(["Dark (2017)/Season 01/Dark S01E01.de.srt", "Dark (2017)/Season 01/Dark S01E01.mkv"], _fixture.FilesIn("serien"));
        Assert.Equal(["Dark.S01E01.2160p.mkv"], _fixture.FilesIn("eingang"));
    }

    [Fact]
    public async Task ReplacingAcrossDisks_StaysOnTheLibraryDiskAndCanBeUndone()
    {
        _fixture.SeparateLibrary();
        AddToLibrary("serien/Dark (2017)/Season 01/Dark S01E01.mkv");
        _fixture.Add("Dark.S01E01.2160p.mkv", content: "neue Fassung");

        await ImportAsync(ExistingFileChoice.Replace);

        Assert.Equal(["Dark (2017)/Season 01/Dark S01E01 Titel 1.mkv"], _fixture.FilesIn("serien"));
        Assert.Single(_fixture.FilesIn("serien/" + RecycleBin.FolderName, withRecycleBins: true), f => f.EndsWith("Dark S01E01.mkv"));
        Assert.False(Directory.Exists(_fixture.Temp.Combine(RecycleBin.FolderName)));

        var undo = await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id);
        Assert.True(undo.Success, undo.Message);
        Assert.Equal(["Dark (2017)/Season 01/Dark S01E01.mkv"], _fixture.FilesIn("serien"));
        Assert.Equal(["Dark.S01E01.2160p.mkv"], _fixture.FilesIn("eingang"));
    }

    [Fact]
    public async Task ReplacingAFileWithTheSameName_Works()
    {
        AddToLibrary("serien/Dark (2017)/Season 01/Dark S01E01 Titel 1.mkv");
        _fixture.Add("Dark.S01E01.mkv", content: "neue Fassung");

        await ImportAsync(ExistingFileChoice.Replace);

        Assert.Equal("neue Fassung", File.ReadAllText(_fixture.Temp.Combine("serien", "Dark (2017)", "Season 01", "Dark S01E01 Titel 1.mkv")));
        Assert.Single(_fixture.FilesIn("serien"));
    }

    [Fact]
    public async Task DoubleEpisode_IsNotReplacedByASingleOne()
    {
        AddToLibrary("serien/Dark (2017)/Season 01/Dark S01E01-E02.mkv");
        _fixture.Add("Dark.S01E01.mkv");

        var plan = Assert.Single(await _fixture.PlanAsync(ExistingFileChoice.Replace));

        Assert.False(plan.CanExecute);
        Assert.Contains("noch weitere Folgen", Reasons(plan));
    }

    [Fact]
    public async Task SecondVersionOfAMovie_IsNamedByItsResolution()
    {
        AddToLibrary("filme/Dune (2021)/Dune (2021).mkv");
        _fixture.Add("Dune.2021.2160p.mkv", 155);
        await ImportAsync(ExistingFileChoice.AddVersion);
        _fixture.Add("Dune.2021.German.2160p.mkv", 155, "noch eine Fassung");
        await ImportAsync(ExistingFileChoice.AddVersion);

        Assert.Equal(
            ["Dune (2021)/Dune (2021) - 2160p 2.mkv", "Dune (2021)/Dune (2021) - 2160p.mkv", "Dune (2021)/Dune (2021).mkv"],
            _fixture.FilesIn("filme"));
    }

    [Fact]
    public async Task SameEpisodeTwiceInTheInbox_IsBlockedUntilOneIsSkipped()
    {
        _fixture.Add("Dark.S01E01.1080p.mkv");
        _fixture.Add("Dark.S01E01.2160p.mp4");

        var plan = await _fixture.PlanAsync();
        Assert.All(plan, p => Assert.Equal(ImportLevel.Blocked, p.Level));

        plan = await _fixture.PlanAsync([plan[0].Selection with { Choice = ExistingFileChoice.Skip }, plan[1].Selection]);
        Assert.Equal([false, true], plan.Select(p => p.IsPreselected));
    }

    [Fact]
    public async Task MovieOnTwoDiscs_KeepsBothParts()
    {
        _fixture.Add("Inception (2010) CD1.avi", 74);
        _fixture.Add("Inception (2010) CD2.avi", 74);

        await ImportAsync();

        Assert.Equal(["Inception (2010) [tmdbid-10]-cd1.avi", "Inception (2010) [tmdbid-10]-cd2.avi"], _fixture.FilesIn("filme").Select(f => f.Split('/')[1]));
    }

    [Fact]
    public async Task Failure_RestoresThatFileAndContinues()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Dark.S01E01.de.srt");
        _fixture.Add("Dark.S01E02.mkv");
        var plan = await _fixture.PlanAsync();
        // Taucht erst nach dem Planen auf: Der Untertitel lässt sich nicht ablegen
        AddToLibrary("serien/Dark (2017) [tmdbid-1]/Season 01/Dark S01E01 Titel 1.de.srt");

        var results = await _fixture.ExecuteAsync(plan);

        Assert.Equal([ImportOutcome.Failed, ImportOutcome.Success], results.Select(r => r.Outcome));
        Assert.Contains("liegt schon", results[0].Error);
        Assert.Equal(["Dark.S01E01.de.srt", "Dark.S01E01.mkv"], _fixture.FilesIn("eingang"));
        Assert.Equal(1, _fixture.History.LatestUndoable!.FileCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedReplacement_BringsTheOldFileBack(bool hasSeparateLibrary)
    {
        if (hasSeparateLibrary) _fixture.SeparateLibrary();
        AddToLibrary("serien/Dark (2017)/Season 01/Dark S01E01.mkv");
        _fixture.Add("Dark.S01E01.2160p.mkv");
        var plan = await _fixture.PlanAsync(ExistingFileChoice.Replace);
        AddToLibrary("serien/Dark (2017)/Season 01/Dark S01E01 Titel 1.mkv", "fremd");

        Assert.Equal(ImportOutcome.Failed, Assert.Single(await _fixture.ExecuteAsync(plan)).Outcome);

        Assert.Equal(["Dark (2017)/Season 01/Dark S01E01 Titel 1.mkv", "Dark (2017)/Season 01/Dark S01E01.mkv"], _fixture.FilesIn("serien"));
        Assert.Equal(["Dark.S01E01.2160p.mkv"], _fixture.FilesIn("eingang"));
        Assert.Empty(_fixture.History.GetOperations());
    }

    [Fact]
    public async Task ChangedSource_IsNotTouched()
    {
        var source = _fixture.Add("Dark.S01E01.mkv");
        var plan = await _fixture.PlanAsync();
        File.AppendAllText(source, "mehr");

        var result = Assert.Single(await _fixture.ExecuteAsync(plan));

        Assert.Contains("seit der Prüfung geändert", result.Error);
        Assert.Empty(Directory.GetDirectories(_fixture.Temp.Combine("serien")));
    }

    [Fact]
    public async Task Cancelling_StopsBetweenFiles()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Dark.S01E02.mkv");
        using var cancellation = new CancellationTokenSource();

        var results = await _fixture.ExecuteAsync(await _fixture.PlanAsync(), new CancelAt50(cancellation), cancellation.Token);

        Assert.Equal([ImportOutcome.Success, ImportOutcome.Cancelled], results.Select(r => r.Outcome));
        Assert.Single(_fixture.FilesIn("eingang"));
    }

    private sealed class CancelAt50(CancellationTokenSource source) : IProgress<int>
    {
        public void Report(int value)
        {
            if (value >= 50) source.Cancel();
        }
    }

    [Fact]
    public async Task CleanUp_KeepsEverythingWorthKeeping()
    {
        _fixture.Add("a/Dark.S01E01.mkv");
        _fixture.Add("a/unbekannt.srt");
        _fixture.Add("a/bild.jpg");
        _fixture.Add("a/zweites Video ohne Zuordnung.mkv");
        _fixture.Add("b/Dark.S01E02.mkv");
        _fixture.Add("b/Dark.S01E03.mkv.part");
        _fixture.Add("Sonstiges/foto.jpg");
        _fixture.Add("Sonstiges/Dark.S01E04-GRP/Dark.S01E04.mkv");
        _fixture.Add("Sonstiges/Dark.S01E04-GRP/liesmich.txt");

        await ImportAsync();

        Assert.Equal(
            ["Sonstiges/foto.jpg", "a/bild.jpg", "a/unbekannt.srt", "a/zweites Video ohne Zuordnung.mkv", "b/Dark.S01E03.mkv.part"],
            _fixture.FilesIn("eingang"));
        Assert.Equal(["liesmich.txt"], _fixture.Discarded);
    }

    [Fact]
    public async Task ProblemsAtTheTarget_BlockTheFile()
    {
        _fixture.Add("Dark.S01E01.mkv");

        await _fixture.ConfigureAsync(s => s.Libraries.RemoveAll(l => l.Kind == MediaKind.Show));
        Assert.Contains("kein Zielordner", Reasons(Assert.Single(await _fixture.PlanAsync())));

        await _fixture.ConfigureAsync(s => s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = _fixture.Temp.Combine("fehlt") }));
        var plan = Assert.Single(await _fixture.PlanAsync());
        Assert.Contains("nicht erreichbar", Reasons(plan));
        Assert.False(plan.CanExecute);

        await _fixture.ConfigureAsync(_ => { });
        _fixture.SeparateLibrary();
        _fixture.Inbox.Mode = TransferMode.Hardlink;
        Assert.Contains("Hardlinks gehen nur", Reasons(Assert.Single(await _fixture.PlanAsync())));
    }

    /// <summary>Zwischen Planen und Einsortieren kann ein Remux in der anderen Spur die Platte füllen.</summary>
    [Fact]
    public async Task FullDisk_ChangesNothing()
    {
        _fixture.SeparateLibrary();
        _fixture.Add("Dark.S01E01.mkv");
        var plan = await _fixture.PlanAsync();
        _fixture.Disks.SetFree(_fixture.Temp.Combine("serien"), 1000);

        var result = Assert.Single(await _fixture.ExecuteAsync(plan));

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        Assert.Contains("Zu wenig Speicherplatz", result.Error);
        Assert.Single(_fixture.FilesIn("eingang"));
        Assert.Empty(Directory.GetDirectories(_fixture.Temp.Combine("serien")));
        Assert.Empty(_fixture.History.GetOperations());
    }

    [Fact]
    public async Task SeveralMatchingFolders_CanBeChosen()
    {
        AddToLibrary("serien/Dark (2017)/x.txt");
        await _fixture.ConfigureAsync(s => s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = _fixture.Temp.Combine("serien2") }));
        AddToLibrary("serien2/Dark (2017)/x.txt");
        _fixture.Add("Dark.S01E01.mkv");

        var plan = Assert.Single(await _fixture.PlanAsync());
        Assert.Equal(ImportLevel.Check, plan.Level);
        Assert.Equal(2, plan.FolderAlternatives.Count);

        plan = Assert.Single(await _fixture.PlanAsync([plan.Selection with { FolderPath = plan.FolderAlternatives[1] }]));
        Assert.Equal(ImportLevel.Sure, plan.Level);
        Assert.StartsWith(plan.FolderAlternatives[1], plan.TargetPath);
    }
}
