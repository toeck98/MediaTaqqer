namespace MediaTaqqer.Library.Settings;

/// <summary>Welche Version hier wo läuft.</summary>
/// <param name="ProgramDirectory">Ordner mit den Programmdateien, wie er beim Start angegeben war.</param>
public sealed record AppInfo(Version Version, string ProgramDirectory, bool IsContainer)
{
    /// <summary>
    /// Aufbau von Einstellungen und Datenbank. Steigt nur, wenn ältere Versionen die Daten danach nicht mehr verstehen, und
    /// steht als <c>configSchemaVersion</c> auch im Release (<c>.github/workflows/release.yml</c>).
    /// </summary>
    public const int DataSchema = 1;

    public string VersionText => Version.ToString(3);
}
