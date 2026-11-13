using MediaTaqqer.Components;
using MediaTaqqer.Services;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<FileService>();
builder.Services.AddSingleton<EpisodeScraperService>();
builder.Services.AddSingleton<RenameService>();
builder.Services.AddSingleton<IProcessRunner, ProcessRunner>();
builder.Services.AddSingleton<MkvToolService>();
builder.Services.AddSingleton<MkvComplianceService>();
builder.Services.AddSingleton<MetadataService>();
builder.Services.AddSingleton<FolderPackerService>();
builder.Services.AddSingleton<GoProRenameService>();
builder.Services.AddSingleton<TMDbService>();
builder.Services.AddScoped<UndoService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();


app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
