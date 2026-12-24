using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.History;
using Xunit;

namespace MediaTaqqer.Library.Tests;

/// <summary>Stapel gegen echte Dateien: Ketten, Ringe, Konflikte und Rücknahme bei Fehlern.</summary>
public class RenameBatchTests
{
    private readonly RenameService _service = new(TestAccess.Operations);
    private static readonly SeriesProfile Profile = new() { SeriesName = "Show", SeasonNumber = 1, CreateSeasonFolders = false };

    private static MediaFile Existing(TempDirectory temp, string name, params string[] companions) => new()
    {
        FullPath = temp.CreateFile(name, name),
        FileName = name,
        DirectoryPath = temp.Path,
        Extension = Path.GetExtension(name),
        CompanionFiles = companions.Select(c => temp.CreateFile(c, c)).ToList()
    };

    private static Episode Ep(int number) => new() { EpisodeNumber = number, Title = "T" };

    private static string[] Names(TempDirectory temp) =>
        Directory.GetFiles(temp.Path).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task ShiftByOne_IsExecutableAndKeepsContents()
    {
        using var temp = new TempDirectory();
        var jobs = _service.GeneratePreview(
        [
            new(Existing(temp, "Show S01E01 T.mkv", "Show S01E01 T.srt"), Ep(2)),
            new(Existing(temp, "Show S01E02 T.mkv", "Show S01E02 T.srt"), Ep(3)),
            new(Existing(temp, "Show S01E03 T.mkv"), Ep(4))
        ], Profile);

        Assert.All(jobs, j => Assert.Equal(RenameStatus.Ok, j.Status));
        var result = await _service.ExecuteRenamesAsync(jobs);

        Assert.Empty(result.Errors);
        Assert.Equal("Show S01E01 T.mkv", File.ReadAllText(temp.Combine("Show S01E02 T.mkv")));
        Assert.Equal("Show S01E02 T.srt", File.ReadAllText(temp.Combine("Show S01E03 T.srt")));
        Assert.Equal("Show S01E03 T.mkv", File.ReadAllText(temp.Combine("Show S01E04 T.mkv")));
    }

    [Fact]
    public async Task Swap_RunsThroughTempNamesAndCanBeUndone()
    {
        using var temp = new TempDirectory();
        var jobs = _service.GeneratePreview(
        [
            new(Existing(temp, "Show S01E01 T.mkv"), Ep(2)),
            new(Existing(temp, "Show S01E02 T.mkv"), Ep(1))
        ], Profile);
        var before = Names(temp);

        using var fixture = new HistoryFixture();
        RenameExecutionResult result;
        using (var recording = fixture.History.Begin("Tausch"))
        {
            result = await _service.ExecuteRenamesAsync(jobs, journal: recording);
        }

        Assert.Empty(result.Errors);
        Assert.Equal(2, result.SuccessCount);
        Assert.Equal(before, Names(temp));
        Assert.Equal("Show S01E02 T.mkv", File.ReadAllText(temp.Combine("Show S01E01 T.mkv")));

        Assert.Equal(2, fixture.History.LatestUndoable!.FileCount);
        Assert.True((await fixture.UndoLatestAsync()).Success);
        Assert.Equal("Show S01E01 T.mkv", File.ReadAllText(temp.Combine("Show S01E01 T.mkv")));
    }

    [Fact]
    public void TargetOfFileThatStays_IsConflictForWholeChain()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("Show S01E03 T.mkv");
        var jobs = _service.GeneratePreview(
        [
            new(Existing(temp, "Show S01E01 T.mkv"), Ep(2)),
            new(Existing(temp, "Show S01E02 T.mkv"), Ep(3))
        ], Profile);

        Assert.All(jobs, j => Assert.Equal(RenameStatus.Conflict, j.Status));
    }

    [Fact]
    public void TwoFilesForOneEpisode_AreConflictEvenWithDifferentExtensions()
    {
        using var temp = new TempDirectory();
        var jobs = _service.GeneratePreview(
            [new(Existing(temp, "a.mkv"), Ep(1)), new(Existing(temp, "b.mp4"), Ep(1))], Profile);

        Assert.All(jobs, j => Assert.Equal(RenameStatus.Conflict, j.Status));
        Assert.Contains("Folge 1", jobs[0].Message);
    }

    [Fact]
    public void OccupiedSidecarTarget_IsConflict()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("Show S01E01 T.srt");
        var job = Assert.Single(_service.GeneratePreview([new(Existing(temp, "a.mkv", "a.srt"), Ep(1))], Profile));

        Assert.Equal(RenameStatus.Conflict, job.Status);
    }

    [Fact]
    public async Task FailingSidecar_RollsBackVideoAndNewFolder()
    {
        using var temp = new TempDirectory();
        var jobs = _service.GeneratePreview(
            [new(Existing(temp, "a.mkv", "a.srt"), Ep(1))],
            new SeriesProfile { SeriesName = "Show", SeasonNumber = 1, CreateSeasonFolders = true });
        // Nach der Vorschau entstanden: ein Ordner mit dem Namen des Untertitels
        Directory.CreateDirectory(temp.Combine("Season 01", "Show S01E01 T.srt"));

        var result = await _service.ExecuteRenamesAsync(jobs);

        Assert.Single(result.Errors);
        Assert.Empty(result.SuccessfulRenames);
        Assert.Equal(["a.mkv", "a.srt"], Names(temp));
        Assert.Equal(RenameStatus.Error, jobs[0].Status);
    }

    [Fact]
    public async Task OpenAssignment_IsNeverExecuted()
    {
        using var temp = new TempDirectory();
        var jobs = _service.GeneratePreview([new(Existing(temp, "a.mkv"), null, "Grund")], Profile);

        Assert.Equal("Grund", jobs[0].Message);
        var result = await _service.ExecuteRenamesAsync(jobs);

        Assert.Equal(0, result.SuccessCount);
        Assert.Equal(["a.mkv"], Names(temp));
    }

    [Fact]
    public void Film_NeedsTitleButNoEpisode()
    {
        using var temp = new TempDirectory();
        EpisodeAssignment[] files = [new(Existing(temp, "x.mkv"), null)];

        var named = _service.GeneratePreview(files, new SeriesProfile { Type = MediaType.Film, SeriesName = "Heat", Year = 1995 });
        var unnamed = _service.GeneratePreview(files, new SeriesProfile { Type = MediaType.Film });

        Assert.Equal("Heat (1995).mkv", Assert.Single(named).NewFileName);
        Assert.Equal(RenameStatus.Ok, named[0].Status);
        Assert.Equal(RenameStatus.Warning, Assert.Single(unnamed).Status);
    }
}
