using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.Tests;

public sealed class CategoryTemplateTests
{
    [Fact]
    public void EveryTemplate_UsesKnownProfilesGenresAndLanguages()
    {
        var profiles = CompliancePreset.CreateBuiltIn().Select(p => p.Name).ToList();
        foreach (var template in CategoryTemplates.All)
        {
            Assert.Contains(template.Profile, profiles);
            Assert.All(template.OriginalLanguages, l => Assert.Contains(l, TmdbLanguages.Codes));
            Assert.All(template.Genres, g => Assert.Contains(TmdbGenres.For(template.Kind ?? MediaKind.Show), known => known.Id == g));
        }
    }

    [Fact]
    public void Applying_KeepsFoldersAndOwnNames_AndCopiesTheRule()
    {
        var anime = CategoryTemplates.All.Single(t => t.Key == "anime");
        var category = new LibraryCategory { Name = "Zeichentrick", Kind = MediaKind.Movie, Folders = [new CategoryFolder { Path = "/media/anime" }] };

        anime.ApplyTo(category);
        category.Rules.OriginalLanguages.Add("ko");

        Assert.Equal(("Zeichentrick", MediaKind.Show, "/media/anime"), (category.Name, category.Kind, category.Folders.Single().Path));
        Assert.Equal(["ja"], anime.OriginalLanguages);

        // „Dokus“ gibt es als Serie und als Film, die eingestellte Art bleibt beim Anfang ohne Vorgaben stehen
        CategoryTemplates.Empty.ApplyTo(category);
        Assert.Equal(MediaKind.Show, category.Kind);
        Assert.True(category.Rules.IsEmpty);
    }

    [Fact]
    public void InboxOfADeletedCategory_BlocksSaving()
    {
        var settings = new AppSettings
        {
            Inboxes = [new InboxSettings { Path = "/media/eingang", CategoryId = "anime" }],
            Categories = [new LibraryCategory { Id = "serien", Name = "Serien", Kind = MediaKind.Show }]
        };

        Assert.Equal(
            "Der Eingang „eingang“ verweist auf eine gelöschte Kategorie. Wähle „Automatisch“ oder eine andere.", ImportSettingsValidator.GetProblem(settings));
        // Der Dialog einer Kategorie soll daran nicht hängen bleiben
        Assert.Null(ImportSettingsValidator.GetCategoryProblem(settings));
    }
}
