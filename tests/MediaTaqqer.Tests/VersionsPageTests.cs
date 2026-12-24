using System.Net;
using Bunit;
using MediaTaqqer.Components.Pages;
using MediaTaqqer.Library.Backup;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Tests;
using MediaTaqqer.Library.Updates;
using MediaTaqqer.Services.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor;
using MudBlazor.Services;

namespace MediaTaqqer.Tests;

public sealed class VersionsPageTests : BunitContext, IAsyncLifetime
{
    private const string Releases = """[{"tag_name":"v2.6.0","body":"### Hinzugefügt\n- **Neues**: mit `Code` und <b>Text</b>","published_at":"2027-01-05T12:00:00Z","assets":[]}]""";

    private readonly TempDirectory _temp = new();
    private readonly AppDatabase _database;
    private readonly BackupService _backups;

    public VersionsPageTests()
    {
        var app = new AppInfo(new Version(2, 5, 0, 0), _temp.Path, IsContainer: true);
        var http = new StubHttpClientFactory { Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Releases) } };
        _database = new AppDatabase(_temp.Combine(AppDatabase.FileName));
        _backups = new BackupService(_temp.Path, app, _database);

        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(app);
        Services.AddSingleton<IHttpClientFactory>(http);
        Services.AddSingleton(_backups);
        Services.AddSingleton<ReleaseFeed>();
        Services.AddSingleton<UpdateChecker>();
        Services.AddSingleton<ReleaseInstaller>();
        Services.AddSingleton<UpdateJobs>();
        Services.AddSingleton(new JobService(NullLogger<JobService>.Instance));
        Services.AddSingleton<Microsoft.Extensions.Hosting.IHostApplicationLifetime>(
            new Microsoft.Extensions.Hosting.Internal.ApplicationLifetime(NullLogger<Microsoft.Extensions.Hosting.Internal.ApplicationLifetime>.Instance));
        Services.AddSingleton(new SettingsService(_temp.Combine("settings.json")));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        _database.Dispose();
        _temp.Dispose();
    }

    private static Task ClickAsync<T>(IRenderedComponent<T> page, string text) where T : Microsoft.AspNetCore.Components.IComponent =>
        page.InvokeAsync(() => page.FindAll("button").Last(b => b.TextContent.Contains(text)).Click());

    [Fact]
    public async Task InAContainer_AnUpdateNamesTheImage()
    {
        var page = Render<VersionsPage>();
        page.WaitForAssertion(() => Assert.Contains("Noch keine Sicherung", page.Markup));

        await ClickAsync(page, "Nach neuer Version suchen");

        page.WaitForAssertion(() => Assert.Contains("mediataqqer:2.6.0", page.Markup));
        Assert.Contains("<b>Neues</b>", page.Markup);
        Assert.Contains("<code>Code</code>", page.Markup);
        Assert.Contains("&lt;b&gt;Text", page.Markup); // fremder Text bleibt Text
        Assert.DoesNotContain("aktualisieren</", page.Markup);
    }

    [Fact]
    public async Task BackupAndRestore_WorkFromThePage()
    {
        await Services.GetRequiredService<SettingsService>().SaveSettingsAsync(new AppSettings());
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        var page = Render<VersionsPage>();

        await ClickAsync(page, "Jetzt sichern");
        page.WaitForAssertion(() => Assert.Contains("Von Hand", page.Markup));

        var click = ClickAsync(page, "Wiederherstellen");
        dialogs.WaitForAssertion(() => Assert.Contains("Vormerken", dialogs.Markup));
        await ClickAsync(dialogs, "Vormerken");
        await click;
        page.WaitForAssertion(() => Assert.Contains("beim nächsten Start eingespielt", page.Markup));
        Assert.NotNull(_backups.Pending);

        await ClickAsync(page, "Doch nicht");
        page.WaitForAssertion(() => Assert.DoesNotContain("beim nächsten Start eingespielt", page.Markup));
        Assert.Null(_backups.Pending);
    }
}
