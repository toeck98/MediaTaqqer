using Bunit;
using MediaTaqqer.Components.Settings;
using MediaTaqqer.Components.Shared;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Tests;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

namespace MediaTaqqer.Tests;

/// <summary>Zielordner und Profile im Einstellungsformular. Beides steckt seit den Kategorien in <see cref="AppSettings.Categories"/>.</summary>
public sealed class SettingsEditorTests : BunitContext, IAsyncLifetime
{
    private readonly ImportFixture _fixture = new();

    public SettingsEditorTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton<IFileAccessPolicy>(TestAccess.Everything);
        Services.AddSingleton(_fixture.Settings);
        Services.AddSingleton(_fixture.Compliance);
        Render<MudPopoverProvider>();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        _fixture.Dispose();
    }

    private static List<string> Folders(AppSettings settings, MediaKind kind) => settings.GetCategories().GetFolders(kind).Select(f => Path.GetFileName(f.Path)).ToList();

    private static Task ClickAsync(IRenderedComponent<ImportSettingsEditor> editor, string text) =>
        editor.InvokeAsync(() => editor.FindAll("button").First(b => b.TextContent.Contains(text) || b.GetAttribute("aria-label") == text).Click());

    [Fact]
    public async Task Folders_CanBeAddedMovedAndRemoved()
    {
        var settings = await _fixture.Settings.GetSettingsAsync();
        var editor = Render<ImportSettingsEditor>(p => p.Add(e => e.Settings, settings).Add(e => e.Saved, settings.Clone()));
        Assert.Equal(["Serien", "Filme"], editor.FindComponents<MudSelect<LibraryCategory>>().Select(s => s.Find("input").GetAttribute("value")));

        await ClickAsync(editor, "Zielordner hinzufügen");
        Assert.Equal("Ein Zielordner ist noch leer.", ImportSettingsValidator.GetProblem(settings));

        var added = editor.FindComponents<FolderField>()[2];
        await editor.InvokeAsync(() => added.Instance.ValueChanged.InvokeAsync(_fixture.Temp.Combine("neu")));
        Assert.Equal(["filme", "neu"], Folders(settings, MediaKind.Movie));

        // Die Zeile wechselt die Kategorie und bleibt an ihrem Platz
        var select = editor.FindComponents<MudSelect<LibraryCategory>>()[2];
        await editor.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(settings.Categories.First(c => c.Kind == MediaKind.Show)));
        Assert.Equal(["serien", "neu"], Folders(settings, MediaKind.Show));
        Assert.Equal(["serien", "filme", "neu"], editor.FindComponents<FolderField>().Select(f => Path.GetFileName(f.Instance.Value)));

        await ClickAsync(editor, "Zielordner entfernen");
        Assert.Equal(["neu"], Folders(settings, MediaKind.Show));
        Assert.Equal(["filme"], Folders(settings, MediaKind.Movie));

        await _fixture.Settings.SaveSettingsAsync(settings);
        Assert.Equal(["neu"], Folders(await _fixture.Settings.GetSettingsAsync(), MediaKind.Show));
    }

    [Fact]
    public async Task SavedOverlap_IsShownUntilItIsResolved()
    {
        await _fixture.ConfigureAsync(s => s.Libraries.Add(new LibrarySettings { Kind = MediaKind.Show, Path = _fixture.Temp.Combine("serien", "anime") }));
        var settings = await _fixture.Settings.GetSettingsAsync();
        var editor = Render<ImportSettingsEditor>(p => p.Add(e => e.Settings, settings).Add(e => e.Saved, settings.Clone()));
        Assert.Contains("„anime“ liegt im Zielordner „serien“", editor.Find(".mud-alert").TextContent);

        await ClickAsync(editor, "Zielordner entfernen");

        Assert.Empty(editor.FindAll(".mud-alert"));
    }

    [Fact]
    public async Task Profiles_BelongToTheCategory()
    {
        var settings = await _fixture.Settings.GetSettingsAsync();
        var editor = Render<ProfileSettingsEditor>(p => p.Add(e => e.Settings, settings));
        Assert.Contains("Serien", editor.Markup);
        Assert.Contains("Filme", editor.Markup);

        await editor.InvokeAsync(() => editor.FindComponents<MudSelect<string>>()[0].Instance.ValueChanged.InvokeAsync(CompliancePreset.Anime));
        await _fixture.Settings.SaveSettingsAsync(settings);

        var saved = await _fixture.Settings.GetSettingsAsync();
        Assert.Equal((CompliancePreset.Anime, CompliancePreset.German), (saved.ShowProfile, saved.MovieProfile));
    }
}
