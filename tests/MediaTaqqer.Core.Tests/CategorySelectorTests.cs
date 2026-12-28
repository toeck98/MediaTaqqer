using MediaTaqqer.Core.Import;

namespace MediaTaqqer.Core.Tests;

public sealed class CategorySelectorTests
{
    private static readonly TitleInfo Show = new() { Kind = MediaKind.Show, TmdbId = 1, Title = "Dark", Year = 2017 };

    private static readonly LibraryCategory Anime = Category("Anime", MediaKind.Show, false, "/anime");
    private static readonly LibraryCategory Shows = Category("Serien", MediaKind.Show, true, "/serien");
    private static readonly LibraryCategory Movies = Category("Filme", MediaKind.Movie, true, "/filme");

    private static LibraryCategory Category(string name, MediaKind kind, bool isDefault, params string[] folders) => new()
    {
        Id = name.ToLowerInvariant(), Name = name, Kind = kind, IsDefault = isDefault, Folders = folders.Select(f => new CategoryFolder { Path = f }).ToList()
    };

    [Fact]
    public void OnlyCategoryOfItsKind_NeedsNoQuestion()
    {
        Assert.Equal(new CategoryChoice(Shows), CategorySelector.Select(new CategorySet([Movies, Shows]), Show));

        // Ohne Ordner kann dort nichts landen, also ist auch nichts zu fragen
        var empty = Category("Dokus", MediaKind.Show, false, " ");
        Assert.Equal(new CategoryChoice(Shows), CategorySelector.Select(new CategorySet([empty, Shows]), Show));
    }

    [Fact]
    public void SeveralCategories_ProposeTheDefaultAndAsk()
    {
        var documentaries = Category("Dokus", MediaKind.Show, false, "/dokus");

        var choice = CategorySelector.Select(new CategorySet([Anime, Shows, documentaries, Movies]), Show)!;

        Assert.Same(Shows, choice.Category);
        Assert.Equal(ImportLevel.Check, choice.Issue!.Level);
        Assert.Equal("„Dark (2017)“ ist neu. Gehört der Titel zu „Anime“, „Serien“ oder „Dokus“? Vorgeschlagen ist „Serien“.", choice.Issue.Message);
    }

    [Fact]
    public void DefaultWithoutFolder_IsReplacedOnlyWithAQuestion()
    {
        var choice = CategorySelector.Select(new CategorySet([Category("Serien", MediaKind.Show, true), Anime]), Show)!;

        Assert.Same(Anime, choice.Category);
        Assert.Contains("„Serien“ hat noch keinen Zielordner", choice.Issue!.Message);
    }

    [Fact]
    public void KnownPlace_NeedsNoQuestion()
    {
        var categories = new CategorySet([Shows, Anime]);

        Assert.Equal(new CategoryChoice(Anime), CategorySelector.Select(categories, Show, existing: Anime));
        Assert.Equal(new CategoryChoice(Shows), CategorySelector.Select(categories, Show, chosen: Shows, existing: Anime)); // die Wahl von Hand geht vor
    }

    [Fact]
    public void WithoutAnyFolderOfTheKind_ThereIsNoTarget()
    {
        Assert.Null(CategorySelector.Select(new CategorySet([Movies, Category("Serien", MediaKind.Show, true)]), Show));
        Assert.Null(CategorySelector.Select(new CategorySet([Movies]), Show));
    }
}
