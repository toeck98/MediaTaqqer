using System.Net;
using MediaTaqqer.Components;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Naming;
using MediaTaqqer.Library.Backup;
using MediaTaqqer.Library.Catalog;
using MediaTaqqer.Library.Compliance;
using MediaTaqqer.Library.Data;
using MediaTaqqer.Library.Health;
using MediaTaqqer.Library.History;
using MediaTaqqer.Library.Import;
using MediaTaqqer.Library.Jellyfin;
using MediaTaqqer.Library.MediaTools;
using MediaTaqqer.Library.Online;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Library.Updates;
using MediaTaqqer.Library.Webhooks;
using MediaTaqqer.Services;
using MediaTaqqer.Services.Access;
using MediaTaqqer.Services.Jobs;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();
builder.Services.AddHttpClient();

// Benannter Client für den wunschliste.de-Scraper (Dekomprimierung, Browser-User-Agent, Timeout)
builder.Services.AddHttpClient(EpisodeScraperService.HttpClientName, client =>
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        client.Timeout = TimeSpan.FromSeconds(30);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    });
// Ohne die üblichen Protokolleinträge, denn die Adressen enthalten den API-Key
builder.Services.AddHttpClient(TMDbService.HttpClientName).RemoveAllLoggers();
// Bei Webhooks ist die Adresse selbst das Geheimnis. Umleitungen nähmen den Schlüssel von Jellyfin nicht mit
builder.Services.AddHttpClient(WebhookSender.HttpClientName).RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient(JellyfinClient.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan).RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All });
builder.Services.AddHttpClient(ReleaseFeed.HttpClientName).RemoveAllLoggers();
builder.Services.AddSingleton(new AppInfo(typeof(Program).Assembly.GetName().Version ?? new Version(0, 0, 0), AppContext.BaseDirectory, FileAccessConfigurator.IsContainer));
builder.Services.AddSingleton(services => ActivatorUtilities.CreateInstance<BackupService>(services, AppDataPaths.GetBaseDirectory()));
builder.Services.AddSingleton<ReleaseFeed>();
builder.Services.AddSingleton<UpdateChecker>();
builder.Services.AddSingleton<ReleaseInstaller>();
builder.Services.AddSingleton<UpdateJobs>();
builder.Services.AddAccessControl(AppDataPaths.GetBaseDirectory());
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<FileAccessPolicy>();
builder.Services.AddSingleton<IFileAccessPolicy>(services => services.GetRequiredService<FileAccessPolicy>());
builder.Services.AddSingleton<FileAccessConfigurator>();
builder.Services.AddSingleton<FileOperations>();
builder.Services.AddSingleton<FileService>();
builder.Services.AddSingleton<DiskSpace>();
builder.Services.AddSingleton<RecycleBin>();
builder.Services.AddHostedService<MaintenanceService>();
builder.Services.AddSingleton(services => new OnlineCache(
    Path.Combine(AppDataPaths.GetBaseDirectory(), OnlineCache.FileName), services.GetRequiredService<ILogger<OnlineCache>>()));
builder.Services.AddSingleton<EpisodeScraperService>();
builder.Services.AddSingleton<RenameService>();
builder.Services.AddSingleton<IProcessRunner, ProcessRunner>();
builder.Services.AddSingleton<MkvToolService>();
builder.Services.AddSingleton<MkvComplianceService>();
builder.Services.AddSingleton<MetadataService>();
builder.Services.AddSingleton<FolderPackerService>();
builder.Services.AddSingleton<MediaDetailsReader>();
builder.Services.AddSingleton<ImportDecisions>();
builder.Services.AddSingleton<TitleMatcher>();
builder.Services.AddSingleton<EpisodeResolver>();
builder.Services.AddSingleton<ImportAnalyzer>();
builder.Services.AddSingleton<LibraryCatalog>();
builder.Services.AddSingleton<LibraryScanner>();
builder.Services.AddSingleton<TitleMover>();
builder.Services.AddSingleton<TitleRenamer>();
builder.Services.AddSingleton<LibraryTracks>();
builder.Services.AddSingleton<LibraryRemuxer>();
builder.Services.AddSingleton<DuplicateAdvisor>();
builder.Services.AddSingleton<FileTransfer>();
builder.Services.AddSingleton<ImportPlanner>();
builder.Services.AddSingleton<ImportExecutor>();
builder.Services.AddSingleton(services => new InboxSessions(() => ActivatorUtilities.CreateInstance<InboxSession>(services)));
builder.Services.AddSingleton<InboxWatcher>();
builder.Services.AddSingleton<GoProRenameService>();
builder.Services.AddSingleton<TMDbService>();
builder.Services.AddSingleton(services => new AppDatabase(
    Path.Combine(AppDataPaths.GetBaseDirectory(), AppDatabase.FileName), services.GetRequiredService<ILogger<AppDatabase>>()));
builder.Services.AddSingleton<OperationHistory>();
builder.Services.AddSingleton(services => ActivatorUtilities.CreateInstance<SystemCheck>(services, AppDataPaths.GetBaseDirectory()));
builder.Services.AddSingleton<JellyfinClient>();
builder.Services.AddSingleton<JellyfinUpdater>();
builder.Services.AddSingleton<JellyfinCheck>();
builder.Services.AddSingleton<WebhookSender>();
builder.Services.AddHostedService<NotificationService>();
builder.Services.AddSingleton<LibraryJobs>();
builder.Services.AddSingleton<InboxJobs>();
builder.Services.AddHostedService<InboxWatchService>();
builder.Services.AddScoped<UndoDialog>();
builder.Services.AddSingleton<JobService>();
builder.Services.AddHostedService(services => services.GetRequiredService<JobService>());

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Programmdateien der Oberfläche ohne Nutzerdaten, die auch die Anmeldeseite braucht
app.MapStaticAssets().AllowAnonymous();
app.MapAccessEndpoints();
app.MapApiEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Sicherungen einspielen und anlegen, bevor irgendetwas die Daten benutzt
app.Services.GetRequiredService<BackupService>().PrepareStart();

// Freigaben laden, bevor die erste Anfrage kommt
await app.Services.GetRequiredService<FileAccessConfigurator>().InitializeAsync();

// Ohne Verlauf keine Änderungen: Lässt sich die Datenbank nicht öffnen, startet MediaTaqqer nicht
app.Services.GetRequiredService<OperationHistory>().Initialize();

await app.RunAsync();
