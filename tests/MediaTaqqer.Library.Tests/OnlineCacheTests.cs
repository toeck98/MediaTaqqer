using MediaTaqqer.Library.Online;

namespace MediaTaqqer.Library.Tests;

public sealed class OnlineCacheTests : IDisposable
{
    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly TempDirectory _temp = new();
    private readonly ManualTime _time = new();

    public void Dispose() => _temp.Dispose();

    private OnlineCache Open() => new(_temp.Combine(OnlineCache.FileName), timeProvider: _time);

    [Fact]
    public void Entries_ExpireAndCanBeReplaced()
    {
        using var cache = Open();
        cache.Set("a", "alt", TimeSpan.FromHours(1));
        cache.Set("a", "neu", TimeSpan.FromHours(1));
        Assert.Equal("neu", cache.Get("a"));

        _time.Now += TimeSpan.FromHours(2);
        Assert.Null(cache.Get("a"));
    }

    [Fact]
    public void DamagedFile_IsReplaced()
    {
        File.WriteAllText(_temp.Combine(OnlineCache.FileName), string.Concat(Enumerable.Repeat("keine Datenbank ", 500)));
        using var cache = Open();

        cache.Set("a", "b", TimeSpan.FromHours(1));

        Assert.Equal("b", cache.Get("a"));
    }

    [Fact]
    public void UnusableFolder_OnlyDisablesTheCache()
    {
        File.WriteAllText(_temp.Combine("datei"), "");
        using var cache = new OnlineCache(_temp.Combine("datei", OnlineCache.FileName));

        cache.Set("a", "b", TimeSpan.FromHours(1));

        Assert.Null(cache.Get("a"));
    }
}
