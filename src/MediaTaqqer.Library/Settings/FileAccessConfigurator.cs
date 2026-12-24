using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Library.Settings;

/// <summary>Überträgt die Freigaben aus den Einstellungen in die <see cref="FileAccessPolicy"/>, beim Start und nach jeder Änderung.</summary>
public sealed class FileAccessConfigurator(SettingsService settingsService, FileAccessPolicy policy) : IDisposable
{
    /// <summary>Üblicher Einhängepunkt der Medien im Docker-Image.</summary>
    private const string ContainerMediaPath = "/media";

    public async Task InitializeAsync()
    {
        await ApplyAsync();
        settingsService.OnSettingsChanged += OnSettingsChanged;
    }

    /// <summary>Solange nichts eingerichtet wurde, ist im Container /media freigegeben, sonst nichts.</summary>
    public static List<FileRootSettings> GetEffectiveRoots(AppSettings settings, bool isContainer) =>
        settings.Roots ?? (isContainer ? [new FileRootSettings { Name = "Medien", Path = ContainerMediaPath }] : []);

    public static bool IsContainer => Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";

    private async Task ApplyAsync()
    {
        var settings = await settingsService.GetSettingsAsync();
        policy.SetRoots(GetEffectiveRoots(settings, IsContainer));
    }

    // Nach dem Speichern liegen die Einstellungen im Zwischenspeicher, der Aufruf ist also sofort fertig
    private void OnSettingsChanged() => ApplyAsync().GetAwaiter().GetResult();

    public void Dispose() => settingsService.OnSettingsChanged -= OnSettingsChanged;
}
