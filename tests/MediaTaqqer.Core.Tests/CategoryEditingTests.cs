using MediaTaqqer.Core.Import;

namespace MediaTaqqer.Core.Tests;

public sealed class CategoryEditingTests
{
    private static LibraryCategory Category(string id, MediaKind kind, bool isDefault = false, params string[] folders) => new()
    {
        Id = id, Name = id, Kind = kind, IsDefault = isDefault, Folders = folders.Select(f => new CategoryFolder { Path = f }).ToList()
    };

    private readonly List<LibraryCategory> _categories = [Category("serien", MediaKind.Show, true, "/serien"), Category("filme", MediaKind.Movie, true, "/filme")];

    private List<string> Ids => _categories.Select(c => c.Id).ToList();
    private List<string> Defaults => _categories.Where(c => c.IsDefault).Select(c => c.Id).ToList();

    [Theory]
    [InlineData("Anime", "anime")]
    [InlineData("  Kinder & Filme! ", "kinder-filme")]
    [InlineData("Märchen für Große", "maerchen-fuer-grosse")]
    [InlineData("A\u0308rzte", "aerzte")] // ä aus zwei Zeichen, wie macOS es schreibt
    [InlineData("Séries 90er", "series-90er")]
    [InlineData("アニメ", "kategorie")]
    [InlineData("Serien", "serien-2")]
    [InlineData("serien!", "serien-2")]
    public void Id_ComesFromTheName(string name, string expected)
    {
        Assert.Equal(expected, CategoryEditing.CreateId(name, ["serien", "filme"]));
    }

    [Fact]
    public void Id_CountsOnUntilItIsFree()
    {
        Assert.Equal("anime-4", CategoryEditing.CreateId("Anime", ["anime", "anime-2", "anime-3"]));
    }

    [Fact]
    public void NewCategory_IsAddedWithoutTakingOver()
    {
        CategoryEditing.Save(_categories, new LibraryCategory { Name = " Anime ", Kind = MediaKind.Show });

        Assert.Equal(["serien", "filme", "anime"], Ids);
        Assert.Equal("Anime", _categories[2].Name);
        Assert.Equal(["serien", "filme"], Defaults);
    }

    [Fact]
    public void RenamedCategory_KeepsIdAndPlace()
    {
        var changed = _categories[0].Clone();
        changed.Name = "Fernsehen";

        CategoryEditing.Save(_categories, changed);

        Assert.Equal(["serien", "filme"], Ids);
        Assert.Equal("Fernsehen", _categories[0].Name);
    }

    [Fact]
    public void ThereIsAlwaysOneDefaultPerKind()
    {
        CategoryEditing.Save(_categories, new LibraryCategory { Name = "Anime", Kind = MediaKind.Show, IsDefault = true });
        Assert.Equal(["filme", "anime"], Defaults);

        // Die einzige ihrer Art bleibt es, auch wenn jemand sie abwählt
        var movies = _categories[1].Clone();
        movies.IsDefault = false;
        CategoryEditing.Save(_categories, movies);
        Assert.Equal(["filme", "anime"], Defaults);

        foreach (var category in _categories) category.IsDefault = true;
        CategoryEditing.EnsureDefaults(_categories);
        Assert.Equal(["serien", "filme"], Defaults);
    }

    [Fact]
    public void Removing_NeedsAnotherDefaultFirst()
    {
        var anime = Category("anime", MediaKind.Show);
        _categories.Add(anime);

        Assert.Contains("Auffangkategorie", CategoryEditing.GetRemoveProblem(_categories, _categories[0]));
        Assert.Null(CategoryEditing.GetRemoveProblem(_categories, anime));
        Assert.Null(CategoryEditing.GetRemoveProblem(_categories, _categories[1])); // die letzte ihrer Art darf weg

        Assert.Contains("letzte", CategoryEditing.GetRemoveProblem([anime], anime));
    }

    [Fact]
    public void Move_StaysWithinTheList()
    {
        CategoryEditing.Move(_categories, _categories[1], -1);
        Assert.Equal(["filme", "serien"], Ids);

        CategoryEditing.Move(_categories, _categories[0], -1);
        CategoryEditing.Move(_categories, _categories[1], 1);
        Assert.Equal(["filme", "serien"], Ids);
    }

    [Fact]
    public void SameFolders_DependOnPathAndKindOnly()
    {
        var split = new[] { Category("anime", MediaKind.Show, false, "/serien/"), Category("filme", MediaKind.Movie, true, "/filme", "") };
        Assert.True(CategoryEditing.HaveSameFolders(_categories, split));

        Assert.False(CategoryEditing.HaveSameFolders(_categories, [_categories[0]]));
        Assert.False(CategoryEditing.HaveSameFolders([Category("a", MediaKind.Show, true, "/x")], [Category("a", MediaKind.Movie, true, "/x")]));
    }
}
