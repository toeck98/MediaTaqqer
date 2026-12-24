using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Settings;
using Xunit;

namespace MediaTaqqer.Library.Tests;

public class AppDataPathsTests
{
    [Fact]
    public void GetBaseDirectory_IsAbsoluteAndEndsWithAppName()
    {
        var directory = AppDataPaths.GetBaseDirectory();

        Assert.True(Path.IsPathFullyQualified(directory), $"Pfad ist nicht absolut: '{directory}'");
        Assert.Equal("MediaTaqqer", Path.GetFileName(directory));
    }

    [Fact]
    public void GetDefaultPresetDirectory_IsLocatedInBaseDirectory()
    {
        Assert.Equal(
            Path.Combine(AppDataPaths.GetBaseDirectory(), "presets"),
            MkvComplianceService.GetDefaultPresetDirectory());
    }
}
