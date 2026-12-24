using MediaTaqqer.Core.Naming;
using Xunit;

namespace MediaTaqqer.Core.Tests;

public class GoProRenameServiceTests
{
    private readonly GoProRenameService _service = new(TestAccess.Operations, TestAccess.Everything);

    [Fact]
    public void PlanGoProRename_EmptyFolder_ReturnsEmptyList()
    {
        var result = _service.PlanGoProRename(@"C:\NonExistentFolder12345", "Test");
        Assert.Empty(result);
    }

    [Fact]
    public void PlanGoProRename_GxAndGhFiles_AreRecognizedAndOrderedByClipThenChapter()
    {
        using var temp = new TempDirectory();
        // Absichtlich durcheinander angelegt; GoPro schreibt '.MP4' in Großbuchstaben
        temp.CreateFile("GX020001.MP4");
        temp.CreateFile("GX010002.MP4");
        temp.CreateFile("GX010001.MP4");
        temp.CreateFile("GH010003.MP4");
        temp.CreateFile("GH020003.mp4");

        var plan = _service.PlanGoProRename(temp.Path, "Urlaub");

        Assert.Equal(
            new[] { "GX010001.MP4", "GX020001.MP4", "GX010002.MP4", "GH010003.MP4", "GH020003.mp4" },
            plan.Select(p => p.OriginalFileName).ToArray());
        Assert.Equal(
            new[] { "Urlaub #1.mp4", "Urlaub #2.mp4", "Urlaub #3.mp4", "Urlaub #4.mp4", "Urlaub #5.mp4" },
            plan.Select(p => p.NewFileName).ToArray());
    }

    [Fact]
    public void PlanGoProRename_LegacyGoprAndGpFiles_StillWork()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("GP011234.MP4");
        temp.CreateFile("GOPR1234.MP4");
        temp.CreateFile("GP021234.MP4");
        temp.CreateFile("GOPR1235.MP4");

        var plan = _service.PlanGoProRename(temp.Path, "Trip");

        Assert.Equal(
            new[] { "GOPR1234.MP4", "GP011234.MP4", "GP021234.MP4", "GOPR1235.MP4" },
            plan.Select(p => p.OriginalFileName).ToArray());
    }

    [Fact]
    public void PlanGoProRename_IgnoresNonGoProAndNonMp4Files()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("GX010001.MP4");
        temp.CreateFile("IMG_0001.mp4");        // kein GoPro-Muster
        temp.CreateFile("GX010002.mov");        // falsche Endung
        temp.CreateFile("GX01001.mp4");         // Clipnummer zu kurz
        temp.CreateFile("GX0100012.mp4");       // Clipnummer zu lang
        temp.CreateFile("GXAB0001.mp4");        // Kapitel nicht numerisch
        temp.CreateFile("XGX010003.mp4");       // Präfix davor

        var plan = _service.PlanGoProRename(temp.Path, "Clip");

        var item = Assert.Single(plan);
        Assert.Equal("GX010001.MP4", item.OriginalFileName);
    }

    [Fact]
    public async Task ExecuteGoProRenameAsync_RenamesGxFiles()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("GX010001.MP4");
        temp.CreateFile("GX020001.MP4");

        var plan = _service.PlanGoProRename(temp.Path, "Dive");
        var result = await _service.ExecuteGoProRenameAsync(plan);

        Assert.Equal(2, result.SuccessCount);
        Assert.False(result.HasErrors);
        Assert.True(File.Exists(Path.Combine(temp.Path, "Dive #1.mp4")));
        Assert.True(File.Exists(Path.Combine(temp.Path, "Dive #2.mp4")));
    }
}
