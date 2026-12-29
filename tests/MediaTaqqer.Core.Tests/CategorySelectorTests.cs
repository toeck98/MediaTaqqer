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

    private static LibraryCategory Ruled(string name, string[] languages, int[] genres, MediaKind kind = MediaKind.Show)
    {
        var category = Category(name, kind, false, "/" + name.ToLowerInvariant());
        category.Rules = new CategoryRules { OriginalLanguages = [.. languages], Genres = [.. genres] };
        return category;
    }

    private static readonly LibraryCategory AnimeRule = Ruled("Anime", ["ja"], [TmdbGenres.Animation]);
    private static readonly LibraryCategory Documentaries = Ruled("Dokus", [], [TmdbGenres.Documentary]);
    private static readonly LibraryCategory Kids = Category("Kinder", MediaKind.Show, false, "/kinder");

    private static TitleInfo Title(string? language, params int[] genres) => Show with { OriginalLanguage = language, Genres = genres.Length == 0 ? null : genres };

    /// <summary>Die Tabelle aus Plan 02, Abschnitt 3.4, ab Schritt 4.</summary>
    [Theory]
    [InlineData("ja", new[] { 16, 18 }, "anime", false)] // genau eine Regel trifft
    [InlineData("de", new[] { 99 }, "dokus", false)]
    [InlineData("ja", new[] { 16, 99 }, "serien", true)] // beide treffen: Anime-Doku
    [InlineData("en", new[] { 16 }, "serien", false)] // westlicher Zeichentrick: Genre passt, Sprache nicht
    [InlineData("ja", new[] { 18 }, "serien", false)]
    [InlineData("ja", new int[0], "serien", true)] // ob Animation, weiß TMDb nicht
    [InlineData("en", new int[0], "serien", true)] // ob Doku, auch nicht
    [InlineData(null, new[] { 18 }, "serien", false)] // fehlende Sprache zählt nicht, wenn das Genre ohnehin nicht passt
    [InlineData(null, new[] { 16 }, "serien", true)]
    public void Rules_DecideWhereANewShowGoes(string? language, int[] genres, string expected, bool asks)
    {
        var choice = CategorySelector.Select(new CategorySet([Shows, AnimeRule, Documentaries, Movies]), Title(language, genres))!;

        Assert.Equal((expected, asks), (choice.Category.Id, choice.Issue != null));
        if (choice.Issue != null) Assert.Equal(ImportLevel.Check, choice.Issue.Level);
    }

    [Fact]
    public void Rules_NameTheCandidatesAndTheReason()
    {
        var categories = new CategorySet([Shows, AnimeRule, Documentaries]);

        var choice = CategorySelector.Select(categories, Title("ja", 16, 18))!;
        Assert.Equal("Laut Regel: Originalsprache Japanisch und Genre Animation", choice.Reason);

        choice = CategorySelector.Select(categories, Title("ja", 16, 99))!;
        Assert.Equal("„Dark (2017)“ ist neu und passt zu „Anime“ und „Dokus“. Vorgeschlagen ist „Serien“.", choice.Issue!.Message);

        choice = CategorySelector.Select(categories, Title("ja"))!;
        Assert.Equal(
            "„Dark (2017)“ ist neu. TMDb fehlen Angaben für die Regel von „Anime“ und „Dokus“. Gehört der Titel zu „Serien“, „Anime“ oder „Dokus“? Vorgeschlagen ist „Serien“.",
            choice.Issue!.Message);

        Assert.Equal("Keine Regel trifft zu", CategorySelector.Select(categories, Title("de", 18))!.Reason);
    }

    /// <summary>Was in eine Kategorie ohne Regel gehört, weiß niemand. Kategorien, deren Regel klar nicht passt, werden nicht genannt.</summary>
    [Fact]
    public void CategoryWithoutRules_IsAskedAbout_UnlessAnotherRuleMatches()
    {
        var categories = new CategorySet([Shows, AnimeRule, Kids]);

        var choice = CategorySelector.Select(categories, Title("en", 18))!;
        Assert.Same(Shows, choice.Category);
        Assert.Equal("„Dark (2017)“ ist neu. Gehört der Titel zu „Serien“ oder „Kinder“? Vorgeschlagen ist „Serien“.", choice.Issue!.Message);

        Assert.Null(CategorySelector.Select(categories, Title("ja", 16))!.Issue);
    }

    [Fact]
    public void RuleOfTheOnlyCategory_NeverLeadsToAQuestion()
    {
        var only = Ruled("Anime", ["ja"], []);

        Assert.Null(CategorySelector.Select(new CategorySet([Shows]), Title(null))!.Issue);

        // Ist es zugleich die einzige mit Ordner, aber nicht die Auffangkategorie, bleibt die Nachfrage
        var choice = CategorySelector.Select(new CategorySet([Category("Serien", MediaKind.Show, true), only]), Title("de"))!;
        Assert.Contains("„Serien“ hat noch keinen Zielordner", choice.Issue!.Message);
        Assert.Null(CategorySelector.Select(new CategorySet([Category("Serien", MediaKind.Show, true), only]), Title("ja"))!.Issue);
    }

    [Fact]
    public void DefaultWithoutFolder_DoesNotProposeACategoryWhoseRuleExcludesTheTitle()
    {
        var categories = new CategorySet([Category("Serien", MediaKind.Show, true), AnimeRule, Kids]);

        Assert.Same(Kids, CategorySelector.Select(categories, Title("de", 18))!.Category);
    }

    [Fact]
    public void FixedCategoryOfTheInbox_GoesBeforeTheRules_ButAfterTheChoiceByHand()
    {
        var categories = new CategorySet([Shows, AnimeRule, Documentaries]);
        var anime = Title("ja", 16);

        Assert.Equal(
            new CategoryChoice(Documentaries, Reason: "Feste Kategorie des Eingangs"), CategorySelector.Select(categories, anime, inbox: Documentaries));
        Assert.Equal(new CategoryChoice(Shows), CategorySelector.Select(categories, anime, chosen: Shows, inbox: Documentaries));

        var elsewhere = CategorySelector.Select(categories, anime, existing: Shows, inbox: AnimeRule)!;
        Assert.Same(Shows, elsewhere.Category);
        Assert.Equal("„Dark (2017)“ liegt schon in „Serien“, der Eingang ist aber für „Anime“.", elsewhere.Issue!.Message);
        Assert.Null(CategorySelector.Select(categories, anime, existing: AnimeRule, inbox: AnimeRule)!.Issue);
    }

    [Fact]
    public void FixedCategory_ThatDoesNotFit_AlwaysAsks()
    {
        var categories = new CategorySet([Shows, AnimeRule, Movies]);
        var film = new TitleInfo { Kind = MediaKind.Movie, TmdbId = 2, Title = "Akira", Year = 1988 };

        var choice = CategorySelector.Select(categories, film, inbox: AnimeRule)!;
        Assert.Same(Movies, choice.Category);
        Assert.Equal((ImportLevel.Check, "Der Eingang ist für „Anime“, „Akira (1988)“ ist aber ein Film. Vorgeschlagen ist „Filme“."), (choice.Issue!.Level, choice.Issue.Message));

        var empty = Category("Leer", MediaKind.Show, false);
        choice = CategorySelector.Select(new CategorySet([Shows, AnimeRule, empty]), Title("ja", 16), inbox: empty)!;
        Assert.Same(AnimeRule, choice.Category);
        Assert.Equal("Der Eingang ist für „Leer“, dort ist noch kein Zielordner eingestellt. Vorgeschlagen ist „Anime“.", choice.Issue!.Message);
    }

    [Fact]
    public void Rules_AreCopiedWithTheCategory_AndKnowOtherSpellings()
    {
        var chinese = Ruled("China", ["zh"], []);
        var copy = chinese.Clone();
        copy.Rules.OriginalLanguages.Add("ja");

        Assert.Equal(["zh"], chinese.Rules.OriginalLanguages);
        Assert.True(chinese.Rules.Matches(Title("cn"))); // TMDb schreibt „cn“ für Kantonesisch
        Assert.False(new CategoryRules().Matches(Title("ja", 16)));
    }

    [Fact]
    public void WithoutAnyFolderOfTheKind_ThereIsNoTarget()
    {
        Assert.Null(CategorySelector.Select(new CategorySet([Movies, Category("Serien", MediaKind.Show, true)]), Show));
        Assert.Null(CategorySelector.Select(new CategorySet([Movies]), Show));
    }
}
