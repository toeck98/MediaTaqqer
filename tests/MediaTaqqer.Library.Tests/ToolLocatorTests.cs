using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

public sealed class ToolLocatorTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("mkvmerge.exe")]
    [InlineData("mkvmerge")]
    public void FindInFolder_AcceptsWindowsAndLinuxNames(string fileName)
    {
        File.WriteAllText(_temp.Combine(fileName), "");

        Assert.Equal(_temp.Combine(fileName), ToolLocator.FindInFolder(_temp.Path, "mkvmerge"));
        Assert.Null(ToolLocator.FindInFolder(_temp.Path, "mkvpropedit"));
    }

    [Fact]
    public void IsOnPath_SearchesEveryFolder()
    {
        File.WriteAllText(_temp.Combine("exiftool"), "");
        var path = string.Join(Path.PathSeparator, _temp.Combine("fehlt"), _temp.Path);

        Assert.True(ToolLocator.IsOnPath("exiftool", path));
        Assert.False(ToolLocator.IsOnPath("mkvmerge", path));
        Assert.False(ToolLocator.IsOnPath("exiftool", string.Empty));
    }

    [Fact]
    public void Settings_FindMkvToolNixOnlyWithBothTools()
    {
        var settings = new SettingsService(_temp.Combine("settings.json"));
        File.WriteAllText(_temp.Combine("mkvmerge.exe"), "");
        File.WriteAllText(_temp.Combine("mkvpropedit.exe"), "");

        Assert.True(settings.IsMkvToolNixInstalled(_temp.Path));
    }
}
