using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Matching;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.History;
using Xunit;

namespace MediaTaqqer.Library.Tests;

/// <summary>
/// Reine Groß-/Kleinschreibungs-Umbenennungen ('show.mkv' -> 'Show.mkv'): Preview, Ausführung und Hilfsklasse.
/// Die Tests sind so geschrieben, dass sie auf case-sensitiven (Linux) wie case-insensitiven (Windows) Dateisystemen gelten.
/// </summary>
public class CaseRenameTests
{
    private readonly RenameService _service = new(TestAccess.Operations);

    private static SeriesProfile ShowProfile() => new()
    {
        SeriesName = "Show",
        SeasonNumber = 1,
        Type = MediaType.Series,
        CreateSeasonFolders = false
    };

    private static List<Episode> PilotEpisode() => [new() { EpisodeNumber = 1, Title = "Pilot" }];

    private static MediaFile ToMediaFile(string path, params string[] companions) => new()
    {
        FullPath = path,
        FileName = Path.GetFileName(path),
        DirectoryPath = Path.GetDirectoryName(path)!,
        Extension = Path.GetExtension(path),
        CompanionFiles = companions.ToList()
    };

    private static string[] FileNamesIn(string directory) =>
        Directory.GetFiles(directory).Select(f => Path.GetFileName(f)).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static bool IsCaseInsensitiveFileSystem(TempDirectory temp)
    {
        var probe = temp.CreateFile("CaseProbe.tmp");
        var swapped = Path.Combine(Path.GetDirectoryName(probe)!, "caseprobe.tmp");
        var insensitive = File.Exists(swapped);
        File.Delete(probe);
        return insensitive;
    }

    // ---------- Preview ----------

    [Fact]
    public void GeneratePreview_CaseOnlyChange_IsOkAndNotConflictOrUnchanged()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("show s01e01 pilot.mkv");

        var job = Assert.Single(_service.GeneratePreview(EpisodeMatcher.AssignInOrder([ToMediaFile(path)], PilotEpisode()), ShowProfile()));

        Assert.Equal("Show S01E01 Pilot.mkv", job.NewFileName);
        // Auf NTFS existiert die "Zieldatei" (= die Quelle selbst): das darf kein Konflikt sein
        Assert.Equal(RenameStatus.Ok, job.Status);
        Assert.Contains("Groß-/Kleinschreibung", job.Message);
    }

    [Fact]
    public void GeneratePreview_ExactlyIdenticalName_IsStillWarningUnchanged()
    {
        using var temp = new TempDirectory();
        var path = temp.CreateFile("Show S01E01 Pilot.mkv");

        var job = Assert.Single(_service.GeneratePreview(EpisodeMatcher.AssignInOrder([ToMediaFile(path)], PilotEpisode()), ShowProfile()));

        Assert.Equal(RenameStatus.Warning, job.Status);
        Assert.Contains("unverändert", job.Message);
    }

    [Fact]
    public void GeneratePreview_DifferentExistingTargetFile_IsStillConflict()
    {
        using var temp = new TempDirectory();
        var source = temp.CreateFile("ep1.mkv");
        temp.CreateFile("Show S01E01 Pilot.mkv");

        var job = Assert.Single(_service.GeneratePreview(EpisodeMatcher.AssignInOrder([ToMediaFile(source)], PilotEpisode()), ShowProfile()));

        Assert.Equal(RenameStatus.Conflict, job.Status);
    }

    [Fact]
    public void GeneratePreview_TwoFilesWithNamesDifferingOnlyInCase_AreConflict()
    {
        // Auf case-insensitiven Dateisystemen wären beide Ziele dieselbe Datei
        using var temp = new TempDirectory();
        var a = temp.CreateFile("a.mkv");
        var b = temp.CreateFile("b.mkv");
        var episodes = new List<Episode>
        {
            new() { EpisodeNumber = 1, Title = "Pilot" },
            new() { EpisodeNumber = 1, Title = "PILOT" }
        };

        var jobs = _service.GeneratePreview(EpisodeMatcher.AssignInOrder([ToMediaFile(a), ToMediaFile(b)], episodes), ShowProfile());

        // Welche der beiden richtig ist, weiß nur der Benutzer: keine von beiden wird ausgeführt
        Assert.All(jobs, j => Assert.Equal(RenameStatus.Conflict, j.Status));
    }

    // ---------- Ausführung ----------

    [Fact]
    public async Task ExecuteRenamesAsync_CaseOnlyChange_RenamesVideoAndSidecars()
    {
        using var temp = new TempDirectory();
        var video = temp.CreateFile("show s01e01 pilot.mkv");
        var subtitle = temp.CreateFile("show s01e01 pilot.ger.srt");
        var jobs = _service.GeneratePreview(EpisodeMatcher.AssignInOrder([ToMediaFile(video, subtitle)], PilotEpisode()), ShowProfile());

        var result = await _service.ExecuteRenamesAsync(jobs);

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(2, result.SuccessfulRenames.Count);
        // Tatsächlich im Dateisystem exakt so geschrieben, keine temporäre Datei übrig
        Assert.Equal(
            new[] { "Show S01E01 Pilot.ger.srt", "Show S01E01 Pilot.mkv" },
            FileNamesIn(temp.Path));
        Assert.Equal(RenameStatus.Done, jobs[0].Status);
    }

    [Fact]
    public async Task ExecuteRenamesAsync_CaseOnlyChangeThenUndo_RestoresOriginalCase()
    {
        using var temp = new TempDirectory();
        var video = temp.CreateFile("show s01e01 pilot.mkv");
        var jobs = _service.GeneratePreview(EpisodeMatcher.AssignInOrder([ToMediaFile(video)], PilotEpisode()), ShowProfile());
        using var fixture = new HistoryFixture();
        using (var recording = fixture.History.Begin("Schreibweise"))
        {
            await _service.ExecuteRenamesAsync(jobs, journal: recording);
        }

        var undoResult = await fixture.UndoLatestAsync();

        Assert.True(undoResult.Success, undoResult.Message);
        Assert.Equal(new[] { "show s01e01 pilot.mkv" }, FileNamesIn(temp.Path));
    }

    // ---------- FileMoveHelper ----------

    [Fact]
    public void IsCaseOnlyChange_DistinguishesCaseFromRealChanges()
    {
        Assert.True(FileOperations.IsCaseOnlyChange("/x/show.mkv", "/x/Show.mkv"));
        Assert.False(FileOperations.IsCaseOnlyChange("/x/show.mkv", "/x/show.mkv"));
        Assert.False(FileOperations.IsCaseOnlyChange("/x/show.mkv", "/x/other.mkv"));
        // anderes Verzeichnis ist mehr als eine reine Schreibweisen-Änderung
        Assert.False(FileOperations.IsCaseOnlyChange("/x/show.mkv", "/y/Show.mkv"));
    }

    [Fact]
    public void MoveFile_CaseOnlyChange_UsesTwoStepRenameAndLeavesNoTempFile()
    {
        using var temp = new TempDirectory();
        var source = temp.CreateFile("movie.mkv", "inhalt");
        var destination = temp.Combine("Movie.mkv");

        TestAccess.Operations.MoveFile(source, destination);

        Assert.Equal(new[] { "Movie.mkv" }, FileNamesIn(temp.Path));
        Assert.Equal("inhalt", File.ReadAllText(destination));
    }

    [Fact]
    public void MoveFile_CaseOnlyChange_WhenFinalStepFails_RestoresOriginalName()
    {
        using var temp = new TempDirectory();
        if (IsCaseInsensitiveFileSystem(temp)) return; // zwei Dateien, die sich nur in der Schreibweise unterscheiden, sind dort unmöglich

        var source = temp.CreateFile("movie.mkv", "quelle");
        var blocker = temp.CreateFile("Movie.mkv", "bestehendes-ziel");

        Assert.ThrowsAny<IOException>(() => TestAccess.Operations.MoveFile(source, blocker));

        // Nichts verloren, nichts überschrieben, keine temporäre Datei zurückgelassen
        Assert.Equal(new[] { "Movie.mkv", "movie.mkv" }, FileNamesIn(temp.Path));
        Assert.Equal("quelle", File.ReadAllText(source));
        Assert.Equal("bestehendes-ziel", File.ReadAllText(blocker));
    }

    [Fact]
    public void MoveFile_NormalRename_StillWorks()
    {
        using var temp = new TempDirectory();
        var source = temp.CreateFile("a.mkv");

        TestAccess.Operations.MoveFile(source, temp.Combine("b.mkv"));

        Assert.Equal(new[] { "b.mkv" }, FileNamesIn(temp.Path));
    }
}
