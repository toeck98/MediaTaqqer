using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Placement;

namespace MediaTaqqer.Core.Tests;

public class SpaceSummaryTests
{
    private const long Gb = 1024L * 1024 * 1024;

    [Fact]
    public void Summarize_GroupsFoldersSharingSameVolumeId()
    {
        var shared = new Volume("nas-1", "/nas", 100 * Gb, 1000 * Gb);
        var other = new Volume("disk-2", "/disk2", 500 * Gb, 1000 * Gb);

        var bars = SpaceSummary.Summarize([
            new VolumeUsage("/nas/serien", shared, 10 * Gb, "NAS:/serien"),
            new VolumeUsage("/nas/filme", shared, 25 * Gb, "NAS:/filme"),
            new VolumeUsage("/disk2/serien", other, 5 * Gb, "Platte2:/serien")
        ]);

        Assert.Equal(2, bars.Count);
        Assert.Equal(35 * Gb, bars[0].PlannedBytes);
        Assert.Equal(65 * Gb, bars[0].AfterBytes);
        Assert.False(bars[0].IsOverbooked);
        Assert.Equal("NAS:/serien, NAS:/filme", bars[0].Label);

        Assert.Equal(5 * Gb, bars[1].PlannedBytes);
        Assert.Equal(495 * Gb, bars[1].AfterBytes);
    }

    [Fact]
    public void Summarize_DetectsOverbookingAndShortfall()
    {
        var volume = new Volume("disk-1", "/disk1", 10 * Gb, 100 * Gb);

        var bars = SpaceSummary.Summarize([
            new VolumeUsage("/disk1/serien", volume, 14 * Gb, "Platte1:/serien")
        ]);

        var bar = Assert.Single(bars);
        Assert.True(bar.IsOverbooked);
        Assert.Equal(4 * Gb, bar.ShortfallBytes);
        Assert.Equal(100, bar.UsedPercentAfter);
    }

    [Fact]
    public void Summarize_UnknownFreeSpaceIsNeverOverbooked()
    {
        var unknown = new Volume("a", "/a", null, null);

        var bars = SpaceSummary.Summarize([
            new VolumeUsage("/a", unknown, 10 * Gb, "A"),
            new VolumeUsage("/b", new Volume("b", "/b", null, null), 5 * Gb, "B")
        ]);

        Assert.Equal(2, bars.Count);
        Assert.All(bars, b =>
        {
            Assert.False(b.IsOverbooked);
            Assert.Null(b.AfterBytes);
            Assert.Null(b.UsedPercentAfter);
        });
    }
}
