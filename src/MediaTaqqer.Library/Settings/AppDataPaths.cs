namespace MediaTaqqer.Library.Settings;

/// <summary>Zentrale Ermittlung des Anwendungsdaten-Verzeichnisses (Einstellungen, Presets).</summary>
public static class AppDataPaths
{
    /// <summary>
    /// Windows: %APPDATA%/MediaTaqqer, Linux: $XDG_CONFIG_HOME/MediaTaqqer bzw. ~/.config/MediaTaqqer.
    /// </summary>
    /// <remarks>
    /// <see cref="Environment.SpecialFolderOption.DoNotVerify"/> ist nötig, weil .NET sonst einen leeren
    /// String liefert, wenn das Verzeichnis noch nicht existiert (frische Linux-Benutzer, Container).
    /// Der Pfad wäre dann relativ zum Arbeitsverzeichnis und kollidiert dort mit der Programmdatei 'MediaTaqqer'.
    /// </remarks>
    public static string GetBaseDirectory()
    {
        var appData = Environment.GetFolderPath(
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);

        return Path.Combine(appData, "MediaTaqqer");
    }
}
