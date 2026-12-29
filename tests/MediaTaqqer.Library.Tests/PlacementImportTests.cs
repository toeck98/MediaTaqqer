using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Placement;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

/// <summary>Die Verteilung im Eingang, mit zwei Zielordnern je Art auf eigenen Laufwerken.</summary>
public sealed class PlacementImportTests : IDisposable
{
    private const long GB = 1024L * 1024 * 1024;

    /// <summary>So viel bleibt immer frei. Darüber zählt in diesen Tests jedes Byte.</summary>
    private const long Floor = DiskSpace.Reserve;

    private const string Office = "The.Office.2001.S01E01.mkv";

    private readonly ImportFixture _fixture = new();
    private InboxSession Session => _fixture.Session;

    public void Dispose() => _fixture.Dispose();

    private string Disk(int number) => _fixture.Temp.Combine($"platte{number}", "serien");

    /// <summary>Zwei Laufwerke für Serien mit dem angegebenen freien Platz.</summary>
    private async Task UseTwoDisksAsync(
        long first, long second, PlacementStrategy strategy = PlacementStrategy.MostFreeSpace, int reserveGb = 0, long? firstTotal = null, long? secondTotal = null)
    {
        _fixture.AddDisk("platte1/serien", first, firstTotal);
        _fixture.AddDisk("platte2/serien", second, secondTotal);
        await _fixture.ConfigureAsync(s =>
        {
            s.Placement.ReserveGigabytes = reserveGb;
            s.Categories =
            [
                new LibraryCategory
                {
                    Id = "serien", Name = "Serien", Kind = MediaKind.Show, IsDefault = true, Strategy = strategy,
                    Folders = [new CategoryFolder { Path = Disk(1) }, new CategoryFolder { Path = Disk(2) }]
                },
                new LibraryCategory { Id = "filme", Name = "Filme", Kind = MediaKind.Movie, IsDefault = true, Folders = [new CategoryFolder { Path = _fixture.Temp.Combine("filme") }] }
            ];
        });
    }

    /// <summary>In jedem Ordner liegt schon etwas, sonst fragt der Eingang nach dem Laufwerk.</summary>
    private void FillBoth()
    {
        AddTo(1, "Haus des Geldes (2017)/Season 01/S01E01.mkv");
        AddTo(2, "Das Büro (2005)/Season 01/S01E01.mkv");
    }

    private void AddTo(int disk, string path) => _fixture.Temp.CreateFile($"platte{disk}/serien/{path}", "alt");

    private string Add(string fileName, int size, int? minutes = null) => _fixture.Add(fileName, minutes, new string('x', size));

    private static string Reasons(ImportPlanItem plan) => string.Join(" ", plan.Issues.Select(i => i.Message));

    private static ImportPlanItem Find(List<ImportPlanItem> plan, string fileName) => plan.Single(p => p.Item.File.FileName == fileName);

    private int DiskOf(ImportPlanItem plan) => plan.TargetPath!.StartsWith(Disk(1)) ? 1 : plan.TargetPath.StartsWith(Disk(2)) ? 2 : 0;

    [Theory]
    [InlineData(PlacementStrategy.MostFreeSpace, 2, "dort ist am meisten frei")]
    [InlineData(PlacementStrategy.MostFreePercent, 1, "dort ist anteilig am meisten frei")]
    [InlineData(PlacementStrategy.ListOrder, 1, "der erste Zielordner mit genug Platz")]
    public async Task NewShow_GoesWhereTheStrategySays(PlacementStrategy strategy, int expected, string reason)
    {
        // Platte 1: 400 von 500 GB frei, Platte 2: 900 von 8000 GB
        await UseTwoDisksAsync(400 * GB, 900 * GB, strategy, firstTotal: 500 * GB, secondTotal: 8000 * GB);
        FillBoth();
        Add("Dark.S01E01.mkv", 10);
        Add("Dark.S01E02.mkv", 10);

        var plan = await _fixture.PlanAsync();

        Assert.All(plan, p => Assert.Equal(expected, DiskOf(p)));
        Assert.All(plan, p => Assert.True(p is { IsPreselected: true, IsNewTitleFolder: true }, Reasons(p)));
        Assert.All(plan, p => Assert.StartsWith($"Neu auf {Disk(expected)}, {reason}", p.PlacementReason));
    }

    /// <summary>Mit „Nachfragen“ wartet auch das automatische Einsortieren, die Wahl eines Ordners beantwortet es.</summary>
    [Fact]
    public async Task Asking_WaitsUntilAFolderIsChosen()
    {
        await UseTwoDisksAsync(400 * GB, 900 * GB, PlacementStrategy.Ask);
        FillBoth();
        var file = Add("Dark.S01E01.mkv", 10);
        var added = await Session.AddAsync(_fixture.Inbox, [file]);

        var plan = Assert.Single(Session.Rows).Plan;
        Assert.Equal((ImportLevel.Check, 2), (plan.Level, DiskOf(plan)));
        Assert.Contains("Wohin soll „Dark (2017)“?", Reasons(plan));
        Assert.Empty(await Session.ExecuteSureAsync(added));

        await Session.SetFolderAsync([file], null, Disk(1));

        plan = Assert.Single(Session.Rows).Plan;
        Assert.Equal((ImportLevel.Sure, 1, "Von dir gewählt"), (plan.Level, DiskOf(plan), plan.PlacementReason));
    }

    [Fact]
    public async Task NewShows_AreSpreadOverWhatIsLeft()
    {
        await UseTwoDisksAsync(Floor + 1000, Floor + 900);
        FillBoth();
        Add(Office, 200);
        Add("Dark.S01E01.mkv", 300);

        var plan = await _fixture.PlanAsync();

        // Das Größere zuerst: Danach ist auf Platte 2 am meisten frei
        Assert.Equal((1, 2), (DiskOf(Find(plan, "Dark.S01E01.mkv")), DiskOf(Find(plan, Office))));
        Assert.All(plan, p => Assert.True(p.IsPreselected, Reasons(p)));
    }

    /// <summary>Die Abnahme: Neue Folgen landen auch dann bei ihrer Serie, wenn eine andere Platte mehr Platz hat.</summary>
    [Fact]
    public async Task ExistingShow_IsBookedFirstAndStaysTogether()
    {
        await UseTwoDisksAsync(Floor + 500, Floor + 900);
        FillBoth();
        AddTo(2, "Dark (2017)/Season 01/Dark S01E01.mkv");
        Add("Dark.S01E02.mkv", 600);
        Add(Office, 400);

        var plan = await _fixture.PlanAsync();

        var dark = Find(plan, "Dark.S01E02.mkv");
        Assert.Equal((2, $"Zur vorhandenen Serie auf {Disk(2)}"), (DiskOf(dark), dark.PlacementReason));
        // Nach Dark sind dort nur noch 300 Byte frei
        Assert.Equal(1, DiskOf(Find(plan, Office)));
    }

    [Fact]
    public async Task ExistingShow_OnAFullDisk_TakesWhatFitsAndNeverMovesAway()
    {
        await UseTwoDisksAsync(Floor + 1_000_000, Floor + 250);
        FillBoth();
        AddTo(2, "Dark (2017)/Season 01/Dark S01E01.mkv");
        Add("Dark.S01E04.mkv", 40);
        Add("Dark.S01E03.mkv", 200);
        Add("Dark.S01E02.mkv", 100);

        var plan = await _fixture.PlanAsync();

        // Der Reihe nach, auch wenn die vierte Folge allein noch passen würde
        Assert.Equal(
            [("Dark.S01E02.mkv", true), ("Dark.S01E03.mkv", false), ("Dark.S01E04.mkv", false)],
            plan.Select(p => (p.Item.File.FileName, p.IsPreselected)).OrderBy(p => p.FileName));
        var blocked = Find(plan, "Dark.S01E03.mkv");
        Assert.Equal((ImportLevel.Blocked, 2), (blocked.Level, DiskOf(blocked)));
        Assert.Contains($"Auf {Disk(2)} fehlen 90 B.", Reasons(blocked));
        Assert.DoesNotContain("Papierkorb", Reasons(blocked));
    }

    [Fact]
    public async Task FullDisk_MentionsTheRecycleBinWhenEmptyingItHelps()
    {
        await UseTwoDisksAsync(Floor + 1_000_000, Floor + 10);
        FillBoth();
        AddTo(2, "Dark (2017)/Season 01/Dark S01E01.mkv");
        _fixture.Temp.CreateFile($"platte2/serien/{RecycleBin.FolderName}/2026-06-01/alt.mkv", new string('x', 500));
        Add("Dark.S01E02.mkv", 100);

        Assert.Contains("Im Papierkorb dort liegen 500 B", Reasons(Assert.Single(await _fixture.PlanAsync())));
    }

    [Fact]
    public async Task Subtitles_CountToo()
    {
        await UseTwoDisksAsync(Floor + 100, Floor + 90);
        FillBoth();
        Add("Dark.S01E02.mkv", 50);
        Add("Dark.S01E02.de.srt", 80);

        var plan = Assert.Single(await _fixture.PlanAsync());

        Assert.Equal((130, ImportLevel.Blocked), (plan.RequiredBytes, plan.Level));
        Assert.Contains("passt auf keinen Zielordner", Reasons(plan));
    }

    [Fact]
    public async Task Reserve_IsKeptForNewShowsOnly()
    {
        await UseTwoDisksAsync(10 * GB, 9 * GB, reserveGb: 20);
        FillBoth();
        Add("Dark.S01E01.mkv", 10);
        Add("Haus.des.Geldes.S01E02.mkv", 10);

        var plan = await _fixture.PlanAsync();

        var dark = Find(plan, "Dark.S01E01.mkv");
        Assert.Equal(ImportLevel.Blocked, dark.Level);
        Assert.Contains("„Dark (2017)“ passt auf keinen Zielordner", Reasons(dark));
        var episode = Find(plan, "Haus.des.Geldes.S01E02.mkv");
        Assert.True(episode.IsPreselected, Reasons(episode));
        Assert.Equal($"Zur vorhandenen Serie auf {Disk(1)}. Nutzt die Reserve, danach sind 10 GB frei.", episode.PlacementReason);
    }

    /// <summary>Die Abnahme: Mit nur einem Zielordner je Art ändert sich nichts.</summary>
    [Fact]
    public async Task SingleFolder_HasNeitherReserveNorReason()
    {
        _fixture.SeparateLibrary(freeBytes: GB);
        _fixture.Add("Dark.S01E01.mkv");

        var plan = Assert.Single(await _fixture.PlanAsync());

        Assert.True(plan.IsPreselected, Reasons(plan));
        Assert.Null(plan.PlacementReason);
    }

    /// <summary>Die Abnahme: Kein Stapel wird vorausgewählt, der nicht passt.</summary>
    [Fact]
    public async Task BatchThatDoesNotFitTogether_PreselectsOnlyWhatFits()
    {
        _fixture.SeparateLibrary(freeBytes: Floor + 150);
        Add("Inception (2010).mkv", 100, 148);
        Add("Die Verurteilten (1994).mkv", 120, 142);

        var plan = await _fixture.PlanAsync();

        Assert.True(Find(plan, "Die Verurteilten (1994).mkv").IsPreselected);
        var second = Find(plan, "Inception (2010).mkv");
        Assert.Equal((ImportLevel.Check, false), (second.Level, second.IsPreselected));
        Assert.Contains("nur, wenn anderes liegen bleibt", Reasons(second));
    }

    [Fact]
    public async Task SkippedFiles_DoNotCount()
    {
        _fixture.SeparateLibrary(freeBytes: Floor + 150);
        Add("Inception (2010).mkv", 100, 148);
        Add("Die Verurteilten (1994).mkv", 120, 142);
        var plan = await _fixture.PlanAsync();

        plan = await _fixture.PlanAsync(plan.Select(p => p.Item.File.FileName.StartsWith("Die") ? p.Selection with { Choice = ExistingFileChoice.Skip } : p.Selection));

        Assert.True(Find(plan, "Inception (2010).mkv").IsPreselected);
    }

    /// <summary>Ein Haken gilt dem Plan, der dabei zu sehen war.</summary>
    [Fact]
    public async Task LaterArrival_UnchecksWhatNoLongerFits()
    {
        _fixture.SeparateLibrary(freeBytes: Floor + 150);
        var first = Add("Inception (2010).mkv", 100, 148);
        await Session.ReadAsync(_fixture.Inbox);
        Assert.True(Assert.Single(Session.Rows).IsSelected);

        await Session.AddAsync(_fixture.Inbox, [Add("Die Verurteilten (1994).mkv", 120, 142)]);

        Assert.False(Session.Rows.Single(r => r.Path == first).IsSelected);
    }

    [Fact]
    public async Task FoldersOfTheSameStorage_AreNotBookedTwice()
    {
        _fixture.SeparateLibrary(freeBytes: Floor + 150); // gleich viel frei, also dieselbe Platte
        Add("Inception (2010).mkv", 100, 148);
        Add("Dark.S01E01.mkv", 100);

        var plan = await _fixture.PlanAsync();

        Assert.Single(plan, p => p.IsPreselected);
    }

    [Fact]
    public async Task ChosenFolder_AppliesToEpisodesThatArriveLater()
    {
        await UseTwoDisksAsync(400 * GB, 900 * GB);
        FillBoth();
        var first = Add("Dark.S01E01.mkv", 10);
        await Session.ReadAsync(_fixture.Inbox);
        await Session.SetFolderAsync([first], null, Disk(1));

        await Session.AddAsync(_fixture.Inbox, [Add("Dark.S01E02.mkv", 10)]);

        Assert.All(Session.Rows, r => Assert.Equal(1, DiskOf(r.Plan)));
    }

    /// <summary>Plan 03, Abschnitt 3.2. Auf Platte 2 ist am meisten frei, das entscheidet aber erst bei Gleichstand.</summary>
    [Theory]
    // Die Staffel liegt auf genau einer Platte
    [InlineData("S01E01 S01E02", "S02E01", "Dark.S01E03.mkv", 1, false, "Staffel 1 liegt auf ")]
    [InlineData("S01E01", "S02E01", "Dark.S02E02.mkv", 2, false, "Staffel 2 liegt auf ")]
    // Eine neue Staffel kommt zur höchsten vorhandenen, Specials zählen nicht
    [InlineData("S02E01 S00E01", "S01E01", "Dark.S03E01.mkv", 1, true, "Die neueste Staffel liegt auf ")]
    // Dieselbe Staffel auf beiden: die meisten Folgen, bei Gleichstand der meiste Platz
    [InlineData("S01E01 S01E02", "S01E03", "Dark.S01E04.mkv", 1, true, "Staffel 1 liegt auf ")]
    [InlineData("S01E01", "S01E03", "Dark.S01E04.mkv", 2, true, "Staffel 1 liegt auf ")]
    // Die Folge ist schon da
    [InlineData("S01E01 S01E02", "S01E04", "Dark.S01E04.mkv", 2, false, "Die Folge liegt schon auf ")]
    public async Task SplitShow_IsDecidedPerSeason(string onFirst, string onSecond, string fileName, int expected, bool asks, string reason)
    {
        await UseTwoDisksAsync(400 * GB, 900 * GB);
        foreach (var episode in onFirst.Split(' ')) AddTo(1, $"Dark (2017)/Season {episode.Substring(1, 2)}/Dark {episode}.mkv");
        foreach (var episode in onSecond.Split(' ')) AddTo(2, $"Dark (2017)/Season {episode.Substring(1, 2)}/Dark {episode}.mkv");
        Add(fileName, 10);

        var plan = Assert.Single(await _fixture.PlanAsync());

        Assert.Equal(expected, DiskOf(plan));
        Assert.Equal(reason + Disk(expected), plan.PlacementReason);
        Assert.Equal(asks, Reasons(plan).Contains("liegt auf mehreren Platten"));
        Assert.DoesNotContain("in mehreren Ordnern", Reasons(plan));
        Assert.Equal(2, plan.FolderAlternatives.Count);
    }

    [Fact]
    public async Task LooseMovie_GetsItsFolderInTheSameLibrary()
    {
        var first = _fixture.AddDisk("filme");
        var second = _fixture.AddDisk("filme2", 2 * MediaTaqqer.Tests.Shared.FakeDisks.Plenty);
        await _fixture.ConfigureAsync(s => s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Movie, Path = second }));
        _fixture.Temp.CreateFile("filme/Inception (2010).mkv", "alt");
        _fixture.Temp.CreateFile("filme2/Dune (2021)/Dune (2021).mkv", "alt");
        await _fixture.Scanner.ScanAsync();
        _fixture.Add("Inception.2010.mkv", 148);

        var plan = Assert.Single(await _fixture.PlanAsync());

        Assert.StartsWith(first + Path.DirectorySeparatorChar, plan.TargetPath);
        Assert.Contains("ohne eigenen Ordner", Reasons(plan));
        Assert.Equal($"In derselben Bibliothek wie die vorhandene Datei auf {first}", plan.PlacementReason);
    }

    [Fact]
    public async Task Hardlinks_StayOnTheDriveOfTheInbox()
    {
        var sameDrive = _fixture.Temp.Combine("serien");
        var other = _fixture.AddDisk("serien2", 2 * MediaTaqqer.Tests.Shared.FakeDisks.Plenty);
        _fixture.Temp.CreateFile("serien/Haus des Geldes (2017)/Season 01/S01E01.mkv", "a");
        _fixture.Temp.CreateFile("serien2/Das Büro (2005)/Season 01/S01E01.mkv", "b");
        await _fixture.ConfigureAsync(s => s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = other }));
        _fixture.Inbox.Mode = TransferMode.Hardlink;
        _fixture.Add("Dark.S01E01.mkv");

        var plan = Assert.Single(await _fixture.PlanAsync());

        Assert.True(plan.IsPreselected, Reasons(plan));
        Assert.StartsWith(sameDrive + Path.DirectorySeparatorChar, plan.TargetPath);
    }

    [Fact]
    public async Task FullDisk_FailsOnlyItsOwnFiles()
    {
        await UseTwoDisksAsync(Floor + 1000, Floor + 900);
        FillBoth();
        Add("Dark.S01E01.mkv", 300);
        Add(Office, 200);
        var plan = await _fixture.PlanAsync();
        _fixture.Disks.SetFree(Disk(1), Floor);

        var results = await _fixture.ExecuteAsync(plan);

        Assert.Equal(ImportOutcome.Failed, results.Single(r => r.Plan.Item.File.FileName == "Dark.S01E01.mkv").Outcome);
        Assert.Equal(ImportOutcome.Success, results.Single(r => r.Plan.Item.File.FileName == Office).Outcome);
        Assert.Equal(["Dark.S01E01.mkv"], _fixture.FilesIn("eingang"));
        Assert.Equal(1, _fixture.History.LatestUndoable!.FileCount);
    }

    private sealed class Once(Action action) : IProgress<int>
    {
        private Action? _action = action;

        public void Report(int value)
        {
            if (value < 50) return;
            _action?.Invoke();
            _action = null;
        }
    }

    [Fact]
    public async Task SpaceThatShrinksDuringTheBatch_IsNoticed()
    {
        _fixture.SeparateLibrary();
        Add("Dark.S01E01.mkv", 100);
        Add("Dark.S01E02.mkv", 100);
        var plan = await _fixture.PlanAsync();

        var results = await _fixture.ExecuteAsync(plan, new Once(() => _fixture.Disks.SetFree(_fixture.Temp.Combine("serien"), Floor + 50)));

        Assert.Equal([ImportOutcome.Success, ImportOutcome.Failed], results.Select(r => r.Outcome));
        Assert.Contains("Zu wenig Speicherplatz", results[1].Error);
        Assert.Single(_fixture.FilesIn("eingang"));
    }

    [Fact]
    public async Task TitleFolderThatAppearedOnAnotherDisk_IsNotDoubled()
    {
        await UseTwoDisksAsync(900 * GB, 400 * GB);
        FillBoth();
        Add("Dark.S01E01.mkv", 10);
        Add("Dark.S01E02.mkv", 10);
        var plan = await _fixture.PlanAsync();
        AddTo(2, "Dark (2017)/Season 01/Dark S01E03.mkv");

        var results = await _fixture.ExecuteAsync(plan);

        Assert.All(results, r => Assert.Equal(ImportOutcome.Failed, r.Outcome));
        Assert.All(results, r => Assert.Equal($"„Dark (2017)“ liegt inzwischen auf {Disk(2)}. Bitte neu einlesen.", r.Error));
        Assert.DoesNotContain(_fixture.FilesIn("platte1/serien"), f => f.StartsWith("Dark"));
        Assert.Equal(2, _fixture.FilesIn("eingang").Count);
    }

    [Fact]
    public async Task SeveralEpisodesOfANewShow_ShareTheFolderCreatedByTheFirst()
    {
        await UseTwoDisksAsync(900 * GB, 400 * GB);
        FillBoth();
        Add("Dark.S01E01.mkv", 10);
        Add("Dark.S01E02.mkv", 10);

        var results = await _fixture.ExecuteAsync(await _fixture.PlanAsync());

        Assert.All(results, r => Assert.True(r.Outcome == ImportOutcome.Success, r.Error));
        Assert.Equal(2, _fixture.FilesIn("platte1/serien").Count(f => f.StartsWith("Dark")));
    }

    [Fact]
    public async Task ChangedStrategy_IsAppliedBeforeImporting()
    {
        await UseTwoDisksAsync(900 * GB, 400 * GB);
        FillBoth();
        Add("Dark.S01E01.mkv", 10);
        await Session.ReadAsync(_fixture.Inbox);
        var settings = await _fixture.Settings.GetSettingsAsync();
        settings.Categories[0].Folders.Reverse();
        settings.Categories[0].Strategy = PlacementStrategy.ListOrder;
        await _fixture.Settings.SaveSettingsAsync(settings);

        var result = Assert.Single(await Session.ExecuteAsync());

        Assert.Equal(ImportOutcome.Failed, result.Outcome);
        Assert.Equal(2, DiskOf(Assert.Single(Session.Rows).Plan));
        Assert.False(Session.Rows[0].IsSelected);
    }

    [Theory]
    [InlineData(20, 0, null)]
    [InlineData(0, 50, null)]
    [InlineData(-1, 0, "GB")]
    [InlineData(20, -1, "Prozent")]
    [InlineData(20, 51, "Prozent")]
    public void Reserve_IsChecked(int gigabytes, int percent, string? expected)
    {
        var settings = new AppSettings { Placement = new PlacementSettings { ReserveGigabytes = gigabytes, ReservePercent = percent } };

        var problem = ImportSettingsValidator.GetProblem(settings);

        if (expected == null) Assert.Null(problem);
        else Assert.Contains(expected, problem);
    }

    [Fact]
    public async Task PlacementSettings_SurviveSavingAndAreCopied()
    {
        await UseTwoDisksAsync(GB, GB, PlacementStrategy.ListOrder, reserveGb: 50);

        var loaded = await new SettingsService(_fixture.Temp.Combine("daten", "settings.json")).GetSettingsAsync();

        Assert.Equal((50, PlacementStrategy.ListOrder), (loaded.Placement.ReserveGigabytes, loaded.Categories[0].Strategy));
        var copy = loaded.Clone();
        (copy.Placement.ReserveGigabytes, copy.Categories[0].Strategy) = (1, PlacementStrategy.Ask);
        Assert.Equal((50, PlacementStrategy.ListOrder), (loaded.Placement.ReserveGigabytes, loaded.Categories[0].Strategy));
    }
}
