using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Library.Backup;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Services.Access;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Tests;

/// <summary>Die ganze App hinter einem Testserver: Was ist ohne Anmeldung erreichbar?</summary>
public sealed partial class AccessTests : IDisposable
{
    private const string Secret = "richtig langes Passwort";

    /// <summary>Alles, was Dateien anlegt, zeigt in einen temporären Ordner statt ins echte Benutzerprofil.</summary>
    private sealed class App(string directory) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(new SettingsService(Path.Combine(directory, "settings.json")));
            // Über eine Factory, damit der Testserver sie beim Beenden schließt. Fertige Objekte gibt er nicht frei.
            services.AddSingleton(_ => new AppDatabase(Path.Combine(directory, AppDatabase.FileName), NullLogger<AppDatabase>.Instance));
            services.AddSingleton(_ => new OnlineCache(Path.Combine(directory, OnlineCache.FileName)));
            services.AddSingleton(provider => ActivatorUtilities.CreateInstance<BackupService>(provider, directory));
            services.AddSingleton(new AccessPassword(Path.Combine(directory, AccessPassword.FileName), NullLogger<AccessPassword>.Instance));
            services.Configure<KeyManagementOptions>(options => options.XmlRepository =
                new FileSystemXmlRepository(new DirectoryInfo(Path.Combine(directory, "keys")), NullLoggerFactory.Instance));
            foreach (var worker in services.Where(s => s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(MediaTaqqer.Services.MaintenanceService)).ToList())
            {
                services.Remove(worker);
            }
        });
    }

    private readonly TempDirectory _temp = new();
    private readonly App _app;

    public AccessTests() => _app = new App(_temp.Path);

    public void Dispose()
    {
        _app.Dispose();
        _temp.Dispose();
    }

    private AccessPassword Password => _app.Services.GetRequiredService<AccessPassword>();

    private HttpClient CreateClient() => _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [GeneratedRegex("name=\"(__RequestVerificationToken|_handler)\" value=\"([^\"]+)\"")]
    private static partial Regex HiddenField();

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string password, string query = "")
    {
        var page = await client.GetStringAsync("/login" + query);
        var fields = HiddenField().Matches(page).ToDictionary(m => m.Groups[1].Value, m => WebUtility.HtmlDecode(m.Groups[2].Value));
        fields["CandidatePassword"] = password;
        return await client.PostAsync("/login" + query, new FormUrlEncodedContent(fields));
    }

    [Fact]
    public async Task WithoutPassword_EverythingIsOpen()
    {
        using var client = CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/login")).StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/settings")]
    [InlineData("/history")]
    [InlineData("/gibt-es-nicht")]
    public async Task WithPassword_PagesLeadToTheLogin(string path)
    {
        await Password.SetAsync(Secret);
        using var client = CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task WithPassword_TheUiConnectionIsClosedToo()
    {
        await Password.SetAsync(Secret);
        using var client = CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/_blazor/negotiate?negotiateVersion=1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/_blazor")).StatusCode);
    }

    [Fact]
    public async Task Health_AnswersWithoutLoginOrDetails()
    {
        await Password.SetAsync(Secret);
        using var client = CreateClient();

        Assert.Equal("Healthy", await client.GetStringAsync("/health"));
    }

    [Theory]
    [InlineData("/favicon.svg")]
    [InlineData("/brand/logo-mark-light.svg")]
    public async Task WithPassword_TheLogoLoadsWithoutLogin(string path)
    {
        await Password.SetAsync(Secret);
        using var client = CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Login_OpensTheRequestedPageUntilThePasswordChanges()
    {
        await Password.SetAsync(Secret);
        using var client = CreateClient();

        var wrong = await LoginAsync(client, "falsches Passwort");
        Assert.Contains("stimmt nicht", await wrong.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/settings")).StatusCode);

        var right = await LoginAsync(client, Secret, "?returnUrl=%2Fhistory");
        Assert.Equal(HttpStatusCode.Redirect, right.StatusCode);
        Assert.EndsWith("/history", right.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/settings")).StatusCode);

        await Password.SetAsync(Secret);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/settings")).StatusCode);
    }

    [Fact]
    public async Task Logout_NeedsTheFormTokenAndEndsTheSession()
    {
        await Password.SetAsync(Secret);
        using var client = CreateClient();
        await LoginAsync(client, Secret);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/logout", new FormUrlEncodedContent([]))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/settings")).StatusCode);

        var token = HiddenField().Matches(await client.GetStringAsync("/settings")).First(m => m.Groups[1].Value == "__RequestVerificationToken").Groups[2].Value;
        var response = await client.PostAsync("/logout", new FormUrlEncodedContent([new("__RequestVerificationToken", token)]));
        Assert.Equal("/login", response.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/settings")).StatusCode);
    }

    private const string ApiKey = "0123456789abcdef0123456789abcdef";

    /// <summary>Ein Eingangsordner mit einer Datei, auf Wunsch mit eingeschalteter Schnittstelle.</summary>
    private async Task PrepareInboxAsync(string? key)
    {
        _temp.CreateFile("eingang/Dark.S01E01.mkv");
        var settings = _app.Services.GetRequiredService<SettingsService>();
        await settings.SaveSettingsAsync(new AppSettings
        {
            ApiKey = key ?? string.Empty,
            Roots = [new FileRootSettings { Name = "Test", Path = _temp.Path }],
            Inboxes = [new InboxSettings { Path = _temp.Combine("eingang") }]
        });
    }

    private static HttpRequestMessage Announce(string path, string? key = ApiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, ApiEndpoints.InboxPath) { Content = new FormUrlEncodedContent([new("path", path)]) };
        if (key != null) request.Headers.Add("X-Api-Key", key);
        return request;
    }

    [Fact]
    public async Task Api_IsOffWithoutAKey()
    {
        await PrepareInboxAsync(null);
        using var client = CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(Announce("Dark.S01E01.mkv", string.Empty))).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("falsch")]
    public async Task Api_RefusesWrongKeys(string? key)
    {
        await PrepareInboxAsync(ApiKey);
        using var client = CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Announce("Dark.S01E01.mkv", key))).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Api_AcceptsFormAndJson_WithAndWithoutPassword(bool hasPassword)
    {
        if (hasPassword) await Password.SetAsync(Secret);
        await PrepareInboxAsync(ApiKey);
        using var client = CreateClient();

        var form = await client.SendAsync(Announce("/downloads/Dark.S01E01.mkv"));
        Assert.Equal(HttpStatusCode.Accepted, form.StatusCode);
        Assert.Equal("{\"entries\":[\"Dark.S01E01.mkv\"]}", await form.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(Announce("fehlt.mkv"))).StatusCode);

        client.DefaultRequestHeaders.Authorization = new("Bearer", ApiKey);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(ApiEndpoints.InboxPath, new { path = "Dark.S01E01.mkv" })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(ApiEndpoints.InboxPath, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(ApiEndpoints.InboxPath, new StringContent("kein JSON"))).StatusCode);

        // Der Schlüssel öffnet nur die Schnittstelle
        Assert.Equal(hasPassword ? HttpStatusCode.Redirect : HttpStatusCode.OK, (await client.GetAsync("/settings")).StatusCode);
    }
}
