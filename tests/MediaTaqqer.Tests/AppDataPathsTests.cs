using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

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
