using System.IO.Compression;
using MediaTaqqer.Library.Backup;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

public sealed class BackupServiceTests : IDisposable
{
    private static readonly SchemaMigration Schema = new("test", 1, "CREATE TABLE notes (text TEXT NOT NULL)");

    private readonly TempDirectory _temp = new();
    private readonly MutableClock _clock = new();
    private readonly AppDatabase _database;

    public BackupServiceTests()
    {
        _database = new AppDatabase(_temp.Combine(AppDatabase.FileName));
        SetData("alt");
    }

    public void Dispose()
    {
        _database.Dispose();
        _temp.Dispose();
    }

    /// <summary>Wie ein neuer Start, etwas später.</summary>
    private BackupService Create(string version = "2.5.0")
    {
        _clock.Now += TimeSpan.FromMinutes(1);
        return new BackupService(_temp.Path, new AppInfo(Version.Parse(version), _temp.Path, false), _database, _clock);
    }

    /// <summary>Schreibt denselben Text in Einstellungen, ein Profil und die Datenbank.</summary>
    private void SetData(string text)
    {
        _temp.CreateFile("settings.json", $$"""{"TmdbLanguage":"{{text}}"}""");
        _temp.CreateFile($"presets/{text}.json", text);
        _database.EnsureSchema([Schema]);
        using var connection = _database.OpenConnection();
        connection.Execute("DELETE FROM notes");
        connection.Execute("INSERT INTO notes (text) VALUES ($text)", ("$text", text));
    }

    private void AssertData(string text)
    {
        Assert.Contains($"\"{text}\"", File.ReadAllText(_temp.Combine("settings.json")));
        Assert.True(File.Exists(_temp.Combine($"presets/{text}.json")));
        using var connection = _database.OpenConnection();
        Assert.Equal(text, connection.Scalar<string>("SELECT text FROM notes"));
    }

    [Fact]
    public void Restore_BringsBackEverythingAtTheNextStart()
    {
        var service = Create();
        service.PrepareStart();
        var backup = service.Create(BackupReason.Manual);
        SetData("neu");
        File.Delete(_temp.Combine("presets/alt.json"));

        service.ScheduleRestore(backup.FileName);
        AssertData("neu");
        Assert.NotNull(service.Pending);

        var next = Create();
        next.PrepareStart();

        AssertData("alt");
        Assert.False(File.Exists(_temp.Combine("presets/neu.json")));
        Assert.Null(next.Pending);
        Assert.Null(next.StartProblem);
        var before = next.GetBackups().Single(b => b.Manifest.Reason == BackupReason.BeforeRestore);
        next.ScheduleRestore(before.FileName);
        Create().PrepareStart();
        AssertData("neu");
    }

    [Fact]
    public void ANewVersion_BacksUpTheDataOfTheOldOneOnce()
    {
        Create("2.5.0").PrepareStart();
        Create("2.5.0").PrepareStart();
        Create("2.6.0").PrepareStart();
        var service = Create("2.6.0");
        service.PrepareStart();

        // Beim allerersten Mal ist die Version davor unbekannt
        Assert.Equal(["", "2.5.0"], service.GetBackups().Select(b => b.Manifest.Version).Order());
        Assert.All(service.GetBackups(), b => Assert.Equal(BackupReason.VersionChange, b.Manifest.Reason));
    }

    [Fact]
    public void FirstStart_HasNothingToBackUp()
    {
        using var empty = new TempDirectory();
        using var database = new AppDatabase(empty.Combine("daten", AppDatabase.FileName));
        var service = new BackupService(empty.Combine("daten"), new AppInfo(new Version(2, 5, 0), empty.Path, false), database);

        service.PrepareStart();

        Assert.Empty(service.GetBackups());
        Assert.False(File.Exists(empty.Combine("daten", AppDatabase.FileName)));
    }

    [Fact]
    public void Daily_RunsOncePerDayAndKeepsAWeek()
    {
        var service = Create();
        var manual = service.Create(BackupReason.Manual);
        for (var day = 0; day < 10; day++)
        {
            service.CreateDaily();
            _clock.Now += TimeSpan.FromHours(12);
            service.CreateDaily();
            _clock.Now += TimeSpan.FromHours(12);
        }

        Assert.Equal(7, service.GetBackups().Count(b => b.Manifest.Reason == BackupReason.Daily));
        Assert.Contains(service.GetBackups(), b => b.FileName == manual.FileName);
        Assert.Empty(Directory.GetFiles(_temp.Combine(BackupService.FolderName), "*.partial"));
    }

    [Fact]
    public void DamagedOrNewerBackups_AreRefusedAndLeaveTheDataAlone()
    {
        var service = Create();
        var backup = service.Create(BackupReason.Manual);
        var path = _temp.Combine(BackupService.FolderName, backup.FileName);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            archive.GetEntry(AppDatabase.FileName)!.Delete();
            using var writer = new StreamWriter(archive.CreateEntry(AppDatabase.FileName).Open());
            writer.Write("keine Datenbank");
        }

        Assert.Contains("beschädigt", Assert.Throws<BackupException>(() => service.ScheduleRestore(backup.FileName)).Message);

        // Auch wenn sie erst nach dem Vormerken kaputtgeht
        File.Copy(path, _temp.Combine("restore-pending.zip"));
        var next = Create();
        next.PrepareStart();
        AssertData("alt");
        Assert.Contains("nicht eingespielt", next.StartProblem);
        Assert.Null(next.Pending);

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            archive.GetEntry("backup.json")!.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("backup.json").Open());
            writer.Write("""{"Version":"9.0.0","DataSchema":99,"Reason":"Manual","CreatedAt":"2026-01-01T00:00:00Z"}""");
        }

        Assert.Contains("neueren Version 9.0.0", Assert.Throws<BackupException>(() => service.ScheduleRestore(backup.FileName)).Message);
    }

    [Theory]
    [InlineData("../settings.json")]
    [InlineData("fehlt.zip")]
    public void OnlyListedBackups_CanBeDeletedOrRestored(string fileName)
    {
        var service = Create();
        service.Create(BackupReason.Manual);

        Assert.Throws<BackupException>(() => service.Delete(fileName));
        Assert.Throws<BackupException>(() => service.ScheduleRestore(fileName));
        AssertData("alt");
    }

    [Fact]
    public void Backups_AreReadableOnlyByTheOwner()
    {
        if (OperatingSystem.IsWindows()) return;

        var backup = Create().Create(BackupReason.Manual);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(_temp.Combine(BackupService.FolderName, backup.FileName)));
    }
}
