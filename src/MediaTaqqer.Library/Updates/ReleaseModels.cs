namespace MediaTaqqer.Library.Updates;

/// <summary>Eine Datei an einem Release.</summary>
public sealed record ReleaseAsset(string Name, string Url, long SizeBytes);

/// <summary>Eine veröffentlichte Version.</summary>
/// <param name="Notes">Abschnitt aus dem Changelog, in Markdown.</param>
public sealed record AppRelease(Version Version, string Notes, DateTimeOffset PublishedAt, IReadOnlyList<ReleaseAsset> Assets)
{
    public string VersionText => Version.ToString(3);
}

/// <summary>Inhalt von <c>release-manifest.json</c>, siehe <c>.github/workflows/release.yml</c>.</summary>
/// <param name="ConfigSchemaVersion">Aufbau der Daten, den diese Version schreibt.</param>
/// <param name="MinConfigSchemaVersion">Ältester Aufbau, den diese Version noch übernehmen kann.</param>
public sealed record ReleaseManifest(string Version, int ConfigSchemaVersion, int MinConfigSchemaVersion, IReadOnlyList<ReleaseManifestAsset> Assets);

public sealed record ReleaseManifestAsset(string FileName, string Sha256);

/// <summary>Suchen, Laden oder Umschalten einer Version ging nicht. Die Meldung ist für den Nutzer gedacht.</summary>
public sealed class UpdateException(string message, Exception? innerException = null) : Exception(message, innerException);
