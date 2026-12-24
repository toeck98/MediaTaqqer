using MediaTaqqer.Library.Import;

namespace MediaTaqqer.Library.Tests;

public sealed class InboxWatcherTests : IAsyncLifetime
{
    private readonly ImportFixture _fixture = new();
    private InboxWatcher Watcher => _fixture.Watcher;

    public Task InitializeAsync()
    {
        _fixture.Inbox.IsWatched = true;
        return _fixture.ConfigureAsync(s => s.Inboxes.Add(_fixture.Inbox));
    }

    public Task DisposeAsync()
    {
        _fixture.Dispose();
        return Task.CompletedTask;
    }

    private async Task<List<string>> CheckAsync(TimeSpan later = default)
    {
        _fixture.Clock.Now += later;
        return (await Watcher.CheckAsync()).SelectMany(a => a.Entries).Select(e => Path.GetFileName(e.Path)).Order(StringComparer.Ordinal).ToList();
    }

    [Fact]
    public async Task SomethingNew_CountsOnceItStoppedChanging()
    {
        _fixture.Add("Dark.S01E01.mkv", content: "halb");
        Assert.Empty(await CheckAsync());

        _fixture.Add("Dark.S01E01.mkv", content: "noch ein Stück");
        Assert.Empty(await CheckAsync(InboxWatcher.QuietTime));
        Assert.Empty(await CheckAsync(InboxWatcher.QuietTime / 2));

        Assert.Equal(["Dark.S01E01.mkv"], await CheckAsync(InboxWatcher.QuietTime / 2));
    }

    [Fact]
    public async Task UnfinishedHiddenAndForeignEntries_AreLeftAlone()
    {
        _fixture.Add("Dune.mkv.part");
        _fixture.Add("Dark.S01/Dark.S01E01.mkv");
        _fixture.Add("Dark.S01/Dark.S01E02.mkv.!qB");
        _fixture.Add(".versteckt/Dune.mkv");
        _fixture.Add("Liesmich.txt");
        _fixture.Add("Dark.S02/Dark.S02E01.mkv");
        await CheckAsync();

        Assert.Equal(["Dark.S02"], await CheckAsync(InboxWatcher.QuietTime));
    }

    [Fact]
    public async Task HandledEntries_ReturnOnlyAfterAChange()
    {
        _fixture.Add("Dark.S01/Dark.S01E01.mkv");
        await CheckAsync();
        _fixture.Clock.Now += InboxWatcher.QuietTime;
        Watcher.Complete((await Watcher.CheckAsync()).Single());
        Assert.Empty(await CheckAsync(TimeSpan.FromHours(1)));

        _fixture.Add("Dark.S01/Dark.S01E02.mkv");
        Assert.Empty(await CheckAsync());
        Assert.Equal(["Dark.S01"], await CheckAsync(InboxWatcher.QuietTime));
    }

    [Fact]
    public async Task AfterAFailure_TheNextAttemptWaitsLongerEachTime()
    {
        _fixture.Add("Dune.mkv");
        await CheckAsync();
        _fixture.Clock.Now += InboxWatcher.QuietTime;
        var arrival = (await Watcher.CheckAsync()).Single();

        Watcher.Postpone(arrival);
        Assert.Empty(await CheckAsync(TimeSpan.FromMinutes(14)));
        Assert.Equal(["Dune.mkv"], await CheckAsync(TimeSpan.FromMinutes(1)));

        Watcher.Postpone(arrival);
        Assert.Empty(await CheckAsync(TimeSpan.FromMinutes(29)));
        Assert.Equal(["Dune.mkv"], await CheckAsync(TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task WithoutWatching_OnlyAnnouncedEntriesCount()
    {
        _fixture.Inbox.IsWatched = false;
        await _fixture.ConfigureAsync(s => s.Inboxes.Add(_fixture.Inbox));
        _fixture.Add("Dark.S01/Dark.S01E01.mkv");
        _fixture.Add("Dune.mkv");
        await CheckAsync();
        Assert.Empty(await CheckAsync(InboxWatcher.QuietTime));

        Assert.Equal(["Dune.mkv"], await Watcher.AnnounceAsync("Dune.mkv"));

        await Watcher.WaitAsync(Timeout.InfiniteTimeSpan, CancellationToken.None); // die Anmeldung weckt den Dienst
        var arrival = (await Watcher.CheckAsync()).Single();
        Assert.Equal(["Dune.mkv"], arrival.Entries.Select(e => Path.GetFileName(e.Path)));
        Watcher.Complete(arrival);
        Assert.Empty(await CheckAsync());
    }

    [Theory]
    [InlineData("Dark.S01")]
    [InlineData("Dark.S01/Dark.S01E01.mkv")]
    [InlineData("/downloads/fertig/Dark.S01")]
    [InlineData("/downloads/fertig/Dark.S01/")]
    [InlineData("D:\\Downloads\\Dark.S01")]
    public async Task Announcing_FindsTheEntryUnderDifferentPaths(string path)
    {
        _fixture.Add("Dark.S01/Dark.S01E01.mkv");
        _fixture.Add("Dune.mkv");

        Assert.Equal(["Dark.S01"], await Watcher.AnnounceAsync(path));
    }

    [Fact]
    public async Task Announcing_AcceptsFullPathsAndTheWholeInbox()
    {
        var file = _fixture.Add("Dark.S01/Dark.S01E01.mkv");
        _fixture.Add("Dune.mkv");

        Assert.Equal(["Dark.S01"], await Watcher.AnnounceAsync(file));
        Assert.Equal(["Dark.S01", "Dune.mkv"], (await Watcher.AnnounceAsync(null)).Order(StringComparer.Ordinal));
        Assert.Equal(["Dark.S01", "Dune.mkv"], (await Watcher.AnnounceAsync(_fixture.Inbox.Path)).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("../filme")]
    [InlineData("../filme/Alt.mkv")]
    [InlineData("..")]
    [InlineData("/")]
    [InlineData("gibt es nicht.mkv")]
    public async Task Announcing_NeverLeavesTheInbox(string path)
    {
        _fixture.Temp.CreateFile("filme/Alt.mkv");
        _fixture.Add("Dune.mkv");

        Assert.Empty(await Watcher.AnnounceAsync(path));
        Assert.Empty(await CheckAsync());
    }
}
