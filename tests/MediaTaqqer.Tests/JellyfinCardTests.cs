using Bunit;
using MediaTaqqer.Components.Settings;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Tests;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

namespace MediaTaqqer.Tests;

public sealed class JellyfinCardTests : BunitContext, IAsyncLifetime
{
    public JellyfinCardTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton<IFileAccessPolicy>(TestAccess.Everything);
        Services.AddSingleton(new JellyfinClient(new StubHttpClientFactory()));
        Render<MudPopoverProvider>();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync() => await DisposeAsync();

    [Fact]
    public void JellyfinPaths_AreGroupedByCategory()
    {
        LibraryCategory Category(string name, MediaKind kind, bool isDefault, params string[] folders) => new()
        {
            Id = name.ToLowerInvariant(), Name = name, Kind = kind, IsDefault = isDefault, Folders = folders.Select(f => new CategoryFolder { Path = $"/media/{f}" }).ToList()
        };
        var connection = new JellyfinSettings { Url = "http://jellyfin:8096", ApiKey = "x" };
        connection.Paths.Add(new JellyfinPath { Local = "/media/anime", Remote = "/data/anime" });

        var card = Render<JellyfinCard>(p => p.Add(c => c.Value, connection).Add(
            c => c.Categories, [Category("Anime", MediaKind.Show, false, "anime"), Category("Dokus", MediaKind.Movie, false), Category("Serien", MediaKind.Show, true, "a", "b")]));

        Assert.Equal(["Anime", "Serien"], card.FindAll(".mud-typography-subtitle2").Skip(1).Select(e => e.TextContent));
        Assert.Equal(["/data/anime", "", ""], card.FindAll("input[type=text]").Skip(1).Select(f => f.GetAttribute("value") ?? ""));
        var text = card.Markup;
        Assert.True(text.IndexOf(">Anime<", StringComparison.Ordinal) < text.IndexOf("/data/anime", StringComparison.Ordinal));
    }
}
