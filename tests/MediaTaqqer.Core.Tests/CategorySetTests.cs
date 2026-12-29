using MediaTaqqer.Core.Import;

namespace MediaTaqqer.Core.Tests;

public sealed class CategorySetTests
{
    private static LibraryCategory Category(string id, MediaKind kind, bool isDefault, params string[] folders) => new()
    {
        Id = id, Name = id, Kind = kind, IsDefault = isDefault, Folders = folders.Select(f => new CategoryFolder { Path = f }).ToList()
    };

    private readonly CategorySet _categories = new(
    [
        Category("anime", MediaKind.Show, false, "/media/anime"),
        Category("serien", MediaKind.Show, true, "/media/serien", "/media2/serien/"),
        Category("filme", MediaKind.Movie, true, "/media/filme", "", "  ")
    ]);

    [Theory]
    [InlineData("/media/serien/Dark (2017)", "serien")]
    [InlineData("/media/serien/Dark (2017)/Season 01/Dark S01E01.mkv", "serien")]
    [InlineData("/media/serien", "serien")]
    [InlineData("/media/serien/", "serien")]
    [InlineData("/media2/serien/Dark (2017)", "serien")]
    [InlineData("/media/anime/Dark (2017)", "anime")]
    [InlineData("/media/filme/Dune.mkv", "filme")]
    [InlineData("/media/serien2/Dark (2017)", null)] // heißt nur ähnlich
    [InlineData("/media", null)]
    [InlineData("/anders/Dark (2017)", null)]
    public void FindByPath_FollowsTheFolder(string path, string? expected)
    {
        Assert.Equal(expected, _categories.FindByPath(path)?.Id);
    }

    [Fact]
    public void FindByPath_WithAKind_SkipsFoldersOfTheOther()
    {
        Assert.Equal("anime", _categories.FindByPath("/media/anime/Dark", MediaKind.Show)?.Id);
        Assert.Null(_categories.FindByPath("/media/anime/Dune", MediaKind.Movie));
        Assert.Null(_categories.FindByPath("/anders/Dark", MediaKind.Show));

        // Bis v2.5.0 ließ sich derselbe Ordner für beide Arten eintragen
        var shared = new CategorySet([Category("serien", MediaKind.Show, true, "/alles"), Category("filme", MediaKind.Movie, true, "/alles")]);
        Assert.Equal("filme", shared.FindByPath("/alles/Dune", MediaKind.Movie)?.Id);
        Assert.Equal("serien", shared.FindByPath("/alles/Dark", MediaKind.Show)?.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NestedFolders_TheInnerOneCounts(bool isInnerFirst)
    {
        var outer = Category("serien", MediaKind.Show, true, "/media/serien");
        var inner = Category("anime", MediaKind.Show, true, "/media/serien/anime");
        var categories = new CategorySet(isInnerFirst ? [inner, outer] : [outer, inner]);

        Assert.Equal("anime", categories.FindByPath("/media/serien/anime/Dark")?.Id);
        Assert.Equal("serien", categories.FindByPath("/media/serien/Dark")?.Id);
    }

    [Fact]
    public void SameFolderTwice_TheFirstEntryCounts()
    {
        var categories = new CategorySet([Category("serien", MediaKind.Show, true, "/alles"), Category("filme", MediaKind.Movie, true, "/alles/")]);

        Assert.Equal("serien", categories.FindByPath("/alles/Dark")?.Id);
        Assert.Equal(2, categories.GetFolders().Count);
    }

    [Fact]
    public void GetFolders_KeepsPathsAsConfigured_WithTheDefaultCategoryFirst()
    {
        Assert.Equal(["/media/serien", "/media2/serien/", "/media/anime"], _categories.GetFolders(MediaKind.Show).Select(f => f.Path));
        Assert.Equal(["/media/filme"], _categories.GetFolders(MediaKind.Movie).Select(f => f.Path));
        Assert.Equal(4, _categories.GetFolders().Count);
    }

    [Fact]
    public void Categories_KeepTheConfiguredOrder()
    {
        Assert.Equal(["anime", "serien", "filme"], _categories.Categories.Select(c => c.Id));

        var categories = new CategorySet([Category("dokus", MediaKind.Show, false), Category("kinder", MediaKind.Movie, false, "/kinder"), .. _categories.Categories]);
        Assert.Equal(["kinder", "anime", "serien", "filme"], categories.GetUsable().Select(c => c.Id));
        Assert.Equal(["anime", "serien"], categories.GetUsable(MediaKind.Show).Select(c => c.Id));
    }

    [Fact]
    public void GetDefault_FallsBackToTheFirstOfTheKind()
    {
        Assert.Equal("serien", _categories.GetDefault(MediaKind.Show)?.Id);

        var none = new CategorySet([Category("a", MediaKind.Show, false), Category("b", MediaKind.Show, false)]);
        Assert.Equal("a", none.GetDefault(MediaKind.Show)?.Id);
        Assert.Null(none.GetDefault(MediaKind.Movie));

        var several = new CategorySet([Category("a", MediaKind.Show, false), Category("b", MediaKind.Show, true), Category("c", MediaKind.Show, true)]);
        Assert.Equal("b", several.GetDefault(MediaKind.Show)?.Id);
    }

    [Fact]
    public void FindById_IsExact()
    {
        Assert.Equal("anime", _categories.FindById("anime")?.Id);
        Assert.Null(_categories.FindById("fehlt"));
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var original = Category("serien", MediaKind.Show, true, "/media/serien");

        var copy = original.Clone();
        copy.Name = "Anders";
        copy.Folders[0].Path = "/anders";
        copy.Folders.Add(new CategoryFolder());

        Assert.Equal(("serien", "/media/serien"), (original.Name, Assert.Single(original.Folders).Path));
    }
}
