using System.Text;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

/// <summary>
/// Läuft nur mit MEDIATAQQER_REAL_TOOLS=1 (siehe tests/Dockerfile). Dann ist ein fehlendes Programm ein Fehler
/// und kein Grund zum Überspringen.
/// </summary>
public sealed class RealToolFactAttribute : FactAttribute
{
    public RealToolFactAttribute() => Skip = RealTools.SkipReason;
}

/// <inheritdoc cref="RealToolFactAttribute"/>
public sealed class RealToolTheoryAttribute : TheoryAttribute
{
    public RealToolTheoryAttribute() => Skip = RealTools.SkipReason;
}

file static class RealTools
{
    public static string? SkipReason => Environment.GetEnvironmentVariable("MEDIATAQQER_REAL_TOOLS") == "1"
        ? null
        : "Braucht MKVToolNix, ExifTool und ffmpeg: docker build -f tests/Dockerfile .";
}

/// <summary>
/// Prüft unsere Aufrufe gegen das echte MKVToolNix und ExifTool. Die übrigen Tests vergleichen nur Argumente und
/// merken deshalb nicht, wenn ein Programm sie ablehnt.
/// </summary>
[Trait("Category", "RealTools")]
public sealed class RealToolTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly ProcessRunner _runner = new();
    private readonly SettingsService _settings;
    private readonly MkvToolService _mkv;

    public RealToolTests()
    {
        _settings = new SettingsService(_temp.Combine("settings", "settings.json"));
        _mkv = new MkvToolService(_settings, _runner, TestAccess.Everything);
    }

    public void Dispose() => _temp.Dispose();

    private async Task<string> RunAsync(string tool, params string[] arguments)
    {
        var result = await _runner.RunAsync(tool, arguments);
        Assert.True(result.ExitCode == 0, $"{tool}: {result.ErrorText} {result.StdOut}");
        return result.StdOut;
    }

    /// <summary>Zwei Tonspuren und zwei Untertitel, alle zugleich Standard.</summary>
    private async Task<string> CreateMkvAsync(string name = "Film äöü 'Test' (2020).mkv")
    {
        var audio = _temp.Combine("ton.wav");
        await File.WriteAllBytesAsync(audio, CreateSilence());
        var subtitle = _temp.CreateFile("text.srt", "1\n00:00:00,000 --> 00:00:01,000\nHallo\n");
        var path = _temp.Combine("medien", name);

        await RunAsync("mkvmerge", "-o", path,
            "--language", "0:eng", "--default-track", "0:yes", audio,
            "--language", "0:ger", "--default-track", "0:yes", audio,
            "--language", "0:ger", "--default-track", "0:yes", subtitle,
            "--language", "0:ger", "--default-track", "0:yes", "--forced-track", "0:yes", subtitle);
        return path;
    }

    private static byte[] CreateSilence()
    {
        const int sampleRate = 8000;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + sampleRate * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(sampleRate * 2);
        writer.Write(new byte[sampleRate * 2]);
        return stream.ToArray();
    }

    /// <summary>Kleinste MP4-Datei, die ExifTool beschreiben kann: Kopf und leerer Film ohne Spuren.</summary>
    private static byte[] CreateMp4()
    {
        static byte[] Box(string type, byte[] content) =>
            [.. BitConverter.GetBytes(content.Length + 8).Reverse(), .. Encoding.ASCII.GetBytes(type), .. content];

        var movieHeader = new byte[100];
        movieHeader[14] = 0x03; // Zeiteinheiten je Sekunde: 1000
        movieHeader[15] = 0xE8;
        movieHeader[21] = 0x01; // Geschwindigkeit 1.0
        movieHeader[99] = 0x01; // nächste Spurnummer
        return [.. Box("ftyp", [.. "isom"u8, 0, 0, 2, 0, .. "isom"u8]), .. Box("moov", Box("mvhd", movieHeader))];
    }

    private static MediaFile ToMediaFile(string path) => new()
    {
        FullPath = path,
        FileName = Path.GetFileName(path),
        DirectoryPath = Path.GetDirectoryName(path)!,
        Extension = Path.GetExtension(path)
    };

    [RealToolFact]
    public async Task Remux_WritesExactlyThePlannedTracks()
    {
        var path = await CreateMkvAsync();
        var subtitle = _temp.Combine("medien", Path.GetFileNameWithoutExtension(path) + ".en.sdh.srt");
        await File.WriteAllBytesAsync(subtitle, Encoding.Latin1.GetBytes("1\n00:00:00,000 --> 00:00:01,000\nGrüße\n"));
        var before = await _mkv.GetFileInfoAsync(path);
        var plan = RemuxPlanner.Create(path, before.Tracks, ["de"], [subtitle], new RemuxOptions(EmbedSubtitles: true));
        var output = path + ".teil";

        await _mkv.RemuxAsync(plan, output);

        var after = await _mkv.GetFileInfoAsync(output);
        Library.Catalog.LibraryRemuxer.EnsureMatches(plan, before, after);
        Assert.Equal(["ger", "ger", "ger", "eng"], after.Tracks.Select(t => t.Language));
        Assert.Equal((true, false), (after.Tracks[1].IsForced, after.Tracks[2].IsForced));
        Assert.Equal((true, false), (after.Tracks[3].IsHearingImpaired, after.Tracks[3].IsDefault));
        await RunAsync("mkvextract", output, "tracks", $"3:{_temp.Combine("text.txt")}");
        Assert.Contains("Grüße", await File.ReadAllTextAsync(_temp.Combine("text.txt")));
    }

    [RealToolFact]
    public async Task ApplyBatchEdits_ChangesExactlyTheChosenTrack()
    {
        var path = await CreateMkvAsync();
        var before = await _mkv.GetFileInfoAsync(path);
        var target = before.Tracks[1];
        TrackEdit Edit(string property, string value) =>
            new() { TrackId = target.Id, TrackUid = target.Uid, Property = property, Value = value };

        await _mkv.ApplyBatchEditsAsync(path,
        [
            Edit("name", "Deutsch \"5.1\" – äöü"),
            Edit("language", "fre"),
            Edit("flag-default", "0"),
            Edit("flag-forced", "1"),
            Edit("flag-hearing-impaired", "1"),
            Edit("flag-commentary", "1")
        ]);

        var after = await _mkv.GetFileInfoAsync(path);
        var changed = after.Tracks[1];
        Assert.Equal("Deutsch \"5.1\" – äöü", changed.Name);
        Assert.Equal("fre", changed.Language);
        Assert.False(changed.IsDefault);
        Assert.True(changed.IsForced);
        Assert.True(changed.IsHearingImpaired);
        Assert.True(changed.IsCommentary);
        Assert.Equal("eng", after.Tracks[0].Language);
        Assert.True(after.Tracks[0].IsDefault);
    }

    [RealToolFact]
    public async Task ComplianceAutoFix_MakesTheFileCompliant()
    {
        await CreateMkvAsync();
        var compliance = new MkvComplianceService(_mkv, new FileService(TestAccess.Everything));
        var rules = CompliancePreset.CreateDefault().Rules;
        var folder = _temp.Combine("medien");

        var before = await compliance.ScanFolderAsync(folder, rules);
        Assert.Equal(1, before.FailedFiles);

        var fix = await compliance.AutoFixAsync(before.Results);
        Assert.Equal(string.Empty, fix.FormatErrorSummary());

        var after = await compliance.ScanFolderAsync(folder, rules);
        Assert.Equal(1, after.PassedFiles);
    }

    /// <summary>In „Anime“ bleibt der Originalton Standard, dazu kommen vollständige deutsche Untertitel. „Serien“ verlangte das Gegenteil.</summary>
    [RealToolFact]
    public async Task AutoFix_FollowsTheProfileOfTheCategory()
    {
        var path = await CreateMkvAsync();
        await _settings.SaveSettingsAsync(new AppSettings
        {
            Categories =
            [
                new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show, IsDefault = true, Folders = [new CategoryFolder { Path = _temp.Combine("serien") }] },
                new LibraryCategory { Id = "anime", Name = "Anime", Kind = MediaKind.Show, Profile = CompliancePreset.Anime, Folders = [new CategoryFolder { Path = _temp.Combine("medien") }] }
            ]
        });
        using var database = new AppDatabase(_temp.Combine("daten", AppDatabase.FileName));
        var compliance = new MkvComplianceService(_mkv, new FileService(TestAccess.Everything), presetDirectory: _temp.Combine("presets"));
        var profiles = await new LibraryTracks(new LibraryCatalog(database), null!, compliance, _mkv, _settings, null!).GetProfilesAsync();
        var rules = profiles.Get(new CatalogTitle { Kind = MediaKind.Show, Path = path, Title = "Dark" }).Rules;
        async Task<FileComplianceResult> CheckAsync() => compliance.CheckFile(await _mkv.GetFileInfoAsync(path), rules, originalLanguage: "en");

        var before = await CheckAsync();
        Assert.False(before.Passed);
        Assert.Equal(string.Empty, (await compliance.AutoFixAsync([before])).FormatErrorSummary());

        Assert.True((await CheckAsync()).Passed);
        var file = await _mkv.GetFileInfoAsync(path);
        Assert.Equal([("eng", true), ("ger", false)], file.GetAudioTracks().Select(t => (t.Language, t.IsDefault)));
        Assert.Equal([(false, true), (true, false)], file.GetSubtitleTracks().Select(t => (t.IsForced, t.IsDefault)));
    }

    [RealToolFact]
    public async Task ApplyDates_Mkv_WritesHeaderAndFileTime()
    {
        var path = await CreateMkvAsync();
        var date = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        var result = await new MetadataService(_settings, _mkv, _runner, TestAccess.Everything).ApplyDatesAsync([ToMediaFile(path)], date);

        Assert.Empty(result.Errors);
        Assert.Contains("2020-01-02T03:04:05Z", await RunAsync("mkvmerge", "-J", path));
        Assert.Equal(date, File.GetLastWriteTimeUtc(path));
    }

    [RealToolFact]
    public async Task ApplyDates_Mp4_WritesHeaderAndFileTime()
    {
        var path = _temp.Combine("Film äöü.mp4");
        await File.WriteAllBytesAsync(path, CreateMp4());
        var date = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        var result = await new MetadataService(_settings, _mkv, _runner, TestAccess.Everything).ApplyDatesAsync([ToMediaFile(path)], date);

        Assert.Empty(result.Errors);
        Assert.Equal("2020:01:02 03:04:05", (await RunAsync("exiftool", "-s3", "-CreateDate", path)).Trim());
        Assert.Equal(date, File.GetLastWriteTimeUtc(path));
    }

    [RealToolFact]
    public async Task Titles_AreWrittenAndClearedInMkv()
    {
        var path = await CreateMkvAsync();
        var service = new MetadataService(_settings, _mkv, _runner, TestAccess.Everything);

        Assert.Equal(1, (await service.SetTitlesFromFileNameAsync([ToMediaFile(path)])).SuccessCount);
        Assert.Equal(Path.GetFileNameWithoutExtension(path), (await _mkv.GetFileInfoAsync(path)).Title);

        Assert.Equal(1, (await service.ClearTitlesAsync([ToMediaFile(path)])).SuccessCount);
        Assert.True(string.IsNullOrEmpty((await _mkv.GetFileInfoAsync(path)).Title));
        Assert.Equal(4, (await _mkv.GetFileInfoAsync(path)).Tracks.Count);
    }

    [RealToolFact]
    public async Task TrackEdits_AreUndoneInTheRealFile()
    {
        var path = await CreateMkvAsync();
        var original = await _mkv.GetFileInfoAsync(path);
        var audio = original.GetAudioTracks().First();
        await _mkv.ApplyBatchEditsAsync(path, [new TrackEdit { TrackId = audio.Id, TrackUid = audio.Uid, Property = "language", Value = "de-AT" }]);

        using var database = new AppDatabase(_temp.Combine("daten", AppDatabase.FileName));
        var history = new OperationHistory(database, TestAccess.Operations, TestAccess.RecycleBinIn(_temp.Path), TestAccess.TransferOn(new FakeDisks()), new FakeDisks(), _mkv);
        history.Initialize();
        using (var recording = history.Begin("Spuren"))
        {
            await _mkv.ApplyBatchEditsAsync(path,
            [
                new TrackEdit { TrackId = audio.Id, TrackUid = audio.Uid, Property = "language", Value = "fre" },
                new TrackEdit { TrackId = audio.Id, TrackUid = audio.Uid, Property = "name", Value = "Größe" },
                new TrackEdit { TrackId = audio.Id, TrackUid = audio.Uid, Property = "flag-default", Value = "0" },
                new TrackEdit { TrackId = audio.Id, TrackUid = audio.Uid, Property = "flag-commentary", Value = "1" }
            ], journal: recording);
        }

        var edited = (await _mkv.GetFileInfoAsync(path)).GetAudioTracks().First();
        Assert.Equal(("fre", "Größe", false, true), (edited.Language, edited.Name, edited.IsDefault, edited.IsCommentary));

        var result = await history.UndoAsync(history.LatestUndoable!.Id);

        Assert.True(result.Success, result.Message);
        var restored = (await _mkv.GetFileInfoAsync(path)).GetAudioTracks().First();
        Assert.Equal(("ger", "de-AT", true, false), (restored.Language, restored.LanguageIetf, restored.IsDefault, restored.IsCommentary));
        Assert.True(string.IsNullOrEmpty(restored.Name));
    }

    [RealToolTheory]
    [InlineData("film.mkv", "libx264", "ac3")]
    [InlineData("film.mp4", "libx264", "aac")]
    [InlineData("film.avi", "mpeg4", "ac3")]
    public async Task MediaDetails_AreReadFromEveryCommonFormat(string name, string videoCodec, string audioCodec)
    {
        var path = _temp.Combine(name);
        await RunAsync("ffmpeg", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc=size=1280x536:rate=25:duration=4",
            "-f", "lavfi", "-i", "sine=duration=4", "-c:v", videoCodec, "-c:a", audioCodec, path);

        var details = await new MediaDetailsReader(_mkv, TestAccess.Everything).ReadAsync(path);

        Assert.NotNull(details);
        Assert.Equal(720, details.Resolution);
        Assert.Equal(1, details.AudioTrackCount);
        Assert.InRange(details.Duration!.Value.TotalSeconds, 3.5, 4.5);
    }

    [RealToolFact]
    public async Task MediaDetails_OfABrokenFile_AreMissing()
    {
        var path = _temp.CreateFile("kaputt.mkv", new string('x', 5000));

        Assert.Null(await new MediaDetailsReader(_mkv, TestAccess.Everything).ReadAsync(path));
    }
}
