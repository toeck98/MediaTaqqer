using MediaTaqqer.Models;
using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class FolderPackerServiceTests
{
    private readonly FolderPackerService _service = new(new FileService());

    [Fact]
    public void PlanMoviePacking_CreatesIndividualMovieFoldersWithSidecars()
    {
        var movies = new List<MediaFile>
        {
            new()
            {
                FullPath = @"C:\Movies\Inception (2010).mkv",
                FileName = "Inception (2010).mkv",
                DirectoryPath = @"C:\Movies",
                FileSizeBytes = 1000,
                CompanionFiles =
                [
                    @"C:\Movies\Inception (2010).ger.forced.srt",
                    @"C:\Movies\Inception (2010).nfo"
                ]
            }
        };

        var plan = _service.PlanMoviePacking(@"C:\Movies", movies);

        Assert.Equal(3, plan.Count);

        // Hauptfilm
        Assert.Equal(@"C:\Movies\Inception (2010)\Inception (2010).mkv", plan[0].DestinationPath);
        Assert.True(plan[0].IsVideo);

        // Untertitel
        Assert.Equal(@"C:\Movies\Inception (2010)\Inception (2010).ger.forced.srt", plan[1].DestinationPath);
        Assert.False(plan[1].IsVideo);

        // NFO
        Assert.Equal(@"C:\Movies\Inception (2010)\Inception (2010).nfo", plan[2].DestinationPath);
        Assert.False(plan[2].IsVideo);
    }
}
