using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

public sealed class InboxSessionTests : IDisposable
{
    private readonly ImportFixture _fixture = new();
    private InboxSession Session => _fixture.Session;

    public void Dispose() => _fixture.Dispose();

    private InboxRow Row(string fileName) => Session.Rows.Single(r => Path.GetFileName(r.Path) == fileName);

    [Fact]
    public async Task OnlySureFilesAreSelected_AndOnlySelectedOnesAreImported()
    {
        _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Dark.S01E02.mkv");
        _fixture.Add("Dune.mkv", 155);
        _fixture.Add("Irgendwas.mkv");
        await Session.ReadAsync(_fixture.Inbox);
        Assert.Equal(["Dark.S01E01.mkv", "Dark.S01E02.mkv"], Session.Rows.Where(r => r.IsSelected).Select(r => Path.GetFileName(r.Path)));

        Session.SetChecked([Row("Dark.S01E02.mkv").Path], false);
        Session.SetChecked([Row("Dune.mkv").Path, Row("Irgendwas.mkv").Path], true);
        Assert.False(Row("Irgendwas.mkv").IsSelected); // ohne Titel nicht ausführbar

        await Session.ExecuteAsync();

        Assert.Equal(["Dark.S01E02.mkv", "Irgendwas.mkv"], _fixture.FilesIn("eingang"));
        Assert.Equal(["Dark.S01E02.mkv", "Irgendwas.mkv"], Session.Rows.Select(r => Path.GetFileName(r.Path)));
        Assert.False(Row("Dark.S01E02.mkv").IsSelected);
        // Der Serienordner ist jetzt da
        Assert.False(Row("Dark.S01E02.mkv").Plan.IsNewTitleFolder);
    }

    [Fact]
    public async Task Assigning_CorrectsAllGivenFiles()
    {
        _fixture.Add("The Office S01E01.mkv");
        _fixture.Add("The Office S01E02.mkv");
        await Session.ReadAsync(_fixture.Inbox);
        Assert.All(Session.Rows, r => Assert.False(r.IsSelected));

        await Session.AssignAsync(Session.Rows.Select(r => r.Path).ToList(), new ManualChoice(MediaKind.Show, 4));

        Assert.All(Session.Rows, r => Assert.True(r.IsSelected));
        Assert.All(Session.Rows, r => Assert.Contains("The Office (2001) [tmdbid-4]", r.Plan.TargetPath));
    }

    [Fact]
    public async Task ReplacingIsSelectedOnceDecided_AndFailuresStayVisible()
    {
        _fixture.Temp.CreateFile("serien/Dark (2017)/Season 01/Dark S01E01.mkv", "alt");
        var source = _fixture.Add("Dark.S01E01.mkv");
        await Session.ReadAsync(_fixture.Inbox);
        Assert.False(Session.Rows[0].IsSelected);

        await Session.SetChoiceAsync([source], ExistingFileChoice.Replace);
        Assert.True(Session.Rows[0].IsSelected);

        File.AppendAllText(source, "wächst noch");
        await Session.ExecuteAsync();
        Assert.Contains("seit der Prüfung geändert", Assert.Single(Session.Rows).Error);
    }

    [Fact]
    public async Task FailedReading_KeepsTheOldList()
    {
        _fixture.Add("Dark.S01E01.mkv");
        await Session.ReadAsync(_fixture.Inbox);
        _fixture.Add("Inception (2010).mkv", 148);
        _fixture.Server.IsUnreachable = true;

        await Assert.ThrowsAsync<Online.TmdbException>(() => Session.ReadAsync(_fixture.Inbox));

        Assert.Single(Session.Rows);
        Assert.True(Session.Rows[0].IsSelected);
    }

    [Theory]
    [InlineData("eingang", "serien", null)]
    [InlineData("medien", "medien/serien", "ineinander")]
    [InlineData("medien/serien/neu", "medien/serien", "ineinander")]
    [InlineData("medien/serien2", "medien/serien", null)]
    [InlineData("", "serien", "noch leer")]
    public void InboxAndLibrary_MustNotOverlap(string inbox, string library, string? expected)
    {
        var settings = new AppSettings
        {
            Inboxes = [new InboxSettings { Path = inbox.Length == 0 ? "" : _fixture.Temp.Combine(inbox) }],
            Libraries = [new LibrarySettings { Path = _fixture.Temp.Combine(library) }]
        };

        var problem = ImportSettingsValidator.GetProblem(settings);
        if (expected == null) Assert.Null(problem);
        else Assert.Contains(expected, problem);
    }

    [Fact]
    public async Task ImportSettings_SurviveSavingAndAreCopied()
    {
        await _fixture.ConfigureAsync(s =>
        {
            s.Inboxes.Add(new InboxSettings { Path = _fixture.Inbox.Path, Mode = TransferMode.Hardlink, DiscardLeftovers = false });
            s.LibraryNaming.Episode = "S{Staffel}E{Folge}";
        });

        var loaded = await new SettingsService(_fixture.Temp.Combine("daten", "settings.json")).GetSettingsAsync();

        Assert.Equal((TransferMode.Hardlink, false), (loaded.Inboxes[0].Mode, loaded.Inboxes[0].DiscardLeftovers));
        Assert.Equal("S{Staffel}E{Folge}", loaded.LibraryNaming.Episode);

        var copy = loaded.Clone();
        copy.Inboxes[0].Mode = TransferMode.Copy;
        copy.LibraryNaming.Episode = "x";
        Assert.Equal((TransferMode.Hardlink, "S{Staffel}E{Folge}"), (loaded.Inboxes[0].Mode, loaded.LibraryNaming.Episode));
    }

    [Fact]
    public async Task Adding_KeepsEarlierDecisions()
    {
        var office = _fixture.Add("The Office S01E01.mkv");
        await Session.ReadAsync(_fixture.Inbox);
        await Session.AssignAsync([office], new ManualChoice(MediaKind.Show, 4));
        var dark = _fixture.Add("Dark.S01E01.mkv");
        _fixture.Add("Dune.mkv", 155);

        var added = await Session.AddAsync(_fixture.Inbox, [office, dark]);

        Assert.Equal([dark], added);
        Assert.Equal(2, Session.Rows.Count);
        Assert.Contains("The Office (2001)", Row("The Office S01E01.mkv").Plan.TargetPath);
        Assert.True(Row("Dark.S01E01.mkv").IsSelected);
    }

    [Fact]
    public async Task ImportingSureFiles_SkipsDoubtsAndManualChoices()
    {
        var office = _fixture.Add("The Office S01E01.mkv");
        await Session.ReadAsync(_fixture.Inbox);
        await Session.AssignAsync([office], new ManualChoice(MediaKind.Show, 4));
        var dark = _fixture.Add("Dark.S01E01.mkv");
        var other = _fixture.Add("Dark.S01E02.mkv");
        var dune = _fixture.Add("Dune.mkv", 155);
        await Session.AddAsync(_fixture.Inbox, [dark, other, dune]);

        var results = await Session.ExecuteSureAsync(new HashSet<string> { office, dark, dune });

        Assert.Equal([dark], results.Select(r => r.Plan.Item.File.FullPath));
        Assert.Equal(["Dark.S01E02.mkv", "Dune.mkv", "The Office S01E01.mkv"], _fixture.FilesIn("eingang"));
    }
}
