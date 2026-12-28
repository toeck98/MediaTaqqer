using System.Text.Json;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.MediaTools;

namespace MediaTaqqer.Library.Tests;

/// <summary>Ablauf und Absicherung mit nachgebautem mkvmerge. Den echten Aufruf prüfen die <see cref="RealToolTests"/>.</summary>
public sealed class LibraryRemuxerTests : IDisposable
{
    private const string Folder = "serien/Haus des Geldes (2017)/Season 01";
    private readonly ImportFixture _fixture = new();
    private readonly List<MkvTrack> _source =
    [
        Track(0, TrackType.Video, "und"), Track(1, TrackType.Audio, "fre", isDefault: true), Track(2, TrackType.Audio, "spa"), Track(3, TrackType.Audio, "ger"),
        Track(4, TrackType.Subtitles, "ita"), Track(5, TrackType.Subtitles, "und")
    ];

    /// <summary>Was die neu geschriebene Datei enthält.</summary>
    private (TimeSpan Duration, List<MkvTrack> Tracks) _output;

    public LibraryRemuxerTests()
    {
        _output = (TimeSpan.FromMinutes(50), [_source[0], _source[3], _source[2], _source[5]]);
        _fixture.Processes.Handler = (_, args) =>
        {
            if (args[0] != "-J")
            {
                File.WriteAllText(args[1], "neu");
                return new ProcessResult(0, string.Empty, string.Empty);
            }

            return new ProcessResult(0, args[1].EndsWith(".mkv") ? Describe(TimeSpan.FromMinutes(50), _source) : Describe(_output.Duration, _output.Tracks), string.Empty);
        };
    }

    public void Dispose() => _fixture.Dispose();

    private static MkvTrack Track(int id, TrackType type, string language, bool isDefault = false) =>
        new() { Id = id, Type = type, Language = language, IsDefault = isDefault, Codec = "X", CodecFriendly = "X" };

    private static string Describe(TimeSpan duration, IEnumerable<MkvTrack> tracks) => JsonSerializer.Serialize(new
    {
        container = new { properties = new { duration = duration.Ticks * 100 } },
        tracks = tracks.Select(t => new { id = t.Id, type = t.Type.ToString().ToLowerInvariant(), codec = t.Codec, properties = new { language = t.Language, default_track = t.IsDefault } })
    });

    private async Task<List<(CatalogEntry Entry, RemuxPlan Plan)>> PlanAsync(RemuxOptions? options = null)
    {
        _fixture.Temp.CreateFile($"{Folder}/S01E01.mkv", "alt");
        _fixture.SetTracks("S01E01.mkv", _source);
        await _fixture.Scanner.ScanAsync();
        return await _fixture.Remuxer.PlanAsync(_fixture.Catalog.GetTitles().Select(t => t.Id).ToList(), options ?? new RemuxOptions());
    }

    private string Read(string name = "S01E01.mkv") => File.ReadAllText(_fixture.Temp.Combine(Folder, name));

    [Fact]
    public async Task Plan_KeepsGermanOriginalAndUnnamedTracks()
    {
        var plan = Assert.Single(await PlanAsync()).Plan;

        Assert.Equal([0, 3, 2, 5], plan.Keep.Select(t => t.Id));
        Assert.Equal([1, 4], plan.Removed.Select(t => t.Id));
        Assert.Equal(3, plan.NewDefaultAudioId);
        Assert.Equal(
            ["--output", "neu", "--track-order", "0:0,0:3,0:2,0:5", "--audio-tracks", "3,2", "--subtitle-tracks", "5", "--default-track-flag", "3:1", plan.FilePath],
            MkvToolService.BuildRemuxArguments(plan, "neu"));
    }

    [Fact]
    public void Plan_NeverRemovesTheLastAudio()
    {
        var plan = RemuxPlanner.Create("x.mkv", [Track(0, TrackType.Video, "und"), Track(1, TrackType.Audio, "fre"), Track(2, TrackType.Subtitles, "fre")], ["de", "en"], [], new RemuxOptions());

        Assert.Equal([2], plan.Removed.Select(t => t.Id));
        Assert.NotNull(plan.Note);
    }

    [Fact]
    public void Plan_WithoutGermanOrOriginal_CommentaryDoesNotCountAsAudio()
    {
        var commentary = Track(2, TrackType.Audio, "ger");
        commentary.IsCommentary = true;
        var plan = RemuxPlanner.Create("x.mkv", [Track(0, TrackType.Video, "und"), Track(1, TrackType.Audio, "fre"), commentary], ["de"], [], new RemuxOptions());

        Assert.False(plan.HasChanges);
    }

    [Fact]
    public async Task Success_ReplacesTheFile_AndCanBeUndone()
    {
        var subtitle = _fixture.Temp.CreateFile($"{Folder}/S01E01.de.forced.srt", "ä");
        var plans = await PlanAsync(new RemuxOptions(EmbedSubtitles: true));
        var embedded = Assert.Single(plans[0].Plan.Embed);
        Assert.Equal(("de", true, false), (embedded.Language, embedded.IsForced, embedded.IsHearingImpaired));
        _output.Tracks.Add(Track(6, TrackType.Subtitles, "ger"));

        var result = await _fixture.Remuxer.ExecuteAsync(plans);

        Assert.Empty(result.Errors);
        Assert.Equal("neu", Read());
        Assert.False(File.Exists(subtitle));
        Assert.Equal(["S01E01.de.forced.srt", "S01E01.mkv"], _fixture.Discarded);

        Assert.Empty((await _fixture.History.UndoAsync(_fixture.History.LatestUndoable!.Id)).Errors);
        Assert.Equal("alt", Read());
        Assert.True(File.Exists(subtitle));
        Assert.Equal(["S01E01.de.forced.srt", "S01E01.mkv"], _fixture.FilesIn(Folder));
    }

    [Fact]
    public async Task Success_KeepsPermissionsAndTimestamp()
    {
        var plans = await PlanAsync();
        var path = plans[0].Plan.FilePath;
        var time = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite;
        File.SetLastWriteTimeUtc(path, time);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, mode);

        Assert.Empty((await _fixture.Remuxer.ExecuteAsync(plans)).Errors);

        Assert.Equal("neu", Read());
        Assert.Equal(time, File.GetLastWriteTimeUtc(path));
        if (!OperatingSystem.IsWindows()) Assert.Equal(mode, File.GetUnixFileMode(path));
    }

    [Theory]
    [InlineData(49.7, 4)]
    [InlineData(50.3, 4)]
    [InlineData(50, 3)]
    public async Task WrongResult_KeepsTheOriginal(double minutes, int trackCount)
    {
        var plans = await PlanAsync();
        _output = (TimeSpan.FromMinutes(minutes), _output.Tracks.Take(trackCount).ToList());

        var result = await _fixture.Remuxer.ExecuteAsync(plans);

        Assert.Contains("Das Original bleibt", Assert.Single(result.Errors).Item2);
        Assert.Equal("alt", Read());
        Assert.Equal(["S01E01.mkv"], _fixture.FilesIn(Folder));
        Assert.Empty(_fixture.Discarded);
        Assert.Null(_fixture.History.LatestUndoable);
    }

    [Fact]
    public async Task FailedTool_ChangedFileAndMissingSpace_KeepTheOriginal()
    {
        var plans = await PlanAsync();
        var works = _fixture.Processes.Handler;
        _fixture.Processes.Handler = (tool, args) => args[0] == "-J" ? works(tool, args) : new ProcessResult(2, string.Empty, "kaputt");
        Assert.Contains("kaputt", Assert.Single((await _fixture.Remuxer.ExecuteAsync(plans)).Errors).Item2);

        _fixture.Processes.Handler = works;
        _fixture.Disks.SystemFreeBytes = 10;
        Assert.Contains("Speicherplatz", Assert.Single((await _fixture.Remuxer.ExecuteAsync(plans)).Errors).Item2);

        _fixture.Disks.SystemFreeBytes = FakeDisks.Plenty;
        File.WriteAllText(plans[0].Plan.FilePath, "inzwischen geändert");
        Assert.Contains("geändert", Assert.Single((await _fixture.Remuxer.ExecuteAsync(plans)).Errors).Item2);
        Assert.Equal(["S01E01.mkv"], _fixture.FilesIn(Folder));
    }
}
