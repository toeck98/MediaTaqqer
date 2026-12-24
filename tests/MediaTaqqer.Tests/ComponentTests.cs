using Bunit;
using MediaTaqqer.Components.Settings;
using MediaTaqqer.Components.Shared;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Library.Settings;
using MediaTaqqer.Services.Jobs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor;
using MudBlazor.Services;

namespace MediaTaqqer.Tests;

public sealed class ComponentTests : BunitContext, IAsyncLifetime
{
    private readonly TempDirectory _temp = new();
    private readonly FileAccessPolicy _policy = new();
    private readonly JobService _jobs = new(NullLogger<JobService>.Instance);

    public ComponentTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_jobs);
        Services.AddSingleton<IFileAccessPolicy>(_policy);
        Services.AddSingleton(new FileService(_policy));
        Services.AddSingleton(new SettingsService(_temp.Combine("settings.json")));
    }

    public Task InitializeAsync() => _jobs.StartAsync(CancellationToken.None);

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _jobs.StopAsync(CancellationToken.None);
        await DisposeAsync();
        _temp.Dispose();
    }

    private sealed class SamplePage : JobPage
    {
        protected override string JobKey => "sample";
        public int FinishedCount { get; private set; }

        protected override Task OnJobFinishedAsync(Job job)
        {
            FinishedCount++;
            return Task.CompletedTask;
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, IsBusy ? $"läuft {ActiveJob!.Progress}" : "frei");
    }

    [Fact]
    public void JobPage_FindsItsRunningJobAgainAfterReopening()
    {
        var release = new TaskCompletionSource();
        _jobs.Enqueue(new JobRequest("sample", "Test", JobLane.Foreground, async (progress, _) =>
        {
            progress.Report(40);
            await release.Task;
            return new JobOutcome("fertig");
        }));

        var page = Render<SamplePage>();
        page.WaitForAssertion(() => page.MarkupMatches("läuft 40"));

        release.SetResult();
        page.WaitForAssertion(() => page.MarkupMatches("frei"));
        Assert.Equal(1, page.Instance.FinishedCount);
    }

    private async Task<IRenderedComponent<MudDialogProvider>> ShowPickerAsync(string? initialPath)
    {
        var provider = Render<MudDialogProvider>();
        await provider.InvokeAsync(() => { _ = FolderPickerDialog.PickFolderAsync(Services.GetRequiredService<IDialogService>(), "Ordner", initialPath); });
        provider.WaitForElement(".mud-dialog");
        return provider;
    }

    [Fact]
    public async Task FolderPicker_NeverLeavesTheRoots()
    {
        Directory.CreateDirectory(_temp.Combine("serien", "Dark"));
        Directory.CreateDirectory(_temp.Combine("geheim"));
        _policy.SetRoots([new FileRootSettings { Name = "Serien", Path = _temp.Combine("serien") }, new FileRootSettings { Name = "Weg", Path = _temp.Combine("fehlt") }]);

        var dialog = await ShowPickerAsync(_temp.Combine("geheim"));
        dialog.WaitForAssertion(() => Assert.Contains("Nicht erreichbar", dialog.Markup));
        Assert.Contains("Freigaben", dialog.Markup);

        await dialog.InvokeAsync(() => dialog.FindAll(".mud-list-item").First(e => e.TextContent.Contains("Serien")).Click());
        dialog.WaitForAssertion(() => Assert.Contains("Dark", dialog.Markup));

        await dialog.InvokeAsync(() => dialog.FindAll(".mud-list-item").First(e => e.TextContent.Contains("Ebene nach oben")).Click());
        dialog.WaitForAssertion(() => Assert.Contains("Nicht erreichbar", dialog.Markup)); // wieder die Übersicht, nicht der Ordner darüber
        Assert.DoesNotContain("geheim", dialog.Markup);
    }

    [Fact]
    public void RootsEditor_OffersRecentFoldersAndAddsThem()
    {
        var folder = _temp.Combine("filme");
        Directory.CreateDirectory(folder);
        var roots = new List<FileRootSettings>();
        var editor = Render<RootsEditor>(p => p
            .Add(e => e.Roots, roots)
            .Add(e => e.SavedRoots, [])
            .Add(e => e.RecentFolders, [folder]));

        editor.Find(".mud-chip").Click();

        Assert.Equal(("filme", folder), (Assert.Single(roots).Name, roots[0].Path));
        Assert.Empty(editor.FindAll(".mud-chip"));
    }
}
